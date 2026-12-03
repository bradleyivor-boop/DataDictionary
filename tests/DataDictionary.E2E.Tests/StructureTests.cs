using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;

namespace DataDictionary.E2E.Tests;

/// <summary>E2E: how things fit together is visible: home page, object structure, canonical list, used-by links, reference-data labels.</summary>
public class StructureTests : PageTest
{
    private static readonly string BaseUrl = GridPage.BaseUrl;
    private static readonly Regex ObjectUrl = new("/objects/(?<id>[0-9a-f-]{36})$");

    private ILocator Control(string label) =>
        Page.Locator(".mud-input-control").Filter(new() { Has = Page.Locator("label", new() { HasTextString = label }) }).First;

    private async Task OpenTabAsync(string name) => await Page.GetByRole(AriaRole.Tab, new() { Name = name }).ClickAsync();

    private async Task PickAsync(string label, string option)
    {
        await Control(label).Locator(".mud-input").First.ClickAsync();
        await Page.Locator(".mud-popover-open .mud-list-item").GetByText(option, new() { Exact = true }).ClickAsync();
    }

    private async Task<(string Id, string Name)> CreateObjectAsync(string prefix)
    {
        var name = $"{prefix} {Guid.NewGuid():N}"[..Math.Min(28, prefix.Length + 9)];
        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/new");
        await Page.GetByLabel("Name").First.FillAsync(name);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        return (ObjectUrl.Match(Page.Url).Groups["id"].Value, name);
    }

    [Fact]
    public async Task E2E_Home_explains_how_the_pieces_fit_and_separates_reference_data_from_the_dictionary()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/");

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Your data dictionary" })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Reference data", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#how-it-fits")).ToContainTextAsync("Specific to a field");
        await Expect(Page.Locator("#how-it-fits")).ToContainTextAsync("Picked from reference data");
        await Expect(Page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" })).ToContainTextAsync("Your dictionary");
        await Expect(Page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" })).ToContainTextAsync("Reference data");
    }

    [Fact]
    public async Task E2E_Steward_makes_one_object_contain_another_and_both_pages_show_the_link()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (orderId, orderName) = await CreateObjectAsync("Ord");
        var (_, lineName) = await CreateObjectAsync("Line");

        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{orderId}");
        await Expect(Page.Locator("#object-summary")).ToContainTextAsync("0 other object(s)");
        await OpenTabAsync("Structure");
        await Expect(Page.Locator("#contains-empty")).ToBeVisibleAsync();

        await PickAsync("Object to contain", lineName);
        await Page.GetByLabel("Role (what it is here").FillAsync("Lines");
        await Page.Locator("#save-link").ClickAsync();

        await Expect(Page.Locator("#contains-table")).ToContainTextAsync(lineName);
        await Expect(Page.Locator("#contains-table")).ToContainTextAsync("Lines");
        await OpenTabAsync("Details");
        await Expect(Page.Locator("#object-summary")).ToContainTextAsync("1 other object(s)");

        await OpenTabAsync("Structure");
        await Page.Locator("#contains-table").GetByRole(AriaRole.Link, new() { Name = lineName }).ClickAsync();
        await OpenTabAsync("Structure");
        await Expect(Page.Locator("#used-by")).ToContainTextAsync(orderName);
        await Expect(Page.Locator("#used-by")).ToContainTextAsync("Lines");
    }

    [Fact]
    public async Task E2E_A_cycle_is_refused_with_the_rule_id_and_the_whole_path()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (aId, aName) = await CreateObjectAsync("CycA");
        var (bId, bName) = await CreateObjectAsync("CycB");

        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{aId}");
        await OpenTabAsync("Structure");
        await PickAsync("Object to contain", bName);
        await Page.GetByLabel("Role (what it is here").FillAsync("b");
        await Page.Locator("#save-link").ClickAsync();
        await Expect(Page.Locator("#contains-table")).ToBeVisibleAsync();

        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{bId}");
        await OpenTabAsync("Structure");
        await PickAsync("Object to contain", aName);
        await Page.GetByLabel("Role (what it is here").FillAsync("a");
        await Page.Locator("#save-link").ClickAsync();

