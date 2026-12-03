using DataDictionary.Application.Catalogues;
using DataDictionary.Domain.Common;
using DataDictionary.Infrastructure.Persistence;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class CatalogueStoreTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private static readonly PagedQuery All = new(null, null, false, 0, 100);

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithStoreAsync<T>(Func<CatalogueStore, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(new CatalogueStore(db));
    }

    private Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry) =>
        WithStoreAsync(store => store.SaveAsync(kind, entry, CancellationToken.None));

    [Fact]
    public async Task IT_API_01_Platform_can_be_created_read_updated_and_deleted()
    {
        var created = await SaveAsync(CatalogueKind.Platform, new CatalogueEntry { Name = " Snowflake ", Description = "Warehouse" });
        created.Name.ShouldBe("Snowflake");
        created.RowVersion.ShouldNotBeNullOrEmpty();

        created.Description = "Cloud warehouse";
        var updated = await SaveAsync(CatalogueKind.Platform, created);
        updated.Description.ShouldBe("Cloud warehouse");
        updated.RowVersion.ShouldNotBe(created.RowVersion);

        await WithStoreAsync(async store =>
        {
            await store.DeleteAsync(CatalogueKind.Platform, updated.Id, updated.RowVersion, CancellationToken.None);
            return 0;
        });
        (await WithStoreAsync(store => store.GetAsync(CatalogueKind.Platform, updated.Id, CancellationToken.None))).ShouldBeNull();
    }

    [Fact]
    public async Task AC_P1_07_The_second_of_two_edits_is_refused_with_a_conflict_and_nothing_is_lost()
    {
        var created = await SaveAsync(CatalogueKind.Glossary, new CatalogueEntry { Name = "Customer", Description = "v1" });
        var mine = await WithStoreAsync(s => s.GetAsync(CatalogueKind.Glossary, created.Id, CancellationToken.None));
        var theirs = await WithStoreAsync(s => s.GetAsync(CatalogueKind.Glossary, created.Id, CancellationToken.None));

        mine!.Description = "mine";
        await SaveAsync(CatalogueKind.Glossary, mine);

        theirs!.Description = "theirs";
        await Should.ThrowAsync<ConcurrencyConflictException>(() => SaveAsync(CatalogueKind.Glossary, theirs));

        (await WithStoreAsync(s => s.GetAsync(CatalogueKind.Glossary, created.Id, CancellationToken.None)))!.Description.ShouldBe("mine");
    }

    [Fact]
    public async Task Updating_without_a_row_version_is_refused()
    {
        var created = await SaveAsync(CatalogueKind.Platform, new CatalogueEntry { Name = "P" });
        created.RowVersion = null;

        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.Platform, created))).RuleId.ShouldBe("R-CAT-01");
    }

    [Fact]
    public async Task IT_API_04_A_duplicate_name_is_a_rule_violation_not_a_database_error()
    {
        await SaveAsync(CatalogueKind.Glossary, new CatalogueEntry { Name = "Customer" });

        var ex = await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.Glossary, new CatalogueEntry { Name = "customer" }));
        ex.RuleId.ShouldBe("R-GLO-01");
    }

    [Fact]
    public async Task UT_CAT_01_Classification_without_approval_reference_is_refused_and_with_one_is_saved()
    {
        var bad = new CatalogueEntry { Name = "Secret", Rank = 5, ChangeNote = "add" };
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.Classification, bad))).RuleId.ShouldBe("R-CAT-01");

        bad.ApprovalReference = "SEC-9";
        (await SaveAsync(CatalogueKind.Classification, bad)).Rank.ShouldBe(5);
    }

    [Fact]
    public async Task UT_DOM_01_Domains_enforce_the_tree_rules_and_a_parent_with_children_cannot_be_deleted()
    {
        var root = await SaveAsync(CatalogueKind.Domain, new CatalogueEntry { Name = "Finance", ChangeNote = "add" });
        var child = await SaveAsync(CatalogueKind.Domain, new CatalogueEntry { Name = "Reporting", ParentId = root.Id, ChangeNote = "add" });
        child.ParentName.ShouldBe("Finance");

        root.ParentId = child.Id;
        root.ChangeNote = "move";
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.Domain, root))).RuleId.ShouldBe("R-DOM-01");

        var current = (await WithStoreAsync(s => s.GetAsync(CatalogueKind.Domain, root.Id, CancellationToken.None)))!;
        var ex = await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(async s =>
        {
            await s.DeleteAsync(CatalogueKind.Domain, root.Id, current.RowVersion, CancellationToken.None);
            return 0;
        }));
        ex.RuleId.ShouldBe("R-DOM-01");
    }

    [Fact]
    public async Task UT_CAT_01_A_platform_with_data_types_cannot_be_deleted_but_can_be_deactivated()
    {
        var platform = await SaveAsync(CatalogueKind.Platform, new CatalogueEntry { Name = "Oracle" });
        await SaveAsync(CatalogueKind.DataType, new CatalogueEntry
        {
            Name = "varchar2", ParentId = platform.Id, LogicalType = "String", HasLength = true, ChangeNote = "add",
        });

        var ex = await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(async s =>
        {
            await s.DeleteAsync(CatalogueKind.Platform, platform.Id, platform.RowVersion, CancellationToken.None);
            return 0;
        }));
        ex.Message.ShouldContain("deactivate");

        platform.IsActive = false;
        (await SaveAsync(CatalogueKind.Platform, platform)).IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Data_type_and_retention_enums_are_validated_with_a_clear_message()
    {
        var type = new CatalogueEntry { Name = "x", LogicalType = "Nope", ChangeNote = "add" };
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.DataType, type))).Message.ShouldContain("Logical type must be one of");

        var schedule = new CatalogueEntry { Name = "s", DisposalAction = "Shred", ChangeNote = "add", ApprovalReference = "P-1" };
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(CatalogueKind.Retention, schedule))).Message.ShouldContain("Disposal action must be one of");
    }

    [Fact]
    public async Task AC_P1_02_Lists_page_search_and_sort_on_the_server()
    {
        for (var i = 1; i <= 25; i++)
        {
            await SaveAsync(CatalogueKind.Glossary, new CatalogueEntry { Name = $"Term {i:00}" });
        }

        await SaveAsync(CatalogueKind.Glossary, new CatalogueEntry { Name = "Zebra" });

        var page = await WithStoreAsync(s => s.ListAsync(CatalogueKind.Glossary, new PagedQuery(null, null, false, 10, 10), CancellationToken.None));
        page.Total.ShouldBe(26);
        page.Items.Select(i => i.Name).ShouldBe(Enumerable.Range(11, 10).Select(i => $"Term {i:00}"));

        var found = await WithStoreAsync(s => s.ListAsync(CatalogueKind.Glossary, new PagedQuery("zeb", null, false, 0, 10), CancellationToken.None));
        found.Items.Select(i => i.Name).ShouldBe(["Zebra"]);

        var desc = await WithStoreAsync(s => s.ListAsync(CatalogueKind.Glossary, new PagedQuery(null, "Name", true, 0, 1), CancellationToken.None));
        desc.Items.Single().Name.ShouldBe("Zebra");

        var unknownSort = await WithStoreAsync(s => s.ListAsync(CatalogueKind.Glossary, new PagedQuery(null, "Id; DROP TABLE", false, 0, 1), CancellationToken.None));
        unknownSort.Items.Single().Name.ShouldBe("Term 01");
    }

    [Fact]
    public async Task Seeded_catalogues_list_and_lookups_offer_platforms_and_domains()
    {
        await using (var db = fixture.CreateContext())
        {
            await CatalogueSeeder.SeedAsync(db);
        }

        (await WithStoreAsync(s => s.ListAsync(CatalogueKind.Classification, new PagedQuery(null, "Rank", false, 0, 10), CancellationToken.None)))
            .Items.Select(i => i.Name).ShouldBe(["Public", "Internal", "Confidential", "Restricted"]);
        (await WithStoreAsync(s => s.LookupAsync(CatalogueKind.DataType, CancellationToken.None))).Select(l => l.Name).ShouldBe(["SQL Server"]);
        (await WithStoreAsync(s => s.LookupAsync(CatalogueKind.Glossary, CancellationToken.None))).ShouldBeEmpty();
    }
}
