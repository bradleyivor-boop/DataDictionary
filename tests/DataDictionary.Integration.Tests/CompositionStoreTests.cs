using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Common;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class CompositionStoreTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private sealed class FixedClock : DataDictionary.Application.Abstractions.IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    }

    private Guid _textType;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await CatalogueSeeder.SeedAsync(db);
        _textType = db.DataTypes.Single(t => t.Name == "Text").Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithAsync<T>(Func<DataDictionaryDbContext, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(db);
    }

    private Task<Guid> ObjectAsync(string name) => WithAsync(async db =>
        (await new ObjectStore(db).SaveAsync(new ObjectDetail { Name = name }, CancellationToken.None)).Id);

    private Task<ObjectRelations> LinkAsync(Guid parent, Guid child, string role, int min = 0, int? max = 1) =>
        WithAsync(db => new CompositionStore(db).AddAsync(
            new CompositionEntry { ParentObjectId = parent, ChildObjectId = child, RoleName = role, MinOccurs = min, MaxOccurs = max }, CancellationToken.None));

    private Task<ObjectRelations> RelationsAsync(Guid id) => WithAsync(db => new CompositionStore(db).RelationsAsync(id, CancellationToken.None));

    private Task<int> AddFieldAsync(Guid objectId, string name, string? classification = null) => WithAsync(async db =>
    {
        Guid? level = classification is null ? null : db.ClassificationLevels.Single(c => c.Name == classification).Id;
        await new ItemStore(db, new FixedClock()).SaveAsync(new ItemDetail
        {
            ObjectId = objectId, FieldName = name, FieldLabel = name, DataTypeId = _textType, ClassificationId = level,
        }, CancellationToken.None);
        return 0;
    });

    [Fact]
    public async Task IT_API_01_A_link_is_added_shown_on_both_objects_updated_and_removed()
    {
        var order = await ObjectAsync("Order");
        var line = await ObjectAsync("Order line");

        var added = await LinkAsync(order, line, "Lines", 1, null);

        added.Contains.ShouldHaveSingleItem().ChildName.ShouldBe("Order line");
        added.Contains[0].MaxOccurs.ShouldBeNull();
        added.CanEditStructure.ShouldBeTrue();
        var usedBy = (await RelationsAsync(line)).UsedBy.ShouldHaveSingleItem();
        usedBy.ParentName.ShouldBe("Order");
        usedBy.RoleName.ShouldBe("Lines");

        var entry = added.Contains[0];
        entry.RoleName = "Order lines";
        entry.MaxOccurs = 50;
        var updated = await WithAsync(db => new CompositionStore(db).UpdateAsync(entry, CancellationToken.None));
        updated.Contains.Single().RoleName.ShouldBe("Order lines");

        var removed = await WithAsync(db => new CompositionStore(db).RemoveAsync(updated.Contains[0].Id, updated.Contains[0].RowVersion, CancellationToken.None));
        removed.Contains.ShouldBeEmpty();
        (await RelationsAsync(line)).UsedBy.ShouldBeEmpty();
    }

    [Fact]
    public async Task UT_COMP_01_02_Self_links_and_cycles_are_refused_with_the_whole_path()
    {
        var customer = await ObjectAsync("Customer");
        var address = await ObjectAsync("Address");
        var country = await ObjectAsync("Country");
        await LinkAsync(customer, address, "address");
        await LinkAsync(address, country, "country");

        (await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(customer, customer, "self"))).RuleId.ShouldBe("R-COMP-01");

        var ex = await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(country, customer, "customer"));
        ex.RuleId.ShouldBe("R-COMP-02");
        ex.Message.ShouldContain("Customer → Address → Country → Customer");
    }

    [Fact]
    public async Task UT_COMP_03_Role_names_are_unique_per_parent_and_the_database_agrees()
    {
        var parent = await ObjectAsync("Customer");
        var home = await ObjectAsync("Home address");
        var work = await ObjectAsync("Work address");
        await LinkAsync(parent, home, "Address");

        (await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(parent, work, "address"))).RuleId.ShouldBe("R-COMP-03");
        (await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(parent, work, "Bad", 3, 2))).RuleId.ShouldBe("R-COMP-04");

        await using var raw = new SqlConnection(fixture.ConnectionString);
        await raw.OpenAsync();
