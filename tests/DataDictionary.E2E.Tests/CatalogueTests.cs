using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Shouldly;

namespace DataDictionary.E2E.Tests;

/// <summary>E2E-02 (catalogues): the seeded catalogues are visible, Admin can create entries, rule errors show beside the form.</summary>
public class CatalogueTests : PageTest
{
    private static readonly string BaseUrl = GridPage.BaseUrl;

    private async Task OpenAsync(string user, string slug)
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/{user}");
        await Page.GotoAsync($"{BaseUrl}/catalogues/{slug}", new() { WaitUntil = WaitUntilState.NetworkIdle });
        await Page.Locator("#grid-status").WaitForAsync();
    }

    [Fact]
    public async Task E2E_02_Reader_sees_the_placeholder_classification_levels_and_no_edit_buttons()
    {
        await OpenAsync("reader", "classification-levels");

        var grid = Page.Locator("table");
        await Expect(grid.GetByText("Restricted", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(grid.GetByText("Public", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#new-entry")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task E2E_02_Admin_creates_a_platform_and_a_duplicate_is_refused_with_the_rule_id()
    {
        var name = $"E2E Platform {Guid.NewGuid():N}"[..30];
        await OpenAsync("admin", "platforms");

        await Page.Locator("#new-entry").ClickAsync();
        await Page.GetByRole(AriaRole.Dialog).GetByLabel("Name", new() { Exact = false }).FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Expect(Page.GetByText("Saved.")).ToBeVisibleAsync();

        await Page.GetByLabel("Search by name").FillAsync(name);
        await Expect(Page.Locator("table").GetByText(name)).ToBeVisibleAsync();

        await Page.Locator("#new-entry").ClickAsync();
        await Page.GetByRole(AriaRole.Dialog).GetByLabel("Name", new() { Exact = false }).FillAsync(name.ToUpperInvariant());
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        var error = Page.Locator("#entry-error");
        await Expect(error).ToContainTextAsync("R-CAT-01");
        await Expect(error).ToContainTextAsync("already exists");
    }

    [Fact]
    public async Task E2E_02_Classification_without_an_approval_reference_shows_the_rule_error_beside_the_form()
    {
        await OpenAsync("admin", "classification-levels");

        await Page.Locator("#new-entry").ClickAsync();
        await Page.GetByRole(AriaRole.Dialog).GetByLabel("Name", new() { Exact = false }).FillAsync($"Rule check {Guid.NewGuid():N}"[..20]);
        await Page.GetByLabel("Change note").FillAsync("e2e");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

        await Expect(Page.Locator("#entry-error")).ToContainTextAsync("R-CAT-01");
        await Expect(Page.Locator("#entry-error")).ToContainTextAsync("Approval reference");
    }
}