        await Expect(Page.Locator("#link-error")).ToContainTextAsync("R-COMP-02");
        await Expect(Page.Locator("#link-error")).ToContainTextAsync($"{aName} → {bName} → {aName}");
    }

    [Fact]
    public async Task E2E_The_canonical_list_shows_contained_fields_with_their_path()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (parentId, _) = await CreateObjectAsync("CanP");
        var (childId, childName) = await CreateObjectAsync("CanC");

        foreach (var (objectId, field) in new[] { (parentId, "ParentField"), (childId, "ChildField") })
        {
            await Interactive.GotoAsync(Page, $"{BaseUrl}/items/new?objectId={objectId}");
            await Page.GetByLabel("Field name (technical)").FillAsync(field);
            await Page.GetByLabel("Field label").FillAsync(field);
            await PickAsync("Data type", "Text");
            await Page.Locator("#save-item").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/items/[0-9a-f-]{36}$"));
        }

        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{parentId}");
        await OpenTabAsync("Structure");
        await PickAsync("Object to contain", childName);
        await Page.GetByLabel("Role (what it is here").FillAsync("Child");
        await Page.Locator("#save-link").ClickAsync();
        await Expect(Page.Locator("#contains-table")).ToBeVisibleAsync();

        await Page.Locator("#canonical-panel").GetByText("All fields including contained objects").ClickAsync();
        var table = Page.Locator("#canonical-table");
        await Expect(table).ToContainTextAsync("ParentField");
        await Expect(table).ToContainTextAsync("ChildField");
        await Expect(table.Locator("tr", new() { HasTextString = "ChildField" })).ToContainTextAsync("Child");
        await Expect(Page.Locator("#fields-table")).ToContainTextAsync("ParentField");
    }

    [Fact]
    public async Task E2E_A_catalogue_entry_shows_what_uses_it_and_the_link_filters_the_field_list()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (objectId, _) = await CreateObjectAsync("Use");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/items/new?objectId={objectId}");
        await Page.GetByLabel("Field name (technical)").FillAsync("UsesText");
        await Page.GetByLabel("Field label").FillAsync("Uses text");
        await PickAsync("Data type", "Text");
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page.Locator("#field-context")).ToContainTextAsync("reference data");
        await Expect(Page.Locator("#field-context")).ToContainTextAsync("Text");
        await Expect(Page.Locator("#lineage-placeholder")).ToBeVisibleAsync();

        await Page.GotoAsync($"{BaseUrl}/dev-login/admin");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/catalogues/data-types");
        var row = Page.Locator("tbody tr").Filter(new() { HasText = "Text" }).First;
        await Expect(row).ToContainTextAsync("field(s)");
        await row.GetByRole(AriaRole.Link).Filter(new() { HasTextRegex = new Regex("field\\(s\\)") }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/items\\?dataTypeId="));
        await Expect(Page.Locator(".page-help")).ToContainTextAsync("Showing only fields that use");
        await Page.GetByLabel("Search name or label").FillAsync("UsesText");
        await Expect(Page.Locator("tbody")).ToContainTextAsync("UsesText");
    }

    [Fact]
    public async Task E2E_Item_form_marks_which_choices_come_from_reference_data()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (objectId, _) = await CreateObjectAsync("Ref");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/items/new?objectId={objectId}");

        await Expect(Page.Locator(".page-help")).ToContainTextAsync("picked from a shared list");
        await Expect(Page.GetByText("Reference data: decides which size settings apply.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Reference data: how sensitive this field is")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task E2E_Tree_shows_the_object_with_its_fields_and_contained_objects_and_a_field_can_be_edited_in_place()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (parentId, parentName) = await CreateObjectAsync("TreeP");
        var (childId, childName) = await CreateObjectAsync("TreeC");

        foreach (var (objectId, field) in new[] { (parentId, "ParentField"), (childId, "ChildField") })
        {
            await Interactive.GotoAsync(Page, $"{BaseUrl}/items/new?objectId={objectId}");
            await Page.GetByLabel("Field name (technical)").FillAsync(field);
            await Page.GetByLabel("Field label").FillAsync(field);
            await PickAsync("Data type", "Text");
            await Page.Locator("#save-item").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/items/[0-9a-f-]{36}$"));
        }

        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{parentId}");
        await OpenTabAsync("Structure");
        await PickAsync("Object to contain", childName);
        await Page.GetByLabel("Role (what it is here").FillAsync("Child");
        await Page.Locator("#save-link").ClickAsync();
        await Expect(Page.Locator("#contains-table")).ToBeVisibleAsync();

        await OpenTabAsync("Tree");
        var tree = Page.Locator("#object-tree");
        await Expect(tree).ToContainTextAsync(parentName);
        await Expect(tree).ToContainTextAsync("ParentField");
        await Expect(tree).ToContainTextAsync($"Child: {childName}");
        await Expect(tree).ToContainTextAsync("ChildField");

        await tree.GetByText("ChildField").ClickAsync();
        var editor = Page.Locator("#tree-editor");
        await Expect(editor.GetByLabel("Field label")).ToHaveValueAsync("ChildField");
        await editor.GetByLabel("Description").FillAsync("Edited in the tree");
        await editor.Locator("#save-item").ClickAsync();
        await Expect(Page.GetByText("Saved.")).ToBeVisibleAsync();

        await tree.GetByText("ChildField").ClickAsync();
        await Expect(editor.GetByLabel("Description")).ToHaveValueAsync("Edited in the tree");
    }

    [Fact]
    public async Task E2E_Tree_lets_a_steward_add_a_field_to_a_selected_object()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        var (objectId, objectName) = await CreateObjectAsync("TreeAdd");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/{objectId}");
        await OpenTabAsync("Tree");

        await Page.Locator("#object-tree").GetByText(objectName).ClickAsync();
        await Page.Locator("#tree-add-field").ClickAsync();
        var editor = Page.Locator("#tree-editor");
        await editor.GetByLabel("Field name (technical)").FillAsync("AddedInTree");
        await editor.GetByLabel("Field label").FillAsync("Added in tree");
        await PickAsync("Data type", "Text");
        await editor.Locator("#save-item").ClickAsync();

        await Expect(Page.Locator("#object-tree")).ToContainTextAsync("AddedInTree");
    }
}
