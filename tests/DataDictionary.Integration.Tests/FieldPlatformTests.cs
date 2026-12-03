using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Common;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

/// <summary>R-ITEM-21: a field can say which platform it lives on; platform-specific data types must match it.</summary>
[Collection(LocalDbTestGroup.Name)]
public class FieldPlatformTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private sealed class FixedClock : DataDictionary.Application.Abstractions.IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    }

    private Guid _object;
    private Guid _sqlServer;
    private Guid _oracle;
    private Guid _sqlServerText;
    private Guid _logicalText;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await CatalogueSeeder.SeedAsync(db);
        _sqlServer = db.Platforms.Single(p => p.Name == "SQL Server").Id;
        _sqlServerText = db.DataTypes.Single(t => t.Name == "nvarchar").Id;
        _logicalText = db.DataTypes.Single(t => t.Name == "Text").Id;
        var oracle = await new CatalogueStore(db).SaveAsync(CatalogueKind.Platform, new CatalogueEntry { Name = "Oracle" }, CancellationToken.None);
        _oracle = oracle.Id;
        _object = (await new ObjectStore(db).SaveAsync(new ObjectDetail { Name = "Customer" }, CancellationToken.None)).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithAsync<T>(Func<DataDictionaryDbContext, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(db);
    }

    private Task<ItemDetail> SaveAsync(string name, Guid type, Guid? platform) =>
        WithAsync(db => new ItemStore(db, new FixedClock()).SaveAsync(
            new ItemDetail { ObjectId = _object, FieldName = name, FieldLabel = name, DataTypeId = type, PlatformId = platform }, CancellationToken.None));

    [Fact]
    public async Task UT_ITEM_21_A_field_keeps_its_platform_and_the_detail_and_list_name_it()
    {
        var saved = await SaveAsync("Name", _sqlServerText, _sqlServer);

        saved.PlatformId.ShouldBe(_sqlServer);
        saved.PlatformName.ShouldBe("SQL Server");

        var list = await WithAsync(db => new ItemStore(db, new FixedClock()).ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 0, 10)), true, false, CancellationToken.None));
        list.Items.Single().PlatformName.ShouldBe("SQL Server");
        list.Items.Single().RowVersion.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task UT_ITEM_21_A_platform_is_optional_and_general_types_fit_any_platform()
    {
        (await SaveAsync("NoPlatform", _sqlServerText, null)).PlatformId.ShouldBeNull();
        (await SaveAsync("OnOracle", _logicalText, _oracle)).PlatformName.ShouldBe("Oracle");
    }

    [Fact]
    public async Task UT_ITEM_21_A_data_type_of_another_platform_is_refused()
    {
        var ex = await Should.ThrowAsync<RuleViolationException>(() => SaveAsync("Mismatch", _sqlServerText, _oracle));

        ex.RuleId.ShouldBe("R-ITEM-21");
        ex.Message.ShouldContain("different platform");
    }

    [Fact]
    public async Task UT_ITEM_21_A_missing_platform_is_refused_and_the_preview_reports_it_beside_the_field()
    {
        var detail = new ItemDetail { ObjectId = _object, FieldName = "X", FieldLabel = "X", DataTypeId = _logicalText, PlatformId = Guid.NewGuid() };

        (await Should.ThrowAsync<RuleViolationException>(() => WithAsync(db => new ItemStore(db, new FixedClock()).SaveAsync(detail, CancellationToken.None))))
            .RuleId.ShouldBe("R-ITEM-21");

        var preview = await WithAsync(db => new ItemStore(db, new FixedClock()).PreviewAsync(detail, null, CancellationToken.None));
        preview.Issues.ShouldContain(i => i.RuleId == "R-ITEM-21" && i.Field == "PlatformId");
    }

    [Fact]
    public async Task The_platform_shows_how_many_fields_use_it_links_by_filter_and_cannot_be_deleted_while_used()
    {
        await SaveAsync("Name", _sqlServerText, _sqlServer);
        await SaveAsync("Code", _logicalText, _oracle);

        var entry = (await WithAsync(db => new CatalogueStore(db).GetAsync(CatalogueKind.Platform, _oracle, CancellationToken.None)))!;
        entry.UsedByFields.ShouldBe(1);

        var onOracle = await WithAsync(db => new ItemStore(db, new FixedClock()).ListAsync(
            new ItemQuery(null, new PagedQuery(null, null, false, 0, 10)) { PlatformId = _oracle }, true, false, CancellationToken.None));
        onOracle.Items.Select(i => i.FieldName).ShouldBe(["Code"]);

        (await Should.ThrowAsync<RuleViolationException>(() => WithAsync(async db =>
        {
            await new CatalogueStore(db).DeleteAsync(CatalogueKind.Platform, _oracle, entry.RowVersion, CancellationToken.None);
            return 0;
        }))).RuleId.ShouldBe("R-CAT-01");
    }

    [Fact]
    public async Task The_field_lookups_offer_active_platforms_and_say_which_platform_each_data_type_belongs_to()
    {
        var lookups = await WithAsync(db => new ItemStore(db, new FixedClock()).LookupsAsync(CancellationToken.None));

        lookups.Platforms.Select(p => p.Name).ShouldBe(["Oracle", "SQL Server"]);
        lookups.DataTypes.Single(t => t.Name == "nvarchar").PlatformId.ShouldBe(_sqlServer);
        lookups.DataTypes.Single(t => t.Name == "Text").PlatformId.ShouldBeNull();
    }

    [Fact]
    public async Task The_object_list_and_summary_show_the_golden_record_platform_retention_and_a_row_version_for_delete()
    {
        await using var db = fixture.CreateContext();
        var store = new ObjectStore(db);
        var created = await store.SaveAsync(new ObjectDetail { Name = "Order", GoldenRecordPlatformId = _sqlServer }, CancellationToken.None);

        created.GoldenRecordPlatformName.ShouldBe("SQL Server");

        var list = await store.ListAsync(new PagedQuery(null, null, false, 0, 10), ObjectFilter.None, true, false, CancellationToken.None);
        var row = list.Items.Single(o => o.Name == "Order");
        row.PlatformName.ShouldBe("SQL Server");
        row.RowVersion.ShouldNotBeNullOrEmpty();
        list.Items.Single(o => o.Name == "Customer").PlatformName.ShouldBeNull();
    }
}
