using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Common;
using Shouldly;

namespace DataDictionary.Domain.Tests;

public class CatalogueTests
{
    private static readonly CatalogueChange Note = new("Initial entry");
    private static readonly CatalogueChange Approved = new("Initial entry", "SEC-123");

    private static RuleViolationException Violation(Action action, string ruleId)
    {
        var ex = Should.Throw<RuleViolationException>(action);
        ex.RuleId.ShouldBe(ruleId);
        ex.Message.ShouldStartWith(ruleId);
        return ex;
    }

    // UT-CAT-01 (R-CAT-01)
    [Fact]
    public void UT_CAT_01_In_use_entries_cannot_be_deleted_and_unused_ones_can()
    {
        Violation(() => CatalogueRules.EnsureCanDelete("Email", 3), "R-CAT-01").Message.ShouldContain("deactivate");
        Should.NotThrow(() => CatalogueRules.EnsureCanDelete("Email", 0));
    }

    [Fact]
    public void UT_CAT_01_Every_change_needs_a_note()
    {
        Violation(() => DataType.Create(null, "nvarchar", LogicalType.String, true, false, new CatalogueChange(" ")), "R-CAT-01");
        Violation(() => DataDomain.Create(null, "Finance", null, new CatalogueChange(""), []), "R-CAT-01");
    }

    [Fact]
    public void UT_CAT_01_Classification_and_retention_changes_also_need_an_approval_reference()
    {
        Violation(() => ClassificationLevel.Create("Public", 0, null, Note), "R-CAT-01").Message.ShouldContain("Approval");
        Violation(() => RetentionSchedule.Create("Contract", 365, null, DisposalAction.Delete, null, Note), "R-CAT-01");

        ClassificationLevel.Create("Public", 0, null, Approved).Name.ShouldBe("Public");
        RetentionSchedule.Create("Contract", 365, "End of contract", DisposalAction.Delete, null, Approved).RetentionPeriodDays.ShouldBe(365);
    }

    [Fact]
    public void UT_CAT_01_Names_are_required_trimmed_and_length_limited()
    {
        Platform.Create("  Salesforce  ", null).Name.ShouldBe("Salesforce");
        Violation(() => Platform.Create("  ", null), "R-CAT-01");
        Violation(() => Platform.Create(new string('x', Platform.NameMaxLength + 1), null), "R-CAT-01");
        Violation(() => ClassificationLevel.Create("Public", -1, null, Approved), "R-CAT-01");
        Violation(() => RetentionSchedule.Create("S", -5, null, DisposalAction.Review, null, Approved), "R-CAT-01");
        RetentionSchedule.Create("Indefinite", null, null, DisposalAction.Review, null, Approved).RetentionPeriodDays.ShouldBeNull();
    }

    [Fact]
    public void UT_CAT_01_Data_type_knows_whether_it_is_numeric()
    {
        DataType.Create(null, "decimal", LogicalType.Decimal, false, true, Note).IsNumeric.ShouldBeTrue();
        DataType.Create(null, "int", LogicalType.Integer, false, false, Note).IsNumeric.ShouldBeTrue();
        DataType.Create(null, "text", LogicalType.String, true, false, Note).IsNumeric.ShouldBeFalse();
        Violation(() => DataType.Create(null, "weird", (LogicalType)99, false, false, Note), "R-CAT-01");
    }

    // UT-GLO-01 (R-GLO-01)
    [Fact]
    public void UT_GLO_01_Term_name_is_required_and_in_use_terms_are_deactivated_not_deleted()
    {
        GlossaryTerm.Create(" Customer ", " A buyer. ", "client").Name.ShouldBe("Customer");
        Violation(() => GlossaryTerm.Create("", "x", null), "R-GLO-01");
        Violation(() => CatalogueRules.EnsureCanDelete("Customer", 2), "R-CAT-01");

        var term = GlossaryTerm.Create("Customer", null, null);
        term.Update("Customer", null, null, isActive: false);
        term.IsActive.ShouldBeFalse();
    }

    // UT-DOM-01 (R-DOM-01)
    private static DomainNode Node(Guid? parent, string name) => new(Guid.NewGuid(), parent, name);

    [Fact]
    public void UT_DOM_01_Sibling_names_are_unique_case_insensitively_but_may_repeat_under_different_parents()
    {
        var finance = Node(null, "Finance");
        var hr = Node(null, "HR");
        var existing = new[] { finance, hr, Node(finance.Id, "Reporting") };

        Violation(() => DataDomain.Create(finance.Id, "reporting", null, Note, existing), "R-DOM-01");
        Violation(() => DataDomain.Create(null, "FINANCE", null, Note, existing), "R-DOM-01");
        DataDomain.Create(hr.Id, "Reporting", null, Note, existing).ParentDomainId.ShouldBe(hr.Id);
    }

    [Fact]
    public void UT_DOM_01_A_domain_cannot_be_moved_under_itself_or_a_descendant()
    {
        var root = Node(null, "Root");
        var child = Node(root.Id, "Child");
        var grandchild = Node(child.Id, "Grandchild");
        var existing = new[] { root, child, grandchild };

        Violation(() => DomainTree.EnsurePlacement(existing, root.Id, root.Id, "Root"), "R-DOM-01").Message.ShouldContain("under itself");
        Violation(() => DomainTree.EnsurePlacement(existing, root.Id, grandchild.Id, "Root"), "R-DOM-01");
        Should.NotThrow(() => DomainTree.EnsurePlacement(existing, grandchild.Id, root.Id, "Grandchild"));
    }

    [Fact]
    public void UT_DOM_01_Depth_of_five_is_allowed_and_six_is_rejected_including_moved_subtrees()
    {
        var chain = new List<DomainNode> { Node(null, "L1") };
        for (var level = 2; level <= 5; level++)
        {
            chain.Add(Node(chain[^1].Id, $"L{level}"));
        }

        Violation(() => DataDomain.Create(chain[^1].Id, "L6", null, Note, chain), "R-DOM-01").Message.ShouldContain("5 levels");
        Should.NotThrow(() => DataDomain.Create(chain[^2].Id, "L5b", null, Note, chain));

        var loneSubtree = Node(null, "Sub");
        var loneChild = Node(loneSubtree.Id, "SubChild");
        var all = chain.Concat([loneSubtree, loneChild]).ToList();
        Violation(() => DomainTree.EnsurePlacement(all, loneSubtree.Id, chain[^1].Id, "Sub"), "R-DOM-01");
        Should.NotThrow(() => DomainTree.EnsurePlacement(all, loneSubtree.Id, chain[^3].Id, "Sub"));
    }

    [Fact]
    public void UT_DOM_01_A_missing_parent_is_rejected_and_a_domain_with_objects_cannot_be_deleted()
    {
        Violation(() => DataDomain.Create(Guid.NewGuid(), "Orphan", null, Note, []), "R-DOM-01");
        Violation(() => DomainTree.EnsureCanDelete("Finance", 4), "R-DOM-01");
        Should.NotThrow(() => DomainTree.EnsureCanDelete("Finance", 0));
    }

    [Fact]
    public void Entity_stamps_come_from_the_supplied_clock_and_user()
    {
        var platform = Platform.Create("P", null);
        var created = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var later = created.AddHours(1);

        platform.StampCreated(created, "user-1");
        platform.StampModified(later, "user-2");

        platform.CreatedUtc.ShouldBe(created);
        platform.CreatedBy.ShouldBe("user-1");
        platform.ModifiedUtc.ShouldBe(later);
        platform.ModifiedBy.ShouldBe("user-2");
    }
}
