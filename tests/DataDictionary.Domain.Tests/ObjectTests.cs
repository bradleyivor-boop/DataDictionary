using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Shouldly;

namespace DataDictionary.Domain.Tests;

public class ObjectTests
{
    private static readonly CatalogueRef ActiveSchedule = new(Guid.NewGuid(), true);

    private static ObjectContent Content(
        ObjectType type = ObjectType.MasterData,
        CatalogueRef? retention = null,
        int? reviewMonths = null,
        string? version = null) =>
        new(type, "A business definition", "CRM", null, retention, reviewMonths, version);

    private static DictionaryObject NewObject(string name = "Customer") => DictionaryObject.Create(name, null, Content());

    private static RuleViolationException Violation(Action action, string ruleId)
    {
        var ex = Should.Throw<RuleViolationException>(action);
        ex.RuleId.ShouldBe(ruleId);
        return ex;
    }

    // UT-OBJ-01 (R-OBJ-01)
    [Fact]
    public void UT_OBJ_01_Name_is_required_trimmed_and_length_limited()
    {
        NewObject("  Customer  ").Name.ShouldBe("Customer");
        Violation(() => DictionaryObject.Create("   ", null, Content()), "R-OBJ-01");
        Violation(() => DictionaryObject.Create(null, null, Content()), "R-OBJ-01");
        Violation(() => DictionaryObject.Create(new string('x', DictionaryObject.NameMaxLength + 1), null, Content()), "R-OBJ-01");
    }

    [Fact]
    public void UT_OBJ_01_Rename_is_a_command_that_applies_the_same_checks()
    {
        var obj = NewObject();
        obj.Rename(" Client ");
        obj.Name.ShouldBe("Client");
        Violation(() => obj.Rename(""), "R-OBJ-01");
    }

    // UT-OBJ-02 (R-OBJ-02)
    [Fact]
    public void UT_OBJ_02_Object_type_must_be_one_of_the_allowed_set()
    {
        foreach (var type in Enum.GetValues<ObjectType>())
        {
            DictionaryObject.Create("X", null, Content(type)).WorkingRevision!.ObjectType.ShouldBe(type);
        }

        Violation(() => DictionaryObject.Create("X", null, Content((ObjectType)99)), "R-OBJ-02");
    }

    // UT-OBJ-03 (R-OBJ-03)
    [Fact]
    public void UT_OBJ_03_Retention_schedule_must_be_active_and_review_frequency_within_1_to_60()
    {
        Violation(() => DictionaryObject.Create("X", null, Content(retention: new CatalogueRef(Guid.NewGuid(), false))), "R-OBJ-03");
        DictionaryObject.Create("X", null, Content(retention: ActiveSchedule)).WorkingRevision!.RetentionScheduleId.ShouldBe(ActiveSchedule.Id);

        Violation(() => DictionaryObject.Create("X", null, Content(reviewMonths: 0)), "R-OBJ-03");
        Violation(() => DictionaryObject.Create("X", null, Content(reviewMonths: 61)), "R-OBJ-03");
        DictionaryObject.Create("X", null, Content(reviewMonths: 1)).WorkingRevision!.ReviewFrequencyMonths.ShouldBe(1);
        DictionaryObject.Create("X", null, Content(reviewMonths: 60)).WorkingRevision!.ReviewFrequencyMonths.ShouldBe(60);
    }

    [Fact]
    public void New_objects_start_as_Active_with_revision_1_in_Draft_and_no_current_revision()
    {
        var obj = NewObject();

        obj.LifecycleStatus.ShouldBe(LifecycleStatus.Active);
        obj.Revisions.Count.ShouldBe(1);
        obj.WorkingRevision!.RevisionNumber.ShouldBe(1);
        obj.WorkingRevision.State.ShouldBe(RevisionState.Draft);
        obj.CurrentRevision.ShouldBeNull();
    }

    // R-ITEM-17 / R-LIFE-02 applied to objects
    [Fact]
    public void Draft_content_can_be_edited_and_is_trimmed()
    {
        var obj = NewObject();

        obj.UpdateDraft(Content(ObjectType.Canonical, version: " v1 ") with { BusinessDefinition = "  Updated  " });

        obj.WorkingRevision!.ObjectType.ShouldBe(ObjectType.Canonical);
        obj.WorkingRevision.BusinessDefinition.ShouldBe("Updated");
        obj.WorkingRevision.VersionLabel.ShouldBe("v1");
    }

    [Fact]
    public void Content_cannot_be_edited_when_there_is_no_draft_or_the_object_is_not_active()
    {
        var retired = NewObject();
        retired.SetLifecycleStatus(LifecycleStatus.Retired);
        Violation(() => retired.UpdateDraft(Content()), "R-LIFE-02");

        var proposed = NewObject();
        proposed.WorkingRevision!.SetState(RevisionState.Proposed);
        Violation(() => proposed.UpdateDraft(Content()), "R-ITEM-17");

        var approved = NewObject();
        approved.WorkingRevision!.SetState(RevisionState.Approved);
        Violation(() => approved.UpdateDraft(Content()), "R-ITEM-17");
    }

