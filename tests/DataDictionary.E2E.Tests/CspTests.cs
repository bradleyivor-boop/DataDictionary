using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Shouldly;

namespace DataDictionary.E2E.Tests;

/// <summary>AC-P0-12 / IT-SEC-08: Blazor Server and MudBlazor run under the strict CSP with no violations.</summary>
public class CspTests : PageTest
{
    [Fact]
    public async Task IT_SEC_08_Pages_and_grid_work_under_the_CSP_with_no_violations()
    {
        var problems = new List<string>();
        Page.Console += (_, message) =>
        {
            if (message.Type == "error" || message.Text.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"console {message.Type}: {message.Text}");
            }
        };
        Page.PageError += (_, error) => problems.Add($"page error: {error}");

        await Page.GotoAsync($"{Site.BaseUrl}/dev-login/steward");
        var response = await Page.GotoAsync($"{Site.BaseUrl}/items", new() { WaitUntil = WaitUntilState.NetworkIdle });
        response.ShouldNotBeNull();
        response.Headers["content-security-policy"].ShouldContain("script-src 'self';");
        await Interactive.WaitAsync(Page);
        await Page.Locator("#grid-status").WaitForAsync();

        await Page.Locator("span.column-header", new() { HasText = "Field" }).First.ClickAsync();
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Page.GetByLabel("Search name or label").FillAsync("a");
        await Page.WaitForTimeoutAsync(800);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Next page" }).ClickAsync();
        await Page.WaitForTimeoutAsync(500);

        problems.ShouldBeEmpty(string.Join("\n", problems));
    }
}
