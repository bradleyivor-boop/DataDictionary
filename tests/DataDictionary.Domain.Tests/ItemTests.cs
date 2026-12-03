using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Shouldly;

namespace DataDictionary.Domain.Tests;

public class ItemTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);
    private static readonly Guid ObjectId = Guid.NewGuid();
    private static readonly DataTypeRef Text = new(Guid.NewGuid(), "nvarchar", true, true, false, false);
    private static readonly DataTypeRef Number = new(Guid.NewGuid(), "decimal", true, false, true, true);
    private static readonly DataTypeRef Whole = new(Guid.NewGuid(), "int", true, false, false, true);
    private static readonly DataTypeRef Point = new(Guid.NewGuid(), "point", true, false, false, false);
    private static readonly CatalogueRef ActiveRef = new(Guid.NewGuid(), true);

    private static ItemContext Ctx(DataTypeRef? type = null, CatalogueRef? classification = null, CatalogueRef? retention = null, CatalogueRef? glossary = null) =>
        new(type ?? Text, classification, retention, glossary, Today);

    private static ItemContent Valid(DataTypeRef? type = null) => new() { FieldLabel = "Customer name", DataTypeId = (type ?? Text).Id };

    private static ItemEvaluation Eval(ItemContent content, ItemContext? context = null) => ItemRules.Evaluate(content, context ?? Ctx());

    private static void ShouldHaveError(ItemEvaluation evaluation, string ruleId) =>
        evaluation.Errors.Select(e => e.RuleId).ShouldContain(ruleId);

    private static void ShouldHaveNoErrors(ItemEvaluation evaluation) => evaluation.Errors.ShouldBeEmpty();

    private static DictionaryItem NewItem(string name = "CustomerName") => DictionaryItem.Create(ObjectId, name, Valid(), Ctx());

    // UT-ITEM-01
    [Fact]
    public void UT_ITEM_01_Each_required_value_is_checked_trimmed_and_length_limited()
    {
        ShouldHaveError(Eval(Valid() with { FieldLabel = "  " }), "R-ITEM-01");
        ShouldHaveError(Eval(Valid() with { DataTypeId = null }, Ctx()), "R-ITEM-01");
        Eval(Valid() with { FieldLabel = "  Name  " }).Content.FieldLabel.ShouldBe("Name");
        ShouldHaveError(Eval(Valid() with { FieldLabel = new string('x', 201) }), "R-ITEM-01");

        Should.Throw<RuleViolationException>(() => DictionaryItem.Create(ObjectId, "", Valid(), Ctx())).RuleId.ShouldBe("R-ITEM-01");
        Should.Throw<RuleViolationException>(() => DictionaryItem.Create(Guid.Empty, "X", Valid(), Ctx())).RuleId.ShouldBe("R-ITEM-01");
        DictionaryItem.Create(ObjectId, new string('x', 128), Valid(), Ctx()).FieldName.Length.ShouldBe(128);
        Should.Throw<RuleViolationException>(() => DictionaryItem.Create(ObjectId, new string('x', 129), Valid(), Ctx())).RuleId.ShouldBe("R-ITEM-01");
        DictionaryItem.Create(ObjectId, "  Trimmed ", Valid(), Ctx()).FieldName.ShouldBe("Trimmed");
    }

    // UT-ITEM-02, UT-ITEM-16
    [Fact]
    public void UT_ITEM_02_Rename_rejects_a_name_used_by_another_item_in_the_object_case_insensitively()
    {
        var item = NewItem("Alpha");

        Should.Throw<RuleViolationException>(() => item.Rename("BETA", ["beta"])).RuleId.ShouldBe("R-ITEM-02");
        Should.NotThrow(() => item.Rename("Beta", ["Gamma"]));
        item.FieldName.ShouldBe("Beta");
        Should.NotThrow(() => item.Rename("beta", ["Beta"], selfName: "Beta"));
    }

    [Fact]
    public void UT_ITEM_16_Moving_an_item_re_checks_the_name_in_the_target_object()
    {
        var item = NewItem("Alpha");
        var target = Guid.NewGuid();

        Should.Throw<RuleViolationException>(() => item.MoveTo(target, ["alpha"])).RuleId.ShouldBe("R-ITEM-16");
        item.MoveTo(target, ["Other"]);
        item.ObjectId.ShouldBe(target);
        Should.Throw<RuleViolationException>(() => item.MoveTo(Guid.Empty, [])).RuleId.ShouldBe("R-ITEM-16");
    }

    // UT-ITEM-03 (R-ITEM-03, D-14)
    [Fact]
    public void UT_ITEM_03_Mandatory_forces_non_nullable_min_one_and_raises_max()
    {
        var result = ItemRules.ApplyRequirement(Valid() with { Requirement = Requirement.Mandatory, IsNullable = true, MinOccurs = 0, MaxOccurs = 1 });
        result.IsNullable.ShouldBeFalse();
        result.MinOccurs.ShouldBe(1);
        result.MaxOccurs.ShouldBe(1);

        var raised = ItemRules.ApplyRequirement(Valid() with { Requirement = Requirement.Mandatory, MinOccurs = 3, MaxOccurs = 2 });
        raised.MinOccurs.ShouldBe(3);
        raised.MaxOccurs.ShouldBe(3);

        ItemRules.ApplyRequirement(Valid() with { Requirement = Requirement.Mandatory, MinOccurs = 2, MaxOccurs = null }).MaxOccurs.ShouldBeNull();
    }

    [Fact]
    public void UT_ITEM_03_Optional_forces_min_zero_and_Suppressed_forces_nullable_and_min_zero()
    {
        var optional = ItemRules.ApplyRequirement(Valid() with { Requirement = Requirement.Optional, MinOccurs = 4, MaxOccurs = 5 });
        optional.MinOccurs.ShouldBe(0);
        optional.IsNullable.ShouldBeTrue();

        var suppressed = ItemRules.ApplyRequirement(Valid() with { Requirement = Requirement.Suppressed, IsNullable = false, MinOccurs = 2, MaxOccurs = 3 });
        suppressed.IsNullable.ShouldBeTrue();
        suppressed.MinOccurs.ShouldBe(0);
    }

    [Fact]
    public void UT_ITEM_03_Optional_non_nullable_needs_a_default_value_and_Suppressed_does_not()
    {
        ShouldHaveError(Eval(Valid() with { Requirement = Requirement.Optional, IsNullable = false }), "R-ITEM-03");
        ShouldHaveNoErrors(Eval(Valid() with { Requirement = Requirement.Optional, IsNullable = false, DefaultValue = "n/a" }));
        ShouldHaveNoErrors(Eval(Valid() with { Requirement = Requirement.Suppressed, IsNullable = false }));
    }

    [Theory]
    [InlineData(Requirement.Mandatory)]
    [InlineData(Requirement.Optional)]
    [InlineData(Requirement.Suppressed)]
    public void UT_ITEM_03_Applying_the_requirement_twice_changes_nothing(Requirement requirement)
    {
        var once = ItemRules.ApplyRequirement(Valid() with { Requirement = requirement, MinOccurs = 2, MaxOccurs = 1, IsNullable = false, DefaultValue = "x" });

        ItemRules.ApplyRequirement(once).ShouldBe(once);
    }

    // UT-ITEM-04
    [Fact]
    public void UT_ITEM_04_New_items_start_as_revision_1_Draft_Optional_nullable_with_privacy_defaults()
    {
        var item = NewItem();
        var revision = item.WorkingRevision!;

        revision.RevisionNumber.ShouldBe(1);
        revision.State.ShouldBe(RevisionState.Draft);
        revision.Requirement.ShouldBe(Requirement.Optional);
        revision.IsNullable.ShouldBeTrue();
        revision.MinOccurs.ShouldBe(0);
        revision.MaxOccurs.ShouldBe(1);
        revision.ProtectionTreatment.ShouldBe(ProtectionTreatment.None);
        revision.ContainsPii.ShouldBeFalse();
        revision.PiiCategory.ShouldBe(PiiCategory.None);
        revision.SpecialCategory.ShouldBe(SpecialCategory.None);
        revision.PatternDialect.ShouldBe(PatternDialect.Ecma);
        item.LifecycleStatus.ShouldBe(LifecycleStatus.Active);
        item.CurrentRevision.ShouldBeNull();
    }

    // UT-ITEM-05
    [Theory]
    [InlineData(10, 11, true)]
    [InlineData(10, 10, false)]
    [InlineData(0, null, true)]
    [InlineData(39, null, true)]
    [InlineData(38, 0, false)]
    [InlineData(10, -1, true)]
    [InlineData(null, 2, true)]
    public void UT_ITEM_05_Scale_and_precision_bounds(int? precision, int? scale, bool expectError)
    {
        var result = Eval(Valid(Number) with { Precision = precision, DecimalSpaces = scale }, Ctx(Number));

        if (expectError) { ShouldHaveError(result, "R-ITEM-05"); } else { ShouldHaveNoErrors(result); }
    }

    // UT-ITEM-06
    [Theory]
    [InlineData(Requirement.Optional, 0, true)]
    [InlineData(Requirement.Optional, -1, true)]
    [InlineData(Requirement.Optional, 1, false)]
    [InlineData(Requirement.Optional, 5, false)]
    [InlineData(Requirement.Optional, null, false)]
    [InlineData(Requirement.Suppressed, 0, true)]
    [InlineData(Requirement.Mandatory, 0, false)]
    [InlineData(Requirement.Mandatory, null, false)]
    public void UT_ITEM_06_Max_occurrences_must_be_unbounded_or_at_least_one_after_the_requirement_is_applied(Requirement requirement, int? max, bool expectError)
    {
        var result = Eval(Valid() with { Requirement = requirement, MaxOccurs = max });

        if (expectError) { ShouldHaveError(result, "R-ITEM-06"); } else { ShouldHaveNoErrors(result); }
    }

    [Fact]
    public void UT_ITEM_06_Mandatory_with_max_below_min_is_corrected_by_the_matrix_not_rejected()
    {
        var result = Eval(Valid() with { Requirement = Requirement.Mandatory, MinOccurs = 3, MaxOccurs = 1 });

        ShouldHaveNoErrors(result);
        result.Content.MaxOccurs.ShouldBe(3);
    }

    // UT-ITEM-07, 08, 09, 18
    [Fact]
    public void UT_ITEM_07_Not_PII_clears_categories_and_masking_unless_a_protection_treatment_is_set()
    {
        var cleared = Eval(Valid() with
        {
            ContainsPii = false, PiiCategory = PiiCategory.Email, MaskingRule = "mask", ProtectionTreatment = ProtectionTreatment.None,
        }).Content;
        cleared.PiiCategory.ShouldBe(PiiCategory.None);
        cleared.MaskingRule.ShouldBeNull();

        var switchedOff = ItemRules.WithContainsPii(
            Valid() with { ContainsPii = true, PiiCategory = PiiCategory.Email, SpecialCategory = SpecialCategory.Health, SpecialCategoryApprovalRef = "P-1" }, false);
        switchedOff.PiiCategory.ShouldBe(PiiCategory.None);
        switchedOff.SpecialCategory.ShouldBe(SpecialCategory.None);
        switchedOff.SpecialCategoryApprovalRef.ShouldBeNull();
        ItemRules.WithContainsPii(Valid(), true).ContainsPii.ShouldBeTrue();

        var kept = Eval(Valid() with { ContainsPii = false, MaskingRule = "mask", ProtectionTreatment = ProtectionTreatment.Masked }).Content;
        kept.MaskingRule.ShouldBe("mask");
    }

    [Fact]
    public void UT_ITEM_08_PII_needs_a_category_or_a_special_category()
    {
        ShouldHaveError(Eval(Valid() with { ContainsPii = true, MaskingRule = "m" }), "R-ITEM-08");
        ShouldHaveNoErrors(Eval(Valid() with { ContainsPii = true, PiiCategory = PiiCategory.Name, MaskingRule = "m" }));
        ShouldHaveNoErrors(Eval(Valid() with { ContainsPii = true, SpecialCategory = SpecialCategory.Health, MaskingRule = "m" }));
    }

    [Fact]
    public void UT_ITEM_09_Masking_rule_is_required_for_PII_or_a_treatment_and_not_kept_otherwise()
    {
        ShouldHaveError(Eval(Valid() with { ContainsPii = true, PiiCategory = PiiCategory.Name }), "R-ITEM-09");
        ShouldHaveError(Eval(Valid() with { ProtectionTreatment = ProtectionTreatment.Encrypted }), "R-ITEM-09");
        ShouldHaveNoErrors(Eval(Valid() with { ProtectionTreatment = ProtectionTreatment.Encrypted, MaskingRule = "AES" }));
        ShouldHaveNoErrors(Eval(Valid()));
    }

    [Fact]
    public void UT_ITEM_18_Special_category_forces_PII_and_cannot_be_approved_without_a_Privacy_reference()
    {
        var content = Eval(Valid() with { SpecialCategory = SpecialCategory.Biometric, MaskingRule = "m" }).Content;
        content.ContainsPii.ShouldBeTrue();

        var item = DictionaryItem.Create(ObjectId, "Face", Valid() with { SpecialCategory = SpecialCategory.Biometric, MaskingRule = "m" }, Ctx());
        Should.Throw<RuleViolationException>(item.WorkingRevision!.EnsureCanApprove).RuleId.ShouldBe("R-ITEM-18");
        item.WorkingRevision.IsSpecialCategory.ShouldBeTrue();

        var approved = DictionaryItem.Create(ObjectId, "Face2",
            Valid() with { SpecialCategory = SpecialCategory.Biometric, MaskingRule = "m", SpecialCategoryApprovalRef = "PRIV-7" }, Ctx());
        Should.NotThrow(approved.WorkingRevision!.EnsureCanApprove);
    }

    // UT-ITEM-10
    [Fact]
    public void UT_ITEM_10_External_identifier_off_clears_the_unique_flag()
    {
        Eval(Valid() with { ExternalIdentifier = false, ExternalIdUnique = true }).Content.ExternalIdUnique.ShouldBeFalse();
        Eval(Valid() with { ExternalIdentifier = true, ExternalIdUnique = true }).Content.ExternalIdUnique.ShouldBeTrue();
    }

    // UT-ITEM-11
    [Fact]
    public void UT_ITEM_11_Invalid_DotNet_and_Ecma_patterns_are_errors_and_Sql_and_Other_are_not_validated()
    {
        ShouldHaveError(Eval(Valid() with { Pattern = "([a-z", PatternDialect = PatternDialect.DotNet }), "R-ITEM-11");
        ShouldHaveError(Eval(Valid() with { Pattern = "([a-z", PatternDialect = PatternDialect.Ecma }), "R-ITEM-11");
        ShouldHaveNoErrors(Eval(Valid() with { Pattern = "([a-z", PatternDialect = PatternDialect.Sql }));
        ShouldHaveNoErrors(Eval(Valid() with { Pattern = "([a-z", PatternDialect = PatternDialect.Other }));
        ShouldHaveNoErrors(Eval(Valid() with { Pattern = "^[A-Z]{2}[0-9]{4}$", ExampleValue = "AB1234" }));
    }

    [Fact]
    public void UT_ITEM_11_An_example_that_does_not_match_is_a_warning_not_an_error()
    {
        var result = Eval(Valid() with { Pattern = "^[0-9]+$", ExampleValue = "abc" });

        ShouldHaveNoErrors(result);
        result.Warnings.ShouldHaveSingleItem().RuleId.ShouldBe("R-ITEM-11");
    }

    [Fact]
    public void UT_ITEM_11_A_catastrophic_pattern_times_out_cleanly_into_a_warning()
    {
        var result = Eval(Valid() with { Pattern = "^(a+)+$", PatternDialect = PatternDialect.DotNet, ExampleValue = new string('a', 40) + "!" });

        ShouldHaveNoErrors(result);
        result.Warnings.ShouldHaveSingleItem().Message.ShouldContain("too long");
    }

    // UT-ITEM-12 (D-08)
    [Fact]
    public void UT_ITEM_12_A_blank_retention_inherits_the_objects_and_an_explicit_value_is_kept()
    {
        var fromObject = Guid.NewGuid();
        var explicitId = Guid.NewGuid();

        ItemRules.InheritRetention(Valid(), fromObject).RetentionScheduleId.ShouldBe(fromObject);
        ItemRules.InheritRetention(Valid() with { RetentionScheduleId = explicitId }, fromObject).RetentionScheduleId.ShouldBe(explicitId);
        ItemRules.InheritRetention(Valid(), null).RetentionScheduleId.ShouldBeNull();
    }

    [Fact]
    public void UT_ITEM_12_Later_object_changes_never_overwrite_an_existing_item_value()
    {
        var original = Guid.NewGuid();
        var item = DictionaryItem.Create(ObjectId, "X", ItemRules.InheritRetention(Valid(), original), Ctx(retention: new CatalogueRef(original, true)));

        item.UpdateDraft(Valid() with { RetentionScheduleId = original }, Ctx(retention: new CatalogueRef(original, true)));

        item.WorkingRevision!.RetentionScheduleId.ShouldBe(original);
    }

    // UT-ITEM-13
    [Fact]
    public void UT_ITEM_13_Length_precision_and_numeric_settings_are_allowed_only_where_the_catalogue_type_says()
    {
        ShouldHaveNoErrors(Eval(Valid(Text) with { FieldLength = 50 }, Ctx(Text)));
        ShouldHaveError(Eval(Valid(Number) with { FieldLength = 50 }, Ctx(Number)), "R-ITEM-13");
        ShouldHaveNoErrors(Eval(Valid(Number) with { Precision = 10, DecimalSpaces = 2 }, Ctx(Number)));
        ShouldHaveError(Eval(Valid(Text) with { Precision = 10 }, Ctx(Text)), "R-ITEM-13");
        ShouldHaveNoErrors(Eval(Valid(Whole) with { MinValue = "1", MaxValue = "9", UnitOfMeasure = "kg" }, Ctx(Whole)));
        ShouldHaveError(Eval(Valid(Text) with { MinValue = "1" }, Ctx(Text)), "R-ITEM-13");
        ShouldHaveError(Eval(Valid(Text) with { UnitOfMeasure = "kg" }, Ctx(Text)), "R-ITEM-13");
        ShouldHaveError(Eval(Valid(Text) with { FieldLength = 0 }, Ctx(Text)), "R-ITEM-13");
    }

    [Theory]
    [InlineData("point")]
    [InlineData("interval")]
    [InlineData("datetime2")]
    [InlineData("tinyint")]
    public void UT_ITEM_13_Type_names_are_never_used_to_guess_what_is_allowed(string name)
    {
        var type = new DataTypeRef(Guid.NewGuid(), name, true, false, false, false);

        ShouldHaveError(Eval(Valid(type) with { Precision = 5 }, Ctx(type)), "R-ITEM-13");
        ShouldHaveNoErrors(Eval(Valid(type), Ctx(type)));
        _ = Point;
    }

    [Fact]
    public void UT_ITEM_13_An_unmapped_type_permits_the_fields_with_a_warning_and_blocks_approval()
    {
        var content = new ItemContent { FieldLabel = "Legacy", UnmappedTypeText = "money(19,4)", FieldLength = 5, Precision = 19, DecimalSpaces = 4, MinValue = "0" };

        var result = ItemRules.Evaluate(content, new ItemContext(null, null, null, null, Today));
        ShouldHaveNoErrors(result);
        result.Warnings.Select(w => w.RuleId).ShouldContain("R-ITEM-13");

        var item = DictionaryItem.Create(ObjectId, "Legacy", content, new ItemContext(null, null, null, null, Today));
        Should.Throw<RuleViolationException>(item.WorkingRevision!.EnsureCanApprove).RuleId.ShouldBe("R-ITEM-13");
    }

    [Fact]
    public void UT_ITEM_13_An_inactive_catalogue_type_is_refused()
    {
        var inactive = Text with { IsActive = false };

        ShouldHaveError(Eval(Valid(inactive), Ctx(inactive)), "R-ITEM-13");
    }

    [Fact]
    public void UT_ITEM_13_The_form_visibility_comes_from_the_same_rules()
    {
        var text = ItemRules.Visibility(Valid(Text), Text);
        text.ShowLength.ShouldBeTrue();
        text.ShowPrecisionScale.ShouldBeFalse();
        text.ShowNumericSettings.ShouldBeFalse();

        var number = ItemRules.Visibility(Valid(Number), Number);
        number.ShowLength.ShouldBeFalse();
        number.ShowPrecisionScale.ShouldBeTrue();
        number.ShowNumericSettings.ShouldBeTrue();

        var unmapped = ItemRules.Visibility(new ItemContent { UnmappedTypeText = "x" }, null);
        unmapped.ShowLength.ShouldBeTrue();
        unmapped.ShowPrecisionScale.ShouldBeTrue();
        unmapped.ShowNumericSettings.ShouldBeTrue();
    }

    [Fact]
    public void CT_ITEM_02_04_Visibility_follows_PII_special_category_masking_and_external_identifier()
    {
        var plain = ItemRules.Visibility(Valid(), Text);
        plain.ShowPiiDetails.ShouldBeFalse();
        plain.ShowMaskingRule.ShouldBeFalse();
        plain.ShowSpecialCategoryApproval.ShouldBeFalse();
        plain.ShowExternalIdUnique.ShouldBeFalse();

        var pii = ItemRules.Visibility(Valid() with { ContainsPii = true }, Text);
        pii.ShowPiiDetails.ShouldBeTrue();
        pii.ShowMaskingRule.ShouldBeTrue();

        ItemRules.Visibility(Valid() with { ProtectionTreatment = ProtectionTreatment.Masked }, Text).ShowMaskingRule.ShouldBeTrue();
        ItemRules.Visibility(Valid() with { SpecialCategory = SpecialCategory.Health }, Text).ShowSpecialCategoryApproval.ShouldBeTrue();
        ItemRules.Visibility(Valid() with { ExternalIdentifier = true }, Text).ShowExternalIdUnique.ShouldBeTrue();

        ItemRules.Visibility(Valid() with { Requirement = Requirement.Mandatory }, Text).NullableIsFixed.ShouldBeTrue();
        ItemRules.Visibility(Valid() with { Requirement = Requirement.Suppressed }, Text).MinOccursIsFixed.ShouldBeTrue();
        ItemRules.Visibility(Valid() with { Requirement = Requirement.Optional }, Text).NullableIsFixed.ShouldBeFalse();
    }

    // UT-ITEM-14
    [Fact]
    public void UT_ITEM_14_Last_reviewed_today_is_fine_and_tomorrow_is_not()
    {
        var item = NewItem();

        item.SetLastReviewed(Today, Today);
        item.LastReviewedOn.ShouldBe(Today);
        Should.Throw<RuleViolationException>(() => item.SetLastReviewed(Today.AddDays(1), Today)).RuleId.ShouldBe("R-ITEM-14");
    }

    // UT-ITEM-15
    [Theory]
    [InlineData("1", "2", false)]
    [InlineData("2", "2", false)]
    [InlineData("3", "2", true)]
    [InlineData("-5.5", "-1.25", false)]
    [InlineData("0.30", "0.3", false)]
    [InlineData("10", "9.99", true)]
    [InlineData("abc", "5", true)]
    [InlineData("1", "x", true)]
    public void UT_ITEM_15_Min_must_not_exceed_max_numerically_and_both_must_be_numbers(string min, string max, bool expectError)
    {
        var result = Eval(Valid(Number) with { MinValue = min, MaxValue = max }, Ctx(Number));

        if (expectError) { ShouldHaveError(result, "R-ITEM-15"); } else { ShouldHaveNoErrors(result); }
    }

    // UT-ITEM-17
    [Fact]
    public void UT_ITEM_17_Content_is_editable_only_on_a_Draft_working_revision_of_an_Active_item()
    {
        NewItem().UpdateDraft(Valid() with { FieldLabel = "Changed" }, Ctx());

        foreach (var state in new[] { RevisionState.Proposed, RevisionState.Approved })
        {
            var item = NewItem();
            item.WorkingRevision!.SetState(state);
            Should.Throw<RuleViolationException>(() => item.UpdateDraft(Valid(), Ctx())).RuleId.ShouldBe("R-ITEM-17");
        }

        foreach (var status in new[] { LifecycleStatus.Deprecated, LifecycleStatus.Retired })
        {
            var item = NewItem();
            item.SetLifecycleStatus(status);
            Should.Throw<RuleViolationException>(() => item.UpdateDraft(Valid(), Ctx())).RuleId.ShouldBe("R-LIFE-02");
        }

        var superseded = NewItem();
        superseded.WorkingRevision!.SetState(RevisionState.Superseded);
        Should.Throw<RuleViolationException>(() => superseded.UpdateDraft(Valid(), Ctx())).RuleId.ShouldBe("R-ITEM-17");
    }

    // UT-ITEM-19
    [Fact]
    public void UT_ITEM_19_Classification_is_required_to_propose_and_an_inactive_level_is_refused()
    {
        var item = NewItem();
        Should.Throw<RuleViolationException>(item.WorkingRevision!.EnsureCanPropose).RuleId.ShouldBe("R-ITEM-19");

        item.UpdateDraft(Valid() with { ClassificationId = ActiveRef.Id }, Ctx(classification: ActiveRef));
        Should.NotThrow(item.WorkingRevision.EnsureCanPropose);

        ShouldHaveError(Eval(Valid() with { ClassificationId = Guid.NewGuid() }, Ctx(classification: new CatalogueRef(Guid.NewGuid(), false))), "R-ITEM-19");
        ShouldHaveError(Eval(Valid() with { ClassificationId = Guid.NewGuid() }), "R-ITEM-19");
    }

    // UT-ITEM-20
    [Fact]
    public void UT_ITEM_20_Inactive_retention_is_refused_and_review_frequency_is_bounded()
    {
        var inactive = new CatalogueRef(Guid.NewGuid(), false);

        ShouldHaveError(Eval(Valid() with { RetentionScheduleId = inactive.Id }, Ctx(retention: inactive)), "R-ITEM-20");
        ShouldHaveError(Eval(Valid() with { RetentionScheduleId = Guid.NewGuid() }), "R-ITEM-20");
        ShouldHaveError(Eval(Valid() with { ReviewFrequencyMonths = 0 }), "R-ITEM-20");
        ShouldHaveError(Eval(Valid() with { ReviewFrequencyMonths = 61 }), "R-ITEM-20");
        ShouldHaveNoErrors(Eval(Valid() with { ReviewFrequencyMonths = 60 }));
        ShouldHaveNoErrors(Eval(Valid() with { ReviewFrequencyMonths = 1 }));
    }

    [Fact]
    public void An_inactive_or_missing_glossary_term_is_refused()
    {
        ShouldHaveError(Eval(Valid() with { GlossaryTermId = Guid.NewGuid() }), "R-GLO-01");
        ShouldHaveError(Eval(Valid() with { GlossaryTermId = Guid.NewGuid() }, Ctx(glossary: new CatalogueRef(Guid.NewGuid(), false))), "R-GLO-01");
        ShouldHaveNoErrors(Eval(Valid() with { GlossaryTermId = ActiveRef.Id }, Ctx(glossary: ActiveRef)));
    }

    [Fact]
    public void All_problems_are_reported_together_with_the_field_that_caused_each()
    {
        var result = Eval(Valid() with { FieldLabel = "", ContainsPii = true, Precision = 50 }, Ctx());

        result.Errors.Select(e => e.RuleId).ShouldBe(["R-ITEM-01", "R-ITEM-13", "R-ITEM-05", "R-ITEM-08", "R-ITEM-09"], ignoreOrder: true);
        result.Errors.First(e => e.RuleId == "R-ITEM-01").Field.ShouldBe("FieldLabel");
    }

    // R-OBJ-04 for items (AC-P1-11)
    [Fact]
    public void A_never_approved_item_can_be_deleted_with_its_revisions_and_an_approved_one_cannot()
    {
        var item = NewItem();
        item.Delete();
        item.IsDeleted.ShouldBeTrue();
        item.Revisions.ShouldAllBe(r => r.IsDeleted);
        item.RestoreWithChildren();
        item.IsDeleted.ShouldBeFalse();

        var approved = NewItem();
        approved.WorkingRevision!.SetState(RevisionState.Approved);
        Should.Throw<RuleViolationException>(approved.Delete).RuleId.ShouldBe("R-OBJ-04");
    }

    // UT-DISP-01 (D-13)
    [Theory]
    [InlineData("Customer", "Name", "Full name", "Customer.Name (Full name)")]
    [InlineData(null, "Name", "Full name", "Name (Full name)")]
    [InlineData("Customer", null, null, "Customer.(unnamed field)")]
    [InlineData(null, null, null, "(unnamed field)")]
    [InlineData("  ", "Name", "  ", "Name")]
    public void UT_DISP_01_Item_display_name_never_throws_for_any_null_combination(string? obj, string? field, string? label, string expected)
    {
        ItemDisplay.Name(obj, field, label).ShouldBe(expected);
    }

    // UT-ITEM-21 (R-ITEM-21)
    [Fact]
    public void UT_ITEM_21_A_platform_is_optional_and_must_exist_and_be_active()
    {
        var platform = new CatalogueRef(Guid.NewGuid(), true);

        ShouldHaveNoErrors(Eval(Valid()));
        ShouldHaveNoErrors(Eval(Valid() with { PlatformId = platform.Id }, Ctx() with { Platform = platform }));
        ShouldHaveError(Eval(Valid() with { PlatformId = platform.Id }), "R-ITEM-21");
        ShouldHaveError(Eval(Valid() with { PlatformId = platform.Id }, Ctx() with { Platform = new CatalogueRef(platform.Id, false) }), "R-ITEM-21");
    }

    [Fact]
    public void UT_ITEM_21_A_platform_specific_type_must_belong_to_the_fields_platform_and_logical_types_fit_any()
    {
        var sqlServer = new CatalogueRef(Guid.NewGuid(), true);
        var oracle = new CatalogueRef(Guid.NewGuid(), true);
        var sqlType = Text with { PlatformId = sqlServer.Id };

        ShouldHaveNoErrors(Eval(Valid(sqlType) with { PlatformId = sqlServer.Id }, Ctx(sqlType) with { Platform = sqlServer }));
        ShouldHaveError(Eval(Valid(sqlType) with { PlatformId = oracle.Id }, Ctx(sqlType) with { Platform = oracle }), "R-ITEM-21");
        ShouldHaveNoErrors(Eval(Valid(Text) with { PlatformId = oracle.Id }, Ctx(Text) with { Platform = oracle }));
        ShouldHaveNoErrors(Eval(Valid(sqlType), Ctx(sqlType)));
    }

    [Fact]
    public void UT_ITEM_21_The_platform_is_kept_on_the_revision_and_editable_on_the_draft()
    {
        var platform = new CatalogueRef(Guid.NewGuid(), true);
        var item = DictionaryItem.Create(ObjectId, "P", Valid() with { PlatformId = platform.Id }, Ctx() with { Platform = platform });

        item.WorkingRevision!.PlatformId.ShouldBe(platform.Id);
        item.UpdateDraft(Valid(), Ctx());
        item.WorkingRevision.PlatformId.ShouldBeNull();
    }
}
