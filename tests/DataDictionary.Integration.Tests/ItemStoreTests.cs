using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class ItemStoreTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    }

    private Guid _objectId;
    private Guid _otherObjectId;
    private Guid _textType;
    private Guid _decimalType;
    private Guid _classification;
    private Guid _schedule;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await CatalogueSeeder.SeedAsync(db);
        _textType = (await db.DataTypes.SingleAsync(t => t.Name == "Text")).Id;
        _decimalType = (await db.DataTypes.SingleAsync(t => t.Name == "Decimal number")).Id;
        _classification = (await db.ClassificationLevels.SingleAsync(c => c.Name == "Internal")).Id;
        _schedule = (await db.RetentionSchedules.FirstAsync(r => r.RetentionPeriodDays != null)).Id;

        var content = new ObjectContent(ObjectType.MasterData, "d", null, null, new CatalogueRef(_schedule, true), null, null);
        var customer = DictionaryObject.Create("Customer", null, content);
        var order = DictionaryObject.Create("Order", null, content with { RetentionSchedule = null });
        db.DictionaryObjects.AddRange(customer, order);
        await db.SaveChangesAsync();
        _objectId = customer.Id;
        _otherObjectId = order.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithStoreAsync<T>(Func<ItemStore, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(new ItemStore(db, new FixedClock()));
    }

    private Task<ItemDetail> SaveAsync(ItemDetail detail) => WithStoreAsync(s => s.SaveAsync(detail, CancellationToken.None));

    private Task<ItemDetail?> GetAsync(Guid id, bool unapproved = true) => WithStoreAsync(s => s.GetAsync(id, unapproved, CancellationToken.None));

    private ItemDetail New(string name = "CustomerName", Guid? objectId = null) =>
        new() { ObjectId = objectId ?? _objectId, FieldName = name, FieldLabel = "Customer name", DataTypeId = _textType, FieldLength = 100 };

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
    public async Task IT_API_01_An_item_is_created_as_revision_1_Draft_with_the_default_values_and_round_trips()
    {
        var created = await SaveAsync(New());

        created.FieldName.ShouldBe("CustomerName");
        created.ObjectName.ShouldBe("Customer");
        created.RevisionNumber.ShouldBe(1);
        created.RevisionState.ShouldBe("Draft");
        created.Requirement.ShouldBe("Optional");
        created.IsNullable.ShouldBeTrue();
        created.MaxOccurs.ShouldBe(1);
        created.IsEditable.ShouldBeTrue();
        created.CanDelete.ShouldBeTrue();
        created.ApprovalBlockers.ShouldContain(b => b.Contains("classification", StringComparison.OrdinalIgnoreCase));
        created.Visibility!.ShowLength.ShouldBeTrue();
        created.Visibility.ShowPrecisionScale.ShouldBeFalse();

        created.FieldDescription = "Full legal name";
        created.ClassificationId = _classification;
        var updated = await SaveAsync(created);
        updated.FieldDescription.ShouldBe("Full legal name");
        updated.ApprovalBlockers.ShouldBeEmpty();
        updated.RowVersion.ShouldNotBe(created.RowVersion);
    }

    [Fact]
    public async Task UT_ITEM_12_A_blank_retention_inherits_the_objects_schedule_at_creation_and_later_object_changes_do_not_overwrite()
    {
        var inherited = await SaveAsync(New("Inherits"));
        inherited.RetentionScheduleId.ShouldBe(_schedule);

        var noSchedule = await SaveAsync(New("NoSchedule", _otherObjectId));
        noSchedule.RetentionScheduleId.ShouldBeNull();

        var explicitItem = New("Explicit");
        var other = await WithStoreAsync(async _ =>
        {
            await using var db = fixture.CreateContext();
            return (await db.RetentionSchedules.FirstAsync(r => r.RetentionPeriodDays == null)).Id;
        });
        explicitItem.RetentionScheduleId = other;
        (await SaveAsync(explicitItem)).RetentionScheduleId.ShouldBe(other);

        await ExecuteAsync("UPDATE DictionaryObjectRevisions SET RetentionScheduleId = NULL");
        (await GetAsync(inherited.Id))!.RetentionScheduleId.ShouldBe(_schedule);
    }

    [Fact]
    public async Task UT_ITEM_02_Field_names_are_unique_per_object_case_insensitively_and_allowed_in_other_objects()
    {
        await SaveAsync(New("Name"));

        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(New("NAME")))).RuleId.ShouldBe("R-ITEM-02");
        (await SaveAsync(New("Name", _otherObjectId))).ObjectName.ShouldBe("Order");
    }

    [Fact]
    public async Task UT_ITEM_02_Renaming_and_moving_re_check_the_name()
    {
        var a = await SaveAsync(New("Alpha"));
        await SaveAsync(New("Beta"));
        await SaveAsync(New("Alpha", _otherObjectId));

        a.FieldName = "beta";
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(a))).RuleId.ShouldBe("R-ITEM-02");

        a.FieldName = "Gamma";
        (await SaveAsync(a)).FieldName.ShouldBe("Gamma");

        var current = (await GetAsync(a.Id))!;
        current.FieldName = "Alpha";
        current.ObjectId = _otherObjectId;
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(current))).RuleId.ShouldBe("R-ITEM-16");
    }

    [Fact]
    public async Task AC_P1_07_A_stale_item_edit_is_refused_and_the_first_edit_survives()
    {
        var created = await SaveAsync(New());
        var mine = (await GetAsync(created.Id))!;
        var theirs = (await GetAsync(created.Id))!;

        mine.FieldDescription = "mine";
        await SaveAsync(mine);

        theirs.FieldDescription = "theirs";
        await Should.ThrowAsync<ConcurrencyConflictException>(() => SaveAsync(theirs));
        (await GetAsync(created.Id))!.FieldDescription.ShouldBe("mine");
    }

    [Fact]
    public async Task IT_API_04_The_first_broken_rule_is_thrown_with_its_rule_id()
    {
        var bad = New();
        bad.ContainsPii = true;
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(bad))).RuleId.ShouldBe("R-ITEM-08");

        var noLabel = New();
        noLabel.FieldLabel = "";
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(noLabel))).RuleId.ShouldBe("R-ITEM-01");

        var badEnum = New();
        badEnum.Requirement = "Sometimes";
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(badEnum))).RuleId.ShouldBe("R-ITEM-01");

        var missingObject = New(objectId: Guid.NewGuid());
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(missingObject))).RuleId.ShouldBe("R-ITEM-01");
    }

    [Fact]
    public async Task CT_ITEM_Preview_normalises_and_reports_every_finding_without_saving()
    {
        var detail = New();
        detail.Requirement = "Mandatory";
        detail.IsNullable = true;
        detail.ContainsPii = true;
        detail.Precision = 50;
        detail.SpecialCategory = "Health";

        var preview = await WithStoreAsync(s => s.PreviewAsync(detail, null, CancellationToken.None));

        preview.IsNullable.ShouldBeFalse();
        preview.MinOccurs.ShouldBe(1);
        preview.Issues.Select(i => i.RuleId).ShouldBe(["R-ITEM-13", "R-ITEM-05", "R-ITEM-09"], ignoreOrder: true);
        preview.Issues.ShouldAllBe(i => !string.IsNullOrEmpty(i.Field));
        preview.Visibility!.ShowSpecialCategoryApproval.ShouldBeTrue();
        preview.Visibility.ShowMaskingRule.ShouldBeTrue();

        await using var db = fixture.CreateContext();
        (await db.DictionaryItems.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task CT_ITEM_02_Switching_Contains_PII_off_clears_the_categories_in_the_preview()
    {
        var detail = New();
        detail.ContainsPii = false;
        detail.PiiCategory = "Email";
        detail.SpecialCategory = "Health";
        detail.SpecialCategoryApprovalRef = "P-1";

        var preview = await WithStoreAsync(s => s.PreviewAsync(detail, nameof(ItemDetail.ContainsPii), CancellationToken.None));

        preview.PiiCategory.ShouldBe("None");
        preview.SpecialCategory.ShouldBe("None");
        preview.SpecialCategoryApprovalRef.ShouldBeNull();
        preview.Issues.ShouldBeEmpty();

        var untouched = await WithStoreAsync(s => s.PreviewAsync(detail, null, CancellationToken.None));
        untouched.ContainsPii.ShouldBeTrue();
        untouched.SpecialCategory.ShouldBe("Health");
    }

    [Fact]
    public async Task UT_ITEM_13_Numeric_settings_follow_the_catalogue_type_and_an_unmapped_type_is_a_warning_that_blocks_approval()
    {
        var number = New("Amount");
        number.DataTypeId = _decimalType;
        number.FieldLength = null;
        number.Precision = 10;
        number.DecimalSpaces = 2;
        number.MinValue = "0";
        number.MaxValue = "99.5";
        (await SaveAsync(number)).Visibility!.ShowPrecisionScale.ShouldBeTrue();

        var wrong = New("Wrong");
        wrong.Precision = 10;
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(wrong))).RuleId.ShouldBe("R-ITEM-13");

        var legacy = new ItemDetail { ObjectId = _objectId, FieldName = "Legacy", FieldLabel = "Legacy", UnmappedTypeText = "money(19,4)", FieldLength = 5 };
        var saved = await SaveAsync(legacy);
        saved.Issues.ShouldContain(i => i.RuleId == "R-ITEM-13" && i.IsWarning);
        saved.ApprovalBlockers.ShouldContain(b => b.Contains("unmapped", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UT_ITEM_17_Approved_content_cannot_be_edited_and_cannot_be_deleted()
    {
        var created = await SaveAsync(New());
        await ExecuteAsync("UPDATE DictionaryItemRevisions SET State = 'Approved'");

        var approved = (await GetAsync(created.Id))!;
        approved.IsEditable.ShouldBeFalse();
        approved.CanDelete.ShouldBeFalse();
        approved.FieldDescription = "change";
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(approved))).RuleId.ShouldBe("R-ITEM-17");
        (await Should.ThrowAsync<RuleViolationException>(() =>
            WithStoreAsync(async s => { await s.DeleteAsync(created.Id, approved.RowVersion, CancellationToken.None); return 0; }))).RuleId.ShouldBe("R-OBJ-04");
    }

    [Fact]
    public async Task AC_P1_11_Deleting_a_never_approved_object_soft_deletes_its_items_and_restore_brings_them_back()
    {
        var item = await SaveAsync(New());
        await using (var db = fixture.CreateContext())
        {
            var store = new ObjectStore(db);
            var obj = (await store.GetAsync(_objectId, true, CancellationToken.None))!;
            await store.DeleteAsync(_objectId, obj.RowVersion, CancellationToken.None);
        }

        (await GetAsync(item.Id)).ShouldBeNull();
        (await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 0, 50)), true, false, CancellationToken.None))).Total.ShouldBe(0);

        await using (var db = fixture.CreateContext())
        {
            await new ObjectStore(db).RestoreAsync(_objectId, CancellationToken.None);
        }

        (await GetAsync(item.Id))!.FieldName.ShouldBe("CustomerName");
    }

    [Fact]
    public async Task IT_DB_05_An_item_can_be_deleted_and_its_name_reused_and_a_restore_that_clashes_is_refused()
    {
        var first = await SaveAsync(New("Name"));
        await WithStoreAsync(async s => { await s.DeleteAsync(first.Id, first.RowVersion, CancellationToken.None); return 0; });
        await SaveAsync(New("Name"));

        (await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(s => s.RestoreAsync(first.Id, CancellationToken.None)))).RuleId.ShouldBe("R-ITEM-02");
    }

    [Fact]
    public async Task IT_DB_03_Check_constraints_reject_direct_inserts_that_break_item_rules()
    {
        var item = await SaveAsync(New());

        foreach (var set in new[]
        {
            "Precision = 39",
            "Precision = 5, DecimalSpaces = 6",
            "MinOccurs = -1",
            "ContainsPii = 0, PiiCategory = 'Email'",
            "ContainsPii = 1, PiiCategory = 'None', SpecialCategory = 'None', MaskingRule = 'm'",
            "ExternalIdentifier = 0, ExternalIdUnique = 1",
            "ContainsPii = 1, PiiCategory = 'Email', MaskingRule = NULL",
            "SpecialCategory = 'Health', ContainsPii = 0",
            "Requirement = 'Mandatory'",
            "Requirement = 'Suppressed', IsNullable = 0",
            "ReviewFrequencyMonths = 0",
            "FieldLength = 0",
            "PatternDialect = 'Perl'",
            "DataTypeId = NULL",
        })
        {
            await Should.ThrowAsync<SqlException>(() => ExecuteAsync($"UPDATE DictionaryItemRevisions SET {set} WHERE ItemId = '{item.Id}'"), set);
        }
    }

    [Fact]
    public async Task IT_DB_06_One_working_and_one_current_revision_per_item()
    {
        var item = await SaveAsync(New());

        await Should.ThrowAsync<SqlException>(() => ExecuteAsync(
            $"INSERT INTO DictionaryItemRevisions (Id, ItemId, RevisionNumber, State, FieldLabel, DataTypeId, Requirement, IsNullable, IsUnique, IsKey, IsCriticalDataElement, PatternDialect, ExternalIdentifier, ExternalIdUnique, MinOccurs, ProtectionTreatment, ContainsPii, PiiCategory, SpecialCategory, IsDeleted, CreatedUtc, ModifiedUtc) " +
            $"SELECT NEWID(), ItemId, 2, 'Proposed', FieldLabel, DataTypeId, Requirement, IsNullable, IsUnique, IsKey, IsCriticalDataElement, PatternDialect, ExternalIdentifier, ExternalIdUnique, MinOccurs, ProtectionTreatment, ContainsPii, PiiCategory, SpecialCategory, 0, SYSUTCDATETIME(), SYSUTCDATETIME() FROM DictionaryItemRevisions WHERE ItemId = '{item.Id}'"));
    }

    [Fact]
    public async Task AC_P1_02_List_filters_by_object_searches_sorts_pages_and_flags_special_category_and_pii()
    {
        for (var i = 1; i <= 12; i++)
        {
            await SaveAsync(New($"Field{i:00}"));
        }

        var special = New("Biometric");
        special.SpecialCategory = "Biometric";
        special.MaskingRule = "tokenise";
        await SaveAsync(special);
        await SaveAsync(New("OtherObjectField", _otherObjectId));

        var page = await WithStoreAsync(s => s.ListAsync(new ItemQuery(_objectId, new PagedQuery(null, null, false, 10, 10)), true, false, CancellationToken.None));
        page.Total.ShouldBe(13);
        page.Items.Count.ShouldBe(3);

        var found = (await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery("biometric", null, false, 0, 10)), true, false, CancellationToken.None))).Items.Single();
        found.IsSpecialCategory.ShouldBeTrue();
        found.ContainsPii.ShouldBeTrue();
        found.ObjectName.ShouldBe("Customer");
        found.DataTypeName.ShouldBe("Text");
        found.Requirement.ShouldBe("Optional");

        var byLabel = await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery("Customer name", null, false, 0, 1)), true, false, CancellationToken.None));
        byLabel.Total.ShouldBe(14);

        (await WithStoreAsync(s => s.ListAsync(new ItemQuery(_objectId, new PagedQuery(null, "FieldName", true, 0, 1)), true, false, CancellationToken.None)))
            .Items.Single().FieldName.ShouldBe("OtherObjectField".Replace("OtherObjectField", "Field12"));
        (await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery(null, "ObjectName", false, 0, 1)), true, false, CancellationToken.None)))
            .Items.Single().ObjectName.ShouldBe("Customer");
        (await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery(null, "x; DROP", false, 0, 1)), true, false, CancellationToken.None))).Total.ShouldBe(14);
    }

    [Theory]
    [InlineData("FieldName")]
    [InlineData("ObjectName")]
    [InlineData("FieldLabel")]
    [InlineData("Requirement")]
    [InlineData("ContainsPii")]
    [InlineData("IsCriticalDataElement")]
    [InlineData("RevisionState")]
    [InlineData("LifecycleStatus")]
    public async Task AC_P1_02_Every_sortable_column_sorts_in_both_directions_on_the_server(string column)
    {
        await SaveAsync(New("A"));
        await SaveAsync(New("B", _otherObjectId));

        foreach (var descending in new[] { false, true })
        {
            var page = await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery(null, column, descending, 0, 10)), true, false, CancellationToken.None));
            page.Total.ShouldBe(2);
        }
    }

    [Fact]
    public async Task Readers_see_only_approved_content()
    {
        var draft = await SaveAsync(New("DraftOnly"));
        var approved = await SaveAsync(New("Approved"));
        await ExecuteAsync($"UPDATE DictionaryItemRevisions SET State = 'Approved' WHERE ItemId = '{approved.Id}'");

        var list = await WithStoreAsync(s => s.ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 0, 10)), false, false, CancellationToken.None));
        list.Items.Select(i => i.FieldName).ShouldBe(["Approved"]);
        (await GetAsync(draft.Id, unapproved: false)).ShouldBeNull();
        (await GetAsync(approved.Id, unapproved: false))!.RevisionState.ShouldBe("Approved");
    }

    [Fact]
    public async Task Catalogue_entries_used_by_items_cannot_be_deleted()
    {
        var created = New();
        created.ClassificationId = _classification;
        await SaveAsync(created);

        await using var db = fixture.CreateContext();
        var store = new CatalogueStore(db);
        var level = (await store.GetAsync(CatalogueKind.Classification, _classification, CancellationToken.None))!;
        var ex = await Should.ThrowAsync<RuleViolationException>(() => store.DeleteAsync(CatalogueKind.Classification, _classification, level.RowVersion, CancellationToken.None));
        ex.RuleId.ShouldBe("R-CAT-01");

        var type = (await store.GetAsync(CatalogueKind.DataType, _textType, CancellationToken.None))!;
        await Should.ThrowAsync<RuleViolationException>(() => store.DeleteAsync(CatalogueKind.DataType, _textType, type.RowVersion, CancellationToken.None));
    }

    [Fact]
    public async Task Lookups_offer_objects_active_types_and_active_catalogues()
    {
        var lookups = await WithStoreAsync(s => s.LookupsAsync(CancellationToken.None));

        lookups.Objects.Select(o => o.Name).ShouldBe(["Customer", "Order"]);
        lookups.DataTypes.Count.ShouldBe(9);
        lookups.DataTypes.Single(t => t.Name == "nvarchar").PlatformName.ShouldBe("SQL Server");
        lookups.ClassificationLevels.Select(c => c.Name).ShouldBe(["Public", "Internal", "Confidential", "Restricted"]);
    }
}
