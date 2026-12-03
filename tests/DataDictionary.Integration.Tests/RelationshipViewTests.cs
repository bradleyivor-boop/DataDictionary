using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Infrastructure.Persistence;
using Shouldly;

namespace DataDictionary.Integration.Tests;

/// <summary>The "what fits where" views: object summary counts, catalogue "used by" counts and filtered lists.</summary>
[Collection(LocalDbTestGroup.Name)]
public class RelationshipViewTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private sealed class FixedClock : DataDictionary.Application.Abstractions.IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    }

    private Guid _text;
    private Guid _whole;
    private Guid _internal;
    private Guid _restricted;
    private Guid _schedule;
    private Guid _platform;
    private Guid _domain;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await CatalogueSeeder.SeedAsync(db);
        _text = db.DataTypes.Single(t => t.Name == "Text").Id;
        _whole = db.DataTypes.Single(t => t.Name == "Whole number").Id;
        _internal = db.ClassificationLevels.Single(c => c.Name == "Internal").Id;
        _restricted = db.ClassificationLevels.Single(c => c.Name == "Restricted").Id;
        _schedule = db.RetentionSchedules.First(r => r.RetentionPeriodDays != null).Id;
        _platform = db.Platforms.Single().Id;
        var store = new CatalogueStore(db);
        var domain = await store.SaveAsync(CatalogueKind.Domain, new CatalogueEntry { Name = "Sales", ChangeNote = "n" }, CancellationToken.None);
        _domain = domain.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithAsync<T>(Func<DataDictionaryDbContext, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(db);
    }

    private Task<ObjectDetail> NewObjectAsync(string name, Guid? domain = null, Guid? retention = null, Guid? platform = null) =>
        WithAsync(db => new ObjectStore(db).SaveAsync(
            new ObjectDetail { Name = name, DomainId = domain, RetentionScheduleId = retention, GoldenRecordPlatformId = platform }, CancellationToken.None));

    private Task<ItemDetail> NewFieldAsync(Guid objectId, string name, Guid type, Guid? classification = null, Action<ItemDetail>? tweak = null) =>
        WithAsync(db =>
        {
            var detail = new ItemDetail { ObjectId = objectId, FieldName = name, FieldLabel = name, DataTypeId = type, ClassificationId = classification };
            tweak?.Invoke(detail);
            return new ItemStore(db, new FixedClock()).SaveAsync(detail, CancellationToken.None);
        });

    [Fact]
    public async Task The_object_summary_counts_fields_personal_data_special_category_and_names_the_domain()
    {
        var customer = await NewObjectAsync("Customer", _domain);
        await NewFieldAsync(customer.Id, "Name", _text, _internal);
        await NewFieldAsync(customer.Id, "Email", _text, _internal, d => { d.ContainsPii = true; d.PiiCategory = "Email"; d.MaskingRule = "mask"; });
        await NewFieldAsync(customer.Id, "Health", _text, _restricted, d => { d.SpecialCategory = "Health"; d.MaskingRule = "mask"; });

        var detail = (await WithAsync(db => new ObjectStore(db).GetAsync(customer.Id, true, CancellationToken.None)))!;

        detail.DomainName.ShouldBe("Sales");
        detail.FieldCount.ShouldBe(3);
        detail.PiiFieldCount.ShouldBe(2);
        detail.SpecialCategoryFieldCount.ShouldBe(1);
    }

    [Fact]
    public async Task Catalogue_entries_show_how_many_objects_and_fields_use_them()
    {
        var customer = await NewObjectAsync("Customer", _domain, _schedule, _platform);
        await NewObjectAsync("Order", _domain);
        await NewFieldAsync(customer.Id, "Name", _text, _internal);
        await NewFieldAsync(customer.Id, "Age", _whole, _internal);

        async Task<CatalogueEntry> EntryAsync(CatalogueKind kind, Guid id) =>
            (await WithAsync(db => new CatalogueStore(db).GetAsync(kind, id, CancellationToken.None)))!;

        var domain = await EntryAsync(CatalogueKind.Domain, _domain);
        domain.UsedByObjects.ShouldBe(2);

        var text = await EntryAsync(CatalogueKind.DataType, _text);
        text.UsedByFields.ShouldBe(1);
        (await EntryAsync(CatalogueKind.Classification, _internal)).UsedByFields.ShouldBe(2);
        (await EntryAsync(CatalogueKind.Classification, _restricted)).UsedByFields.ShouldBe(0);

        var schedule = await EntryAsync(CatalogueKind.Retention, _schedule);
        schedule.UsedByObjects.ShouldBe(1);
        schedule.UsedByFields.ShouldBe(2);

        (await EntryAsync(CatalogueKind.Platform, _platform)).UsedByObjects.ShouldBe(1);

        var list = await WithAsync(db => new CatalogueStore(db).ListAsync(CatalogueKind.Classification, new PagedQuery(null, "Rank", false, 0, 10), CancellationToken.None));
        list.Items.Single(i => i.Name == "Internal").UsedByFields.ShouldBe(2);
        list.Items.Single(i => i.Name == "Public").UsedByFields.ShouldBe(0);
    }

    [Fact]
    public async Task Lists_can_be_filtered_by_the_reference_data_entry_they_use()
    {
        var customer = await NewObjectAsync("Customer", _domain, _schedule);
        var order = await NewObjectAsync("Order");
        await NewFieldAsync(customer.Id, "Name", _text, _internal);
        await NewFieldAsync(order.Id, "Number", _whole, _restricted);

        var inDomain = await WithAsync(db => new ObjectStore(db).ListAsync(new PagedQuery(null, null, false, 0, 10),
            new ObjectFilter(_domain, null, null), true, false, CancellationToken.None));
        inDomain.Items.Select(o => o.Name).ShouldBe(["Customer"]);

        var withSchedule = await WithAsync(db => new ObjectStore(db).ListAsync(new PagedQuery(null, null, false, 0, 10),
            new ObjectFilter(null, _schedule, null), true, false, CancellationToken.None));
        withSchedule.Items.Select(o => o.Name).ShouldBe(["Customer"]);

        async Task<IEnumerable<string>> FieldsAsync(ItemQuery query) =>
            (await WithAsync(db => new ItemStore(db, new FixedClock()).ListAsync(query, true, false, CancellationToken.None))).Items.Select(i => i.FieldName);

        var paging = new PagedQuery(null, null, false, 0, 10);
        (await FieldsAsync(new ItemQuery(null, paging) { DataTypeId = _whole })).ShouldBe(["Number"]);
        (await FieldsAsync(new ItemQuery(null, paging) { ClassificationId = _internal })).ShouldBe(["Name"]);
        (await FieldsAsync(new ItemQuery(null, paging) { RetentionScheduleId = _schedule })).ShouldBe(["Name"]);
        (await FieldsAsync(new ItemQuery(null, paging) { DataTypeId = _text, ClassificationId = _restricted })).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_field_names_the_reference_data_it_uses_so_the_page_can_link_to_it()
    {
        var customer = await NewObjectAsync("Customer", retention: _schedule);
        var field = await NewFieldAsync(customer.Id, "Name", _text, _internal);

        field.ObjectName.ShouldBe("Customer");
        field.DataTypeName.ShouldBe("Text");
        field.ClassificationName.ShouldBe("Internal");
        field.RetentionScheduleName.ShouldNotBeNullOrEmpty();
        field.GlossaryTermName.ShouldBeNull();
    }

    [Fact]
    public async Task The_object_lookups_offer_every_object_for_the_contains_picker()
    {
        await NewObjectAsync("Customer");
        await NewObjectAsync("Order");

        var lookups = await WithAsync(db => new ObjectStore(db).LookupsAsync(CancellationToken.None));

        lookups.Objects.Select(o => o.Name).ShouldBe(["Customer", "Order"]);
    }
}
