using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Shouldly;

namespace DataDictionary.Domain.Tests;

public class CompositionTests
{
    private static readonly Guid Customer = Guid.NewGuid();
    private static readonly Guid Address = Guid.NewGuid();
    private static readonly Guid Country = Guid.NewGuid();

    private static RuleViolationException Violation(Action action, string ruleId)
    {
        var ex = Should.Throw<RuleViolationException>(action);
        ex.RuleId.ShouldBe(ruleId);
        return ex;
    }

    private static ObjectComposition Edge(Guid parent, Guid child, string role = "role") => ObjectComposition.Create(parent, child, role, 0, 1, []);

    // UT-COMP-01
    [Fact]
    public void UT_COMP_01_An_object_cannot_contain_itself()
    {
        Violation(() => ObjectComposition.Create(Customer, Customer, "self", 0, 1, []), "R-COMP-01");
    }

    // UT-COMP-02
    [Fact]
    public void UT_COMP_02_Direct_two_step_and_longer_cycles_are_rejected_with_the_path()
    {
        var existing = new List<CompositionEdge> { new(Customer, Address, "address"), new(Address, Country, "country") };

        var ex = Violation(() => CompositionGraph.EnsureNoCycle(existing, Country, Customer, n => n.ToString("N")[..4]), "R-COMP-02");
        ex.Message.ShouldContain("→");

        Violation(() => CompositionGraph.EnsureNoCycle([new(Customer, Address, "a")], Address, Customer, _ => "x"), "R-COMP-02");

        var chain = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();
        var longChain = chain.Zip(chain.Skip(1), (a, b) => new CompositionEdge(a, b, "next")).ToList();
        Violation(() => CompositionGraph.EnsureNoCycle(longChain, chain[^1], chain[0], _ => "n"), "R-COMP-02");
    }

    [Fact]
    public void UT_COMP_02_The_message_names_each_object_along_the_cycle()
    {
        var names = new Dictionary<Guid, string> { [Customer] = "Customer", [Address] = "Address", [Country] = "Country" };
        var existing = new List<CompositionEdge> { new(Customer, Address, "address"), new(Address, Country, "country") };

        var ex = Violation(() => CompositionGraph.EnsureNoCycle(existing, Country, Customer, id => names[id]), "R-COMP-02");

        ex.Message.ShouldContain("Customer → Address → Country → Customer");
    }

    [Fact]
    public void UT_COMP_02_A_diamond_is_allowed()
    {
        var order = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var shared = Guid.NewGuid();
        var existing = new List<CompositionEdge> { new(order, a, "a"), new(order, b, "b"), new(a, shared, "s") };

        Should.NotThrow(() => CompositionGraph.EnsureNoCycle(existing, b, shared, _ => "n"));
    }

