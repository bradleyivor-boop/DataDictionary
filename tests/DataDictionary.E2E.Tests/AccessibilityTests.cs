using System.Text;
using System.Text.RegularExpressions;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Shouldly;
using Xunit.Abstractions;

namespace DataDictionary.E2E.Tests;

/// <summary>
/// NF-A11Y-01 (AC-P1-13): every main page has no serious or critical axe violations (WCAG 2.2 AA rules), and the object tree can be
/// used from the keyboard. Findings are written to artifacts/axe-p1.md. The manual checklist is in docs/accessibility-p1.md.
/// </summary>
public class AccessibilityTests(ITestOutputHelper output) : PageTest
{
    private static readonly string[] Tags = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"];
    private static readonly Regex ObjectUrl = new("/objects/(?<id>[0-9a-f-]{36})$");
    private static readonly List<string> Report = [];

    private async Task SignInAsync(string user) => await Page.GotoAsync($"{Site.BaseUrl}/dev-login/{user}");

    private async Task OpenAsync(string path)
    {
        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}{path}");
        if (await Page.Locator("#grid-status").CountAsync() > 0)
        {
            await Page.Locator("tbody tr, #grid-status").First.WaitForAsync();
            await Expect(Page.Locator(".mud-progress-linear")).ToHaveCountAsync(0); // the grid's own loading bar is only there while it loads
        }
    }

    private async Task AssertNoSeriousViolationsAsync(string page)
    {
        // Notifications fade in and out, and axe would measure them half-transparent; scan once they are gone.
        await Expect(Page.Locator(".mud-snackbar")).ToHaveCountAsync(0, new() { Timeout = 15_000 });

        var results = await Page.RunAxe(new AxeRunOptions { RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. Tags] } });
        var serious = results.Violations.Where(v => v.Impact is "serious" or "critical").ToList();
        var lines = results.Violations.Select(v => $"{v.Impact,-9} {v.Id}: {v.Help} ({v.Nodes.Length} nodes) {string.Join(" | ", v.Nodes.Take(2).Select(n => string.Join(" ", n.Target) + " " + (n.Html ?? "")[..Math.Min(140, (n.Html ?? "").Length)]))}").ToList();
        foreach (var line in lines)
        {
            output.WriteLine($"{page}: {line}");
        }

        lock (Report)
        {
            Report.Add($"## {page}\n\n{results.Violations.Length} violations ({serious.Count} serious or critical), {results.Passes.Length} rules passed.\n\n" +
                       string.Join("\n", lines.Select(l => "- " + l)));
            WriteReport();
        }

        serious.Select(v => $"{v.Impact} {v.Id}: {v.Help}: " + string.Join(" | ", v.Nodes.Take(3).Select(n => string.Join(" ", n.Target))))
            .ShouldBeEmpty($"{page}: serious or critical accessibility violations");
    }

    private static void WriteReport()
    {
        var root = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !File.Exists(Path.Combine(root, "DataDictionary.slnx")); i++)
        {
            root = Path.GetFullPath(Path.Combine(root, ".."));
        }

        var folder = Path.Combine(root, "artifacts");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "axe-p1.md"), "# P1 automated accessibility scan (axe, WCAG 2.2 AA and best-practice rules)\n\n" + string.Join("\n\n", Report));
    }

    [Fact]
    public async Task NF_A11Y_01_Home_page()
    {
        await SignInAsync("steward");
        await OpenAsync("/");
        await AssertNoSeriousViolationsAsync("Home");
    }

    [Theory]
    [InlineData("/objects", "Object list")]
    [InlineData("/items", "Field list")]
    [InlineData("/catalogues/data-types", "Reference data: data types")]
    [InlineData("/catalogues/classification-levels", "Reference data: classification")]
    [InlineData("/catalogues/glossary", "Reference data: glossary")]
    public async Task NF_A11Y_01_List_pages(string path, string name)
    {
        await SignInAsync("admin");
        await OpenAsync(path);
        await AssertNoSeriousViolationsAsync(name);
    }

    [Fact]
    public async Task NF_A11Y_01_Reference_data_dialog()
    {
        await SignInAsync("admin");
        await OpenAsync("/catalogues/platforms");
        await Page.Locator("#new-entry").ClickAsync();
        await Page.GetByRole(AriaRole.Dialog).WaitForAsync();
        await AssertNoSeriousViolationsAsync("Reference data: add dialog");
    }

    [Fact]
    public async Task NF_A11Y_01_Object_tabs_and_item_form()
    {
        await SignInAsync("steward");
        await OpenAsync("/objects/new");
        await AssertNoSeriousViolationsAsync("New object form");

        await Page.GetByLabel("Name").First.FillAsync($"A11y {Guid.NewGuid():N}"[..20]);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        var objectId = ObjectUrl.Match(Page.Url).Groups["id"].Value;
        await Interactive.WaitAsync(Page);
        await AssertNoSeriousViolationsAsync("Object, Details tab");

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Structure" }).ClickAsync();
        await Page.Locator("#save-link").WaitForAsync();
        await AssertNoSeriousViolationsAsync("Object, Structure tab");

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tree" }).ClickAsync();
        await Page.Locator("#object-tree").WaitForAsync();
        await AssertNoSeriousViolationsAsync("Object, Tree tab");

        await OpenAsync($"/items/new?objectId={objectId}");
        await AssertNoSeriousViolationsAsync("New field form");

        await Page.GetByLabel("Contains PII").CheckAsync();
        await Expect(Page.Locator("label").Filter(new() { HasText = "PII category" }).First).ToBeVisibleAsync();
        await AssertNoSeriousViolationsAsync("New field form with personal-data fields shown");
    }

    [Fact]
    public async Task NF_A11Y_02_The_object_tree_can_be_used_from_the_keyboard()
    {
        await SignInAsync("steward");
        await OpenAsync("/objects/new");
        await Page.GetByLabel("Name").First.FillAsync($"Kbd {Guid.NewGuid():N}"[..20]);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        var objectId = ObjectUrl.Match(Page.Url).Groups["id"].Value;

        await OpenAsync($"/items/new?objectId={objectId}");
        await Page.GetByLabel("Field name (technical)").FillAsync("KeyboardField");
        await Page.GetByLabel("Field label").FillAsync("Keyboard field");
        await Page.Locator(".mud-input-control").Filter(new() { Has = Page.Locator("label", new() { HasTextString = "Data type" }) }).First.Locator(".mud-input").First.ClickAsync();
        await Page.Locator(".mud-popover-open .mud-list-item").GetByText("Text", new() { Exact = true }).ClickAsync();
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/items/[0-9a-f-]{36}$"));

        await OpenAsync($"/objects/{objectId}");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tree" }).ClickAsync();
        var tree = Page.Locator("#object-tree");
        await Expect(tree).ToContainTextAsync("KeyboardField");

        // Tab reaches the tree (one tab stop); arrows move; Enter selects.
        var treeItems = Page.GetByRole(AriaRole.Treeitem);
        var root = treeItems.First;
        await root.FocusAsync();
        await Expect(root).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(treeItems.Filter(new() { HasText = "KeyboardField" })).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.Locator("#tree-editor").GetByLabel("Field label")).ToHaveValueAsync("Keyboard field");

        // Left goes back to the parent object; Left again closes it; Right opens it again.
        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(root).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(root).ToHaveAttributeAsync("aria-expanded", "false");
        await Page.Keyboard.PressAsync("ArrowRight");
        await Expect(root).ToHaveAttributeAsync("aria-expanded", "true");
    }
}