    // UT-OBJ-04 (R-OBJ-04)
    [Fact]
    public void UT_OBJ_04_A_never_approved_object_can_be_deleted_and_an_approved_one_cannot()
    {
        Should.NotThrow(() => NewObject().EnsureCanDelete());

        var approved = NewObject();
        approved.WorkingRevision!.SetState(RevisionState.Approved);
        Violation(approved.EnsureCanDelete, "R-OBJ-04").Message.ShouldContain("deprecate");

        var revised = NewObject();
        revised.AddRevision(2);
        Violation(revised.EnsureCanDelete, "R-OBJ-04");
    }

    // UT-OBJ-05 (R-OBJ-05, D-13)
    [Theory]
    [InlineData("Finance", "Customer", "Finance / Customer")]
    [InlineData(null, "Customer", "Customer")]
    [InlineData("  ", "Customer", "Customer")]
    public void UT_OBJ_05_Display_name_is_null_safe_for_every_combination(string? domain, string name, string expected)
    {
        NewObject(name).DisplayName(domain).ShouldBe(expected);
    }

    [Fact]
    public void UT_DISP_01_Display_name_never_throws_for_an_object_that_was_never_named()
    {
        ObjectDisplay.Name(null, null).ShouldBe("(unnamed object)");
        ObjectDisplay.Name("Finance", null).ShouldBe("Finance / (unnamed object)");
        ObjectDisplay.Name(null, "  ").ShouldBe("(unnamed object)");
    }

    // UT-OWN-01 (R-OWN-01)
    [Fact]
    public void UT_OWN_01_Approval_needs_an_Owner_and_a_missing_Steward_is_only_a_warning()
    {
        var obj = NewObject();
        Violation(obj.EnsureCanApprove, "R-OWN-01");

        obj.AddOwner(OwnerRole.Owner, PrincipalType.User, "oid-1", "Ada", null);
        Should.NotThrow(obj.EnsureCanApprove);
        obj.ApprovalWarnings().ShouldHaveSingleItem().ShouldContain("Steward");

        obj.AddOwner(OwnerRole.Steward, PrincipalType.Group, "oid-2", "Data Stewards", null);
        obj.ApprovalWarnings().ShouldBeEmpty();
    }

    // UT-OWN-02 (R-OWN-02)
    [Fact]
    public void UT_OWN_02_External_owners_need_name_and_email_and_Entra_principals_need_an_id()
    {
        var obj = NewObject();

        Violation(() => obj.AddOwner(OwnerRole.Owner, PrincipalType.External, null, null, "a@example.test"), "R-OWN-02");
        Violation(() => obj.AddOwner(OwnerRole.Owner, PrincipalType.External, null, "Vendor", null), "R-OWN-02");
        Violation(() => obj.AddOwner(OwnerRole.Owner, PrincipalType.External, null, "Vendor", "not-an-email"), "R-OWN-02");
        Violation(() => obj.AddOwner(OwnerRole.Owner, PrincipalType.User, null, "Ada", null), "R-OWN-02");

        obj.AddOwner(OwnerRole.Owner, PrincipalType.External, null, "Vendor", "ops@example.test");
        obj.Owners.ShouldHaveSingleItem().Email.ShouldBe("ops@example.test");
    }

    [Fact]
    public void UT_OWN_02_Duplicate_principals_in_the_same_role_are_rejected_but_the_same_person_may_hold_two_roles()
    {
        var obj = NewObject();
        obj.AddOwner(OwnerRole.Owner, PrincipalType.User, "oid-1", "Ada", null);

        Violation(() => obj.AddOwner(OwnerRole.Owner, PrincipalType.User, "OID-1", "Ada again", null), "R-OWN-02");
        obj.AddOwner(OwnerRole.Steward, PrincipalType.User, "oid-1", "Ada", null);

        obj.AddOwner(OwnerRole.Custodian, PrincipalType.External, null, "Vendor", "Ops@Example.test");
        Violation(() => obj.AddOwner(OwnerRole.Custodian, PrincipalType.External, null, "Vendor 2", "ops@example.test"), "R-OWN-02");
        obj.Owners.Count.ShouldBe(3);
    }

    [Fact]
    public void Owners_can_be_removed()
    {
        var obj = NewObject();
        var owner = obj.AddOwner(OwnerRole.Owner, PrincipalType.User, "oid-1", "Ada", null);

        obj.RemoveOwner(owner);

        obj.Owners.ShouldBeEmpty();
        Violation(() => obj.RemoveOwner(owner), "R-OWN-02");
    }

    [Fact]
    public void Last_reviewed_date_cannot_be_in_the_future()
    {
        var obj = NewObject();
        var today = new DateOnly(2026, 12, 3);

        obj.SetLastReviewed(today, today);
        obj.LastReviewedOn.ShouldBe(today);
        Violation(() => obj.SetLastReviewed(today.AddDays(1), today), "R-ITEM-14");
    }
}