    // UT-COMP-03
    [Fact]
    public void UT_COMP_03_Role_names_are_unique_per_parent_case_insensitively_and_required()
    {
        var existing = new List<CompositionEdge> { new(Customer, Address, "Billing") };

        Violation(() => ObjectComposition.Create(Customer, Country, "billing", 0, 1, existing), "R-COMP-03");
        Should.NotThrow(() => ObjectComposition.Create(Customer, Country, "Shipping", 0, 1, existing));
        Should.NotThrow(() => ObjectComposition.Create(Address, Country, "Billing", 0, 1, existing));
        Violation(() => ObjectComposition.Create(Customer, Country, "  ", 0, 1, existing), "R-COMP-03");
        Violation(() => ObjectComposition.Create(Customer, Country, new string('x', 201), 0, 1, existing), "R-COMP-03");
    }

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(0, null, false)]
    [InlineData(1, 1, false)]
    [InlineData(2, 5, false)]
    [InlineData(-1, 1, true)]
    [InlineData(0, 0, true)]
    [InlineData(3, 2, true)]
    public void UT_COMP_03_Occurrence_rules_min_not_negative_max_unbounded_or_at_least_max_of_min_and_one(int min, int? max, bool expectError)
    {
        var create = () => ObjectComposition.Create(Customer, Address, "role", min, max, []);

        if (expectError) { Violation(() => create(), "R-COMP-04"); } else { Should.NotThrow(() => create()); }
    }

    [Fact]
    public void Updating_a_composition_re_checks_the_role_against_the_siblings_but_not_itself()
    {
        var edge = ObjectComposition.Create(Customer, Address, "Billing", 0, 1, []);
        var siblings = new List<CompositionEdge> { new(Customer, Country, "Shipping") };

        edge.Update("Home", 1, null, siblings.Concat([new CompositionEdge(Customer, Address, "Billing")]));
        edge.RoleName.ShouldBe("Home");
        Violation(() => edge.Update("shipping", 0, 1, siblings), "R-COMP-03");
        Should.NotThrow(() => edge.Update("Home", 0, 2, [new(Customer, Address, "Home")], selfRole: "Home"));
    }

    // UT-COMP-05 (R-COMP-06)
    [Fact]
    public void UT_COMP_05_Composition_can_be_edited_only_while_the_parent_has_a_Draft_revision_and_is_Active()
    {
        var draft = DictionaryObject.Create("Customer", null, new ObjectContent(ObjectType.MasterData, null, null, null, null, null, null));
        Should.NotThrow(draft.EnsureCanEditComposition);

        var approved = DictionaryObject.Create("Order", null, new ObjectContent(ObjectType.MasterData, null, null, null, null, null, null));
        approved.WorkingRevision!.SetState(RevisionState.Approved);
        Violation(approved.EnsureCanEditComposition, "R-COMP-06");

        var proposed = DictionaryObject.Create("Invoice", null, new ObjectContent(ObjectType.MasterData, null, null, null, null, null, null));
        proposed.WorkingRevision!.SetState(RevisionState.Proposed);
        Violation(proposed.EnsureCanEditComposition, "R-COMP-06");

        var retired = DictionaryObject.Create("Legacy", null, new ObjectContent(ObjectType.MasterData, null, null, null, null, null, null));
        retired.SetLifecycleStatus(LifecycleStatus.Retired);
        Violation(retired.EnsureCanEditComposition, "R-COMP-06");
    }

    // UT-COMP-04 pure part: the canonical walk
    [Fact]
    public void UT_COMP_04_The_canonical_walk_tags_each_object_with_its_path_and_stops_at_depth_ten()
    {
        var order = Guid.NewGuid();
        var line = Guid.NewGuid();
        var product = Guid.NewGuid();
        var edges = new List<CompositionEdge> { new(order, line, "Lines"), new(line, product, "Product") };

        var walk = CompositionGraph.Walk(order, edges).ToList();

        walk.Select(w => (w.ObjectId, w.Path)).ShouldBe([(order, ""), (line, "Lines"), (product, "Lines.Product")]);

        var chain = Enumerable.Range(0, 15).Select(_ => Guid.NewGuid()).ToList();
        var deep = chain.Zip(chain.Skip(1), (a, b) => new CompositionEdge(a, b, "next")).ToList();
        var deepWalk = CompositionGraph.Walk(chain[0], deep).ToList();
        deepWalk.Count.ShouldBe(CompositionGraph.MaxDepth + 1);
        deepWalk[^1].Depth.ShouldBe(CompositionGraph.MaxDepth);
    }

    [Fact]
    public void UT_COMP_04_The_walk_is_repeatable_and_survives_a_diamond_by_visiting_the_shared_object_once_per_path()
    {
        var order = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var shared = Guid.NewGuid();
        var edges = new List<CompositionEdge> { new(order, a, "A"), new(order, b, "B"), new(a, shared, "S"), new(b, shared, "S") };

        var first = CompositionGraph.Walk(order, edges).Select(w => w.Path).ToList();
        var second = CompositionGraph.Walk(order, edges).Select(w => w.Path).ToList();

        first.ShouldBe(second);
        first.ShouldBe(["", "A", "B", "A.S", "B.S"], ignoreOrder: true);
    }

    [Fact]
    public void The_walk_never_loops_even_if_bad_data_contains_a_cycle()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var walk = CompositionGraph.Walk(a, [new(a, b, "B"), new(b, a, "A")]).ToList();

        walk.Count.ShouldBe(CompositionGraph.MaxDepth + 1);
    }
}