#pragma warning disable CA2100
        await using var command = new SqlCommand(
            $"INSERT INTO ObjectCompositions (Id, ParentObjectId, ChildObjectId, RoleName, MinOccurs, IsDeleted, CreatedUtc, ModifiedUtc) VALUES (NEWID(), '{parent}', '{work}', 'ADDRESS', 0, 0, SYSUTCDATETIME(), SYSUTCDATETIME())", raw);
#pragma warning restore CA2100
        await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task UT_COMP_05_Structure_changes_need_a_Draft_revision_and_a_missing_object_is_reported()
    {
        var parent = await ObjectAsync("Customer");
        var child = await ObjectAsync("Address");
        await LinkAsync(parent, child, "address");
        await WithAsync(db => Task.FromResult(db.Database.ExecuteSqlRaw("UPDATE DictionaryObjectRevisions SET State = 'Approved' WHERE ObjectId = {0}", parent)));

        var phone = await ObjectAsync("Phone");
        (await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(parent, phone, "phone"))).RuleId.ShouldBe("R-COMP-06");
        (await RelationsAsync(parent)).CanEditStructure.ShouldBeFalse();
        var link = (await RelationsAsync(parent)).Contains.Single();
        (await Should.ThrowAsync<RuleViolationException>(() => WithAsync(db => new CompositionStore(db).RemoveAsync(link.Id, link.RowVersion, CancellationToken.None))))
            .RuleId.ShouldBe("R-COMP-06");

        await Should.ThrowAsync<NotFoundException>(() => RelationsAsync(Guid.NewGuid()));
        var other = await ObjectAsync("Other");
        await Should.ThrowAsync<RuleViolationException>(() => LinkAsync(other, Guid.NewGuid(), "ghost"));
    }

    [Fact]
    public async Task AC_P1_07_A_stale_link_edit_is_refused()
    {
        var parent = await ObjectAsync("Customer");
        var child = await ObjectAsync("Address");
        var added = (await LinkAsync(parent, child, "address")).Contains.Single();
        var stale = new CompositionEntry { Id = added.Id, RoleName = "stale", MinOccurs = 0, MaxOccurs = 1, RowVersion = added.RowVersion };
        added.RoleName = "fresh";
        await WithAsync(db => new CompositionStore(db).UpdateAsync(added, CancellationToken.None));

        await Should.ThrowAsync<ConcurrencyConflictException>(() => WithAsync(db => new CompositionStore(db).UpdateAsync(stale, CancellationToken.None)));
    }

    [Fact]
    public async Task UT_COMP_04_The_canonical_list_gathers_own_and_contained_fields_with_paths_and_repeats_identically()
    {
        var order = await ObjectAsync("Order");
        var line = await ObjectAsync("Order line");
        var product = await ObjectAsync("Product");
        await LinkAsync(order, line, "Lines", 1, null);
        await LinkAsync(line, product, "Product");
        await AddFieldAsync(order, "OrderNumber", "Internal");
        await AddFieldAsync(line, "Quantity");
        await AddFieldAsync(product, "Sku");

        var first = await WithAsync(db => new CompositionStore(db).CanonicalListAsync(order, true, CancellationToken.None));
        var second = await WithAsync(db => new CompositionStore(db).CanonicalListAsync(order, true, CancellationToken.None));

        first.Select(f => (f.Path, f.FieldName)).ShouldBe([("", "OrderNumber"), ("Lines", "Quantity"), ("Lines.Product", "Sku")]);
        first.Select(f => f.Path).ShouldBe(second.Select(f => f.Path));
        first[0].IsOwn.ShouldBeTrue();
        first[0].ClassificationName.ShouldBe("Internal");
        first[1].IsOwn.ShouldBeFalse();
        first[1].ObjectName.ShouldBe("Order line");
        first[1].DataTypeName.ShouldBe("Text");

        (await WithAsync(db => new CompositionStore(db).CanonicalListAsync(order, false, CancellationToken.None))).ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => WithAsync(db => new CompositionStore(db).CanonicalListAsync(Guid.NewGuid(), true, CancellationToken.None)));
    }

    [Fact]
    public async Task UT_COMP_04_Retired_contained_objects_are_flagged_and_approved_content_is_what_readers_get()
    {
        var parent = await ObjectAsync("Customer");
        var child = await ObjectAsync("Legacy address");
        await LinkAsync(parent, child, "address");
        await AddFieldAsync(child, "Street");
        await WithAsync(db => Task.FromResult(db.Database.ExecuteSqlRaw("UPDATE DictionaryObjects SET LifecycleStatus = 'Retired' WHERE Id = {0}", child)));
        await WithAsync(db => Task.FromResult(db.Database.ExecuteSqlRaw("UPDATE DictionaryItemRevisions SET State = 'Approved'")));

        var forReaders = await WithAsync(db => new CompositionStore(db).CanonicalListAsync(parent, false, CancellationToken.None));

        forReaders.ShouldHaveSingleItem().ObjectIsRetired.ShouldBeTrue();
    }

    [Fact]
    public async Task AC_P1_11_Deleting_an_object_removes_its_links_and_restoring_brings_them_back()
    {
        var parent = await ObjectAsync("Customer");
        var child = await ObjectAsync("Address");
        await LinkAsync(parent, child, "address");
        var detail = await WithAsync(db => new ObjectStore(db).GetAsync(child, true, CancellationToken.None));

        await WithAsync(async db =>
        {
            await new ObjectStore(db).DeleteAsync(child, detail!.RowVersion, CancellationToken.None);
            return 0;
        });
        (await RelationsAsync(parent)).Contains.ShouldBeEmpty();

        await WithAsync(db => new ObjectStore(db).RestoreAsync(child, CancellationToken.None));
        (await RelationsAsync(parent)).Contains.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_deep_chain_is_cut_off_at_depth_ten_in_the_canonical_list()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 13; i++)
        {
            ids.Add(await ObjectAsync($"Level {i:00}"));
            await AddFieldAsync(ids[^1], $"F{i:00}");
        }

        for (var i = 0; i < ids.Count - 1; i++)
        {
            await LinkAsync(ids[i], ids[i + 1], "next");
        }

        var list = await WithAsync(db => new CompositionStore(db).CanonicalListAsync(ids[0], true, CancellationToken.None));

        list.Count.ShouldBe(11);
        list[^1].Path.Split('.').Length.ShouldBe(10);
    }

    [Fact]
    public async Task The_tree_nests_contained_objects_under_their_parent_with_role_and_own_fields()
    {
        var order = await ObjectAsync("Order");
        var line = await ObjectAsync("Order line");
        var product = await ObjectAsync("Product");
        await LinkAsync(order, line, "Lines", 1, null);
        await LinkAsync(line, product, "Product");
        await AddFieldAsync(order, "OrderNumber");
        await AddFieldAsync(line, "Quantity");
        await AddFieldAsync(line, "Price");

        var tree = await WithAsync(db => new CompositionStore(db).TreeAsync(order, true, CancellationToken.None));

        tree.ObjectName.ShouldBe("Order");
        tree.Role.ShouldBeNull();
        tree.Fields.Select(f => f.FieldName).ShouldBe(["OrderNumber"]);
        var child = tree.Children.ShouldHaveSingleItem();
        child.ObjectName.ShouldBe("Order line");
        child.Role.ShouldBe("Lines");
        child.MaxOccurs.ShouldBeNull();
        child.Path.ShouldBe("Lines");
        child.Fields.Select(f => f.FieldName).ShouldBe(["Price", "Quantity"]);
        child.Children.ShouldHaveSingleItem().Path.ShouldBe("Lines.Product");

        (await WithAsync(db => new CompositionStore(db).TreeAsync(order, false, CancellationToken.None))).Fields.ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => WithAsync(db => new CompositionStore(db).TreeAsync(Guid.NewGuid(), true, CancellationToken.None)));
    }
}
