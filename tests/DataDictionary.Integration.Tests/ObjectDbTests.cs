using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Dictionary;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class ObjectDbTests(LocalDbFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static ObjectContent Content(CatalogueRef? retention = null) =>
        new(ObjectType.MasterData, "Definition", "CRM", null, retention, 12, "v1");

    private async Task<Guid> SaveObjectAsync(string name = "Customer", Action<DictionaryObject>? configure = null)
    {
        await using var db = fixture.CreateContext();
        var obj = DictionaryObject.Create(name, null, Content());
        configure?.Invoke(obj);
        db.DictionaryObjects.Add(obj);
        await db.SaveChangesAsync();
        return obj.Id;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
#pragma warning disable CA2100
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    private Task InsertRevisionAsync(Guid objectId, int number, string state) => ExecuteAsync(
        $"INSERT INTO DictionaryObjectRevisions (Id, ObjectId, RevisionNumber, State, ObjectType, IsDeleted, CreatedUtc, ModifiedUtc) " +
        $"VALUES (NEWID(), '{objectId}', {number}, '{state}', 'MasterData', 0, SYSUTCDATETIME(), SYSUTCDATETIME())");

    private static IQueryable<DictionaryObject> WithChildren(DataDictionaryDbContext db) =>
        db.DictionaryObjects.Include(o => o.Revisions).Include(o => o.Owners);

    [Fact]
    public async Task IT_DB_01_An_object_with_its_revision_and_owners_round_trips()
    {
        var id = await SaveObjectAsync(configure: o =>
        {
            o.AddOwner(OwnerRole.Owner, PrincipalType.User, "oid-1", "Ada", null);
            o.AddOwner(OwnerRole.Steward, PrincipalType.External, null, "Vendor", "ops@example.test");
        });

        await using var db = fixture.CreateContext();
        var loaded = await WithChildren(db).SingleAsync(o => o.Id == id);

        loaded.Name.ShouldBe("Customer");
        loaded.LifecycleStatus.ShouldBe(LifecycleStatus.Active);
        loaded.WorkingRevision!.RevisionNumber.ShouldBe(1);
        loaded.WorkingRevision.State.ShouldBe(RevisionState.Draft);
        loaded.WorkingRevision.ObjectId.ShouldBe(id);
        loaded.WorkingRevision.VersionLabel.ShouldBe("v1");
        loaded.Owners.Select(o => o.Role).ShouldBe([OwnerRole.Owner, OwnerRole.Steward], ignoreOrder: true);
        loaded.Owners.Single(o => o.Role == OwnerRole.Steward).Email.ShouldBe("ops@example.test");
    }

    [Fact]
    public async Task IT_DB_02_Object_names_are_unique_case_insensitively_among_live_rows()
    {
        await SaveObjectAsync("Customer");

        await using var db = fixture.CreateContext();
        db.DictionaryObjects.Add(DictionaryObject.Create("CUSTOMER", null, Content()));
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_05_A_soft_deleted_object_frees_its_name_and_restoring_re_checks_uniqueness()
    {
        var id = await SaveObjectAsync("Customer");
        await using (var db = fixture.CreateContext())
        {
            var obj = await db.DictionaryObjects.SingleAsync(o => o.Id == id);
            obj.EnsureCanDelete();
            obj.MarkDeleted();
            await db.SaveChangesAsync();
        }

        await SaveObjectAsync("Customer");

        await using var restore = fixture.CreateContext();
        var deleted = await restore.DictionaryObjects.IgnoreQueryFilters().SingleAsync(o => o.Id == id);
        deleted.Restore();
        await Should.ThrowAsync<DbUpdateException>(() => restore.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_06_Only_one_working_revision_and_one_current_revision_per_object()
    {
        var id = await SaveObjectAsync();

        await Should.ThrowAsync<SqlException>(() => InsertRevisionAsync(id, 2, "Proposed"));

        await ExecuteAsync($"UPDATE DictionaryObjectRevisions SET State = 'Approved' WHERE ObjectId = '{id}'");
        await InsertRevisionAsync(id, 2, "Draft");
        await Should.ThrowAsync<SqlException>(() => InsertRevisionAsync(id, 3, "Approved"));
        await Should.ThrowAsync<SqlException>(() => InsertRevisionAsync(id, 2, "Superseded"));
        await InsertRevisionAsync(id, 3, "Superseded");
    }

    [Fact]
    public async Task IT_DB_03_Check_constraints_reject_bad_object_data_inserted_directly()
    {
        var id = await SaveObjectAsync();

        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"UPDATE DictionaryObjectRevisions SET ReviewFrequencyMonths = 61 WHERE ObjectId = '{id}'"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"UPDATE DictionaryObjects SET LifecycleStatus = 'Zombie' WHERE Id = '{id}'"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"INSERT INTO ObjectOwnerships (Id, ObjectId, Role, PrincipalType, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), '{id}', 'Owner', 'User', 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"INSERT INTO ObjectOwnerships (Id, ObjectId, Role, PrincipalType, DisplayName, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), '{id}', 'Owner', 'External', 'Vendor', 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
    }

    [Fact]
    public async Task IT_DB_02_The_same_owner_cannot_be_stored_twice_in_one_role()
    {
        var id = await SaveObjectAsync(configure: o => o.AddOwner(OwnerRole.Owner, PrincipalType.User, "oid-1", "Ada", null));

        await ExecuteAsync(
            $"INSERT INTO ObjectOwnerships (Id, ObjectId, Role, PrincipalType, PrincipalId, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), '{id}', 'Steward', 'User', 'oid-1', 0, SYSUTCDATETIME(), SYSUTCDATETIME())");
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"INSERT INTO ObjectOwnerships (Id, ObjectId, Role, PrincipalType, PrincipalId, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), '{id}', 'Owner', 'User', 'OID-1', 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
    }

    [Fact]
    public async Task IT_DB_04_A_stale_object_edit_is_refused()
    {
        var id = await SaveObjectAsync();
        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();
        var a = await first.DictionaryObjects.SingleAsync(o => o.Id == id);
        var b = await second.DictionaryObjects.SingleAsync(o => o.Id == id);

        a.Rename("Client");
        await first.SaveChangesAsync();

        b.Rename("Buyer");
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Catalogue_entries_used_by_objects_are_protected_from_deletion_by_foreign_keys()
    {
        Guid scheduleId;
        await using (var db = fixture.CreateContext())
        {
            var schedule = RetentionSchedule.Create("S", 30, null, DisposalAction.Delete, null, new CatalogueChange("n", "a"));
            db.RetentionSchedules.Add(schedule);
            db.DictionaryObjects.Add(DictionaryObject.Create("Order", null, Content(new CatalogueRef(schedule.Id, true))));
            await db.SaveChangesAsync();
            scheduleId = schedule.Id;
        }

        await Should.ThrowAsync<SqlException>(() => ExecuteAsync($"DELETE FROM RetentionSchedules WHERE Id = '{scheduleId}'"));
    }
}
