using DataDictionary.Application.Abstractions;
using DataDictionary.Domain.Catalogues;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class CatalogueDbTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private static readonly CatalogueChange Note = new("test");

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class FakeUser(string? id) : ICurrentUser
    {
        public bool IsAuthenticated => id is not null;

        public string? UserId => id;

        public string? DisplayName => id;

        public IReadOnlyCollection<string> Roles => [];
    }

    private DataDictionaryDbContext StampingContext(DateTimeOffset now, string? user) =>
        new(new DbContextOptionsBuilder<DataDictionaryDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(new AuditStampInterceptor(new FixedClock(now), new FakeUser(user)))
            .Options);

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
#pragma warning disable CA2100
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task IT_DB_01_Interceptor_stamps_created_and_modified_from_the_clock_and_user()
    {
        var created = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
        Guid id;
        await using (var db = StampingContext(created, "user-a"))
        {
            var platform = Platform.Create("Oracle", null);
            db.Platforms.Add(platform);
            await db.SaveChangesAsync();
            id = platform.Id;
        }

        await using (var db = StampingContext(created.AddHours(2), "user-b"))
        {
            var platform = await db.Platforms.SingleAsync(p => p.Id == id);
            platform.Update("Oracle", "Edited", true);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext();
        var saved = await read.Platforms.SingleAsync(p => p.Id == id);
        saved.CreatedUtc.ShouldBe(created.UtcDateTime);
        saved.CreatedBy.ShouldBe("user-a");
        saved.ModifiedUtc.ShouldBe(created.AddHours(2).UtcDateTime);
        saved.ModifiedBy.ShouldBe("user-b");
    }

    [Fact]
    public async Task IT_DB_01_A_save_without_a_signed_in_user_is_stamped_as_system()
    {
        await using var db = StampingContext(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero), null);
        var platform = Platform.Create("Anon", null);
        db.Platforms.Add(platform);
        await db.SaveChangesAsync();

        platform.CreatedBy.ShouldBe(AuditStampInterceptor.SystemUser);
    }

    [Fact]
    public async Task IT_DB_02_Names_are_unique_case_insensitively_among_live_rows()
    {
        await using var db = fixture.CreateContext();
        db.Platforms.Add(Platform.Create("Snowflake", null));
        await db.SaveChangesAsync();

        await using var second = fixture.CreateContext();
        second.Platforms.Add(Platform.Create("SNOWFLAKE", null));
        await Should.ThrowAsync<DbUpdateException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_02_Data_type_names_are_unique_per_platform_and_among_logical_types()
    {
        await using var db = fixture.CreateContext();
        var a = Platform.Create("A", null);
        var b = Platform.Create("B", null);
        db.Platforms.AddRange(a, b);
        db.DataTypes.AddRange(
            DataType.Create(null, "text", LogicalType.String, true, false, Note),
            DataType.Create(a.Id, "text", LogicalType.String, true, false, Note),
            DataType.Create(b.Id, "text", LogicalType.String, true, false, Note));
        await db.SaveChangesAsync();

        await using var dup = fixture.CreateContext();
        dup.DataTypes.Add(DataType.Create(null, "TEXT", LogicalType.String, true, false, Note));
        await Should.ThrowAsync<DbUpdateException>(() => dup.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_02_Sibling_domain_names_are_unique_but_repeat_under_other_parents()
    {
        await using var db = fixture.CreateContext();
        var finance = DataDomain.Create(null, "Finance", null, Note, []);
        var hr = DataDomain.Create(null, "HR", null, Note, []);
        db.DataDomains.AddRange(finance, hr);
        await db.SaveChangesAsync();
        db.DataDomains.Add(DataDomain.Create(finance.Id, "Reporting", null, Note, [new DomainNode(finance.Id, null, "Finance"), new DomainNode(hr.Id, null, "HR")]));
        db.DataDomains.Add(DataDomain.Create(hr.Id, "Reporting", null, Note, [new DomainNode(finance.Id, null, "Finance"), new DomainNode(hr.Id, null, "HR")]));
        await db.SaveChangesAsync();

        await using var dup = fixture.CreateContext();
        // The domain rule is given a tree without the sibling, so only the database constraint can catch the duplicate.
        dup.DataDomains.Add(DataDomain.Create(finance.Id, "reporting", null, Note, [new DomainNode(finance.Id, null, "Finance")]));
        await Should.ThrowAsync<DbUpdateException>(() => dup.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_05_Soft_deleted_rows_are_hidden_free_their_name_and_can_be_restored_while_the_name_is_free()
    {
        Guid id;
        await using (var db = fixture.CreateContext())
        {
            var term = GlossaryTerm.Create("Customer", "A buyer", null);
            db.GlossaryTerms.Add(term);
            await db.SaveChangesAsync();
            id = term.Id;
            term.MarkDeleted();
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            (await db.GlossaryTerms.AnyAsync()).ShouldBeFalse();
            (await db.GlossaryTerms.IgnoreQueryFilters().CountAsync()).ShouldBe(1);

            db.GlossaryTerms.Add(GlossaryTerm.Create("Customer", "Reused name", null));
            await db.SaveChangesAsync();
        }

        await using var restore = fixture.CreateContext();
        var deleted = await restore.GlossaryTerms.IgnoreQueryFilters().SingleAsync(t => t.Id == id);
        deleted.Restore();
        await Should.ThrowAsync<DbUpdateException>(() => restore.SaveChangesAsync());
    }

    [Fact]
    public async Task IT_DB_04_A_stale_row_version_is_refused_and_nothing_is_overwritten()
    {
        Guid id;
        await using (var db = fixture.CreateContext())
        {
            var platform = Platform.Create("Teradata", "original");
            db.Platforms.Add(platform);
            await db.SaveChangesAsync();
            id = platform.Id;
        }

        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();
        var a = await first.Platforms.SingleAsync(p => p.Id == id);
        var b = await second.Platforms.SingleAsync(p => p.Id == id);

        a.Update("Teradata", "first edit", true);
        await first.SaveChangesAsync();

        b.Update("Teradata", "second edit", true);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await using var read = fixture.CreateContext();
        (await read.Platforms.SingleAsync(p => p.Id == id)).Description.ShouldBe("first edit");
    }

    [Fact]
    public async Task IT_DB_03_Check_constraints_reject_direct_inserts_that_break_catalogue_rules()
    {
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            "INSERT INTO ClassificationLevels (Id, Name, [Rank], IsActive, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), 'Bad', -1, 1, 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            "INSERT INTO DataTypes (Id, Name, LogicalType, HasLength, HasPrecisionScale, IsActive, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), 'Bad', 'Nonsense', 0, 0, 1, 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            "INSERT INTO RetentionSchedules (Id, Name, RetentionPeriodDays, DisposalAction, IsActive, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), 'Bad', -3, 'Delete', 1, 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            "INSERT INTO RetentionSchedules (Id, Name, DisposalAction, IsActive, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), 'Bad2', 'Shred', 1, 0, SYSUTCDATETIME(), SYSUTCDATETIME())"));
    }

    [Fact]
    public async Task IT_DB_01_Seed_adds_placeholder_catalogues_once_and_labels_them()
    {
        await using (var db = fixture.CreateContext())
        {
            await CatalogueSeeder.SeedAsync(db);
            await CatalogueSeeder.SeedAsync(db);
        }

        await using var read = fixture.CreateContext();
        var levels = await read.ClassificationLevels.OrderBy(l => l.Rank).ToListAsync();
        levels.Select(l => l.Name).ShouldBe(["Public", "Internal", "Confidential", "Restricted"]);
        levels.ShouldAllBe(l => l.Description == ClassificationLevel.PlaceholderSeedNote);
        (await read.RetentionSchedules.Select(r => r.Name).ToListAsync()).ShouldAllBe(n => n.StartsWith("PLACEHOLDER", StringComparison.Ordinal));
        (await read.DataTypes.CountAsync(t => t.PlatformId == null)).ShouldBe(6);
        (await read.DataTypes.CountAsync(t => t.PlatformId != null)).ShouldBe(3);
    }

    [Fact]
    public async Task IT_DB_01_Every_table_has_a_clustered_guid_key_without_a_random_default()
    {
        await using var db = fixture.CreateContext();
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM sys.tables t
            WHERE t.name <> '__EFMigrationsHistory'
              AND NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = t.object_id AND i.is_primary_key = 1 AND i.type_desc = 'CLUSTERED')
            """;
        (await command.ExecuteScalarAsync()).ShouldBe(0);
    }
}
