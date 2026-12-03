using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;

namespace DataDictionary.E2E.Tests;

/// <summary>The platform on objects and fields, and the Edit and Delete buttons on the object and field lists.</summary>
public class PlatformAndActionsTests : PageTest
{
    private static readonly Regex ObjectUrl = new("/objects/(?<id>[0-9a-f-]{36})$");
    private static readonly Regex ItemUrl = new("/items/[0-9a-f-]{36}$");

    private ILocator Control(string label) =>
        Page.Locator(".mud-input-control").Filter(new() { Has = Page.Locator("label", new() { HasTextString = label }) }).First;

    private async Task PickAsync(string label, string option)
    {
        await Control(label).Locator(".mud-input").First.ClickAsync();
        await Page.Locator(".mud-popover-open .mud-list-item").GetByText(option, new() { Exact = true }).ClickAsync();
    }

    private async Task<(string Id, string Name)> CreateObjectAsync(string prefix, string? platform = null)
    {
        var name = $"{prefix} {Guid.NewGuid():N}"[..Math.Min(28, prefix.Length + 9)];
        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects/new");
        await Page.GetByLabel("Name").First.FillAsync(name);
        if (platform is not null)
        {
            await PickAsync("Golden-record platform", platform);
        }

        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        return (ObjectUrl.Match(Page.Url).Groups["id"].Value, name);
    }

    private async Task ConfirmDeleteAsync() =>
        await Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();

    [Fact]
    public async Task E2E_The_object_shows_its_golden_record_platform_on_the_summary_and_in_the_list()
    {
        await Page.GotoAsync($"{Site.BaseUrl}/dev-login/steward");
        var (id, name) = await CreateObjectAsync("Plat", "SQL Server");

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects/{id}");
        await Expect(Page.Locator("#object-summary")).ToContainTextAsync("Golden-record platform");
        await Expect(Page.Locator("#object-summary")).ToContainTextAsync("SQL Server");

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects");
        await Page.GetByLabel("Search by name").FillAsync(name);
        await Expect(Page.Locator("tbody tr").Filter(new() { HasText = name })).ToContainTextAsync("SQL Server");
    }

    [Fact]
    public async Task E2E_A_field_can_have_a_platform_and_it_shows_on_its_page_and_in_the_lists()
    {
        await Page.GotoAsync($"{Site.BaseUrl}/dev-login/steward");
        var (objectId, _) = await CreateObjectAsync("FldPlat");

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/items/new?objectId={objectId}");
        await Page.GetByLabel("Field name (technical)").FillAsync("OnSqlServer");
        await Page.GetByLabel("Field label").FillAsync("On SQL Server");
        await PickAsync("Platform", "SQL Server");
        await PickAsync("Data type", "nvarchar (SQL Server)");
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ItemUrl);
        await Expect(Page.Locator("#field-context")).ToContainTextAsync("SQL Server");

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/items?objectId={objectId}");
        // The grid shows a placeholder row first; with several browsers sharing one database the real rows can take a few seconds.
        await Expect(Page.Locator("tbody tr").Filter(new() { HasText = "OnSqlServer" })).ToContainTextAsync("SQL Server", new() { Timeout = 20_000 });
    }

    [Fact]
    public async Task E2E_Object_list_has_Edit_and_Delete_and_Delete_asks_first()
    {
        await Page.GotoAsync($"{Site.BaseUrl}/dev-login/steward");
        var (id, name) = await CreateObjectAsync("RowDel");

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects");
        await Page.GetByLabel("Search by name").FillAsync(name);
        var row = Page.Locator("tbody tr").Filter(new() { HasText = name });

        await row.GetByRole(AriaRole.Link, new() { Name = $"Edit {name}" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/objects/{id}$"));

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects");
        await Page.GetByLabel("Search by name").FillAsync(name);
        await row.GetByRole(AriaRole.Button, new() { Name = $"Delete {name}" }).ClickAsync();
        await Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(row).ToBeVisibleAsync();

        await row.GetByRole(AriaRole.Button, new() { Name = $"Delete {name}" }).ClickAsync();
        await ConfirmDeleteAsync();
        await Expect(Page.GetByText($"Deleted {name}.")).ToBeVisibleAsync();
        await Expect(row).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task E2E_Field_list_has_Edit_and_Delete()
    {
        await Page.GotoAsync($"{Site.BaseUrl}/dev-login/steward");
        var (objectId, _) = await CreateObjectAsync("FldDel");
        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/items/new?objectId={objectId}");
        await Page.GetByLabel("Field name (technical)").FillAsync("RowField");
        await Page.GetByLabel("Field label").FillAsync("Row field");
        await PickAsync("Data type", "Text");
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ItemUrl);

        await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/items?objectId={objectId}");
        var row = Page.Locator("tbody tr").Filter(new() { HasText = "RowField" });
        await Expect(row.GetByRole(AriaRole.Link, new() { Name = "Edit RowField" })).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(Page.Locator("#grid-status")).ToHaveAttributeAsync("data-total", "1"); // the list is filtered to this object, not every field

        await row.GetByRole(AriaRole.Button, new() { Name = "Delete RowField" }).ClickAsync();
        await ConfirmDeleteAsync();
        await Expect(Page.GetByText("Deleted RowField.")).ToBeVisibleAsync();
        await Expect(row).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task E2E_Readers_and_admins_see_no_Edit_or_Delete_buttons_on_the_lists()
    {
        foreach (var user in new[] { "reader", "admin" })
        {
            await Page.GotoAsync($"{Site.BaseUrl}/dev-login/{user}");
            await Interactive.GotoAsync(Page, $"{Site.BaseUrl}/objects");
            await Page.Locator("#grid-status").WaitForAsync();
            await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasTextRegex = new Regex("^Delete$") })).ToHaveCountAsync(0);
            await Expect(Page.GetByRole(AriaRole.Link).Filter(new() { HasTextRegex = new Regex("^Edit$") })).ToHaveCountAsync(0);
        }
    }
}
