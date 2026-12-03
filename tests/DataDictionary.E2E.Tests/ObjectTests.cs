using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;

namespace DataDictionary.E2E.Tests;

/// <summary>E2E-02 (objects): a Steward creates an object and its owners; rule errors show with their IDs; a Reader sees no drafts.</summary>
public class ObjectTests : PageTest
{
    private static readonly string BaseUrl = GridPage.BaseUrl;
    private static readonly Regex ObjectUrl = new("/objects/[0-9a-f-]{36}$");

    private async Task SignInAsync(string user) => await Page.GotoAsync($"{BaseUrl}/dev-login/{user}");

    [Fact]
    public async Task E2E_02_Steward_creates_an_object_adds_an_owner_and_a_duplicate_owner_is_refused()
    {
        var name = $"E2E Object {Guid.NewGuid():N}"[..28];
        await SignInAsync("steward");
        await Page.GotoAsync($"{BaseUrl}/objects/new", new() { WaitUntil = WaitUntilState.NetworkIdle });

        await Page.GetByLabel("Name").First.FillAsync(name);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        await Expect(Page.Locator("#revision-state")).ToContainTextAsync("Draft");

        await Page.GetByLabel("Entra object id").FillAsync("oid-e2e");
        await Page.GetByLabel("Name").Last.FillAsync("Ada Lovelace");
        await Page.Locator("#add-owner").ClickAsync();
        await Expect(Page.Locator("#owners-table")).ToContainTextAsync("Ada Lovelace");

        await Page.GetByLabel("Entra object id").FillAsync("OID-E2E");
        await Page.Locator("#add-owner").ClickAsync();
        await Expect(Page.Locator("#owner-error")).ToContainTextAsync("R-OWN-02");
    }

    [Fact]
    public async Task E2E_02_Duplicate_object_name_shows_the_rule_id_beside_the_form()
    {
        var name = $"E2E Dup {Guid.NewGuid():N}"[..24];
        await SignInAsync("steward");

        await Page.GotoAsync($"{BaseUrl}/objects/new", new() { WaitUntil = WaitUntilState.NetworkIdle });
        await Page.GetByLabel("Name").First.FillAsync(name);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);

        await Page.GotoAsync($"{BaseUrl}/objects/new", new() { WaitUntil = WaitUntilState.NetworkIdle });
        await Page.GetByLabel("Name").First.FillAsync(name.ToUpperInvariant());
        await Page.Locator("#save-object").ClickAsync();

        await Expect(Page.Locator("#object-error")).ToContainTextAsync("R-OBJ-01");
    }

    [Fact]
    public async Task E2E_02_Reader_and_admin_have_no_New_object_button()
    {
        foreach (var user in new[] { "reader", "admin" })
        {
            await SignInAsync(user);
            await Page.GotoAsync($"{BaseUrl}/objects");
            await Page.Locator("#grid-status").WaitForAsync();
            await Expect(Page.Locator("#new-object")).ToHaveCountAsync(0);
        }
    }
}
