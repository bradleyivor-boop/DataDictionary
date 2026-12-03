using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;

namespace DataDictionary.E2E.Tests;

/// <summary>E2E-02 and CT-ITEM-01..05 against the real app: the item form shows and hides fields by the rules, with feedback beside each field.</summary>
public class ItemTests : PageTest
{
    private static readonly string BaseUrl = GridPage.BaseUrl;
    private static readonly Regex ObjectUrl = new("/objects/(?<id>[0-9a-f-]{36})$");
    private static readonly Regex ItemUrl = new("/items/[0-9a-f-]{36}$");

    private async Task<string> CreateObjectAsync()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/steward");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/objects/new");
        await Page.GetByLabel("Name").First.FillAsync($"E2E Obj {Guid.NewGuid():N}"[..24]);
        await Page.Locator("#save-object").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ObjectUrl);
        return ObjectUrl.Match(Page.Url).Groups["id"].Value;
    }

    private async Task OpenNewItemAsync()
    {
        var objectId = await CreateObjectAsync();
        await Interactive.GotoAsync(Page, $"{BaseUrl}/items/new?objectId={objectId}");
        await Expect(Page.GetByLabel("Field label")).ToBeVisibleAsync();
    }

    /// <summary>MudBlazor selects do not expose their label to GetByLabel, so find the control by its label text.</summary>
    private ILocator Control(string label) =>
        Page.Locator(".mud-input-control").Filter(new() { Has = Page.Locator("label", new() { HasTextString = label }) }).First;

    private async Task PickAsync(string label, string option)
    {
        await Control(label).Locator(".mud-input").First.ClickAsync();
        await Page.Locator(".mud-popover-open .mud-list-item").GetByText(option, new() { Exact = true }).ClickAsync();
    }

    [Fact]
    public async Task CT_ITEM_01_Length_precision_and_numeric_settings_show_by_the_chosen_data_type()
    {
        await OpenNewItemAsync();

        await PickAsync("Data type", "Text");
        await Expect(Page.GetByLabel("Length")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Precision (total digits)")).ToHaveCountAsync(0);
        await Expect(Page.GetByLabel("Minimum value")).ToHaveCountAsync(0);

        await PickAsync("Data type", "Decimal number");
        await Expect(Page.GetByLabel("Precision (total digits)")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Minimum value")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Length")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task CT_ITEM_02_05_PII_shows_its_fields_and_a_missing_category_is_reported_beside_the_field_with_the_rule_id()
    {
        await OpenNewItemAsync();
        await Expect(Control("PII category")).ToHaveCountAsync(0);
        await Expect(Page.GetByLabel("Masking or protection rule")).ToHaveCountAsync(0);

        await Page.GetByLabel("Contains PII").CheckAsync();
        await Expect(Control("PII category")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Masking or protection rule")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-rule='R-ITEM-08']")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-rule='R-ITEM-09']")).ToBeVisibleAsync();

        await PickAsync("Special category", "Health");
        await Expect(Control("Privacy approval reference")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-rule='R-ITEM-08']")).ToHaveCountAsync(0);

        await Page.GetByLabel("Contains PII").UncheckAsync();
        await Expect(Control("PII category")).ToHaveCountAsync(0);
        await Expect(Control("Privacy approval reference")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task CT_ITEM_03_Choosing_Mandatory_fixes_nullable_and_raises_the_minimum_occurrences()
    {
        await OpenNewItemAsync();

        await PickAsync("Requirement", "Mandatory");

        await Expect(Page.GetByLabel("Nullable")).ToBeDisabledAsync();
        await Expect(Page.GetByLabel("Nullable")).Not.ToBeCheckedAsync();
        await Expect(Page.GetByLabel("Minimum occurrences")).ToHaveValueAsync("1");

        await PickAsync("Requirement", "Optional");
        await Expect(Page.GetByLabel("Nullable")).ToBeEnabledAsync();
        await Expect(Page.GetByLabel("Minimum occurrences")).ToHaveValueAsync("0");
    }

    [Fact]
    public async Task CT_ITEM_04_The_external_identifier_unique_flag_appears_only_with_the_external_identifier()
    {
        await OpenNewItemAsync();
        await Expect(Page.GetByLabel("External identifier is unique")).ToHaveCountAsync(0);

        await Page.GetByLabel("External identifier", new() { Exact = true }).CheckAsync();
        await Expect(Page.GetByLabel("External identifier is unique")).ToBeVisibleAsync();

        await Page.GetByLabel("External identifier", new() { Exact = true }).UncheckAsync();
        await Expect(Page.GetByLabel("External identifier is unique")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task E2E_02_Steward_saves_a_field_and_a_duplicate_name_in_the_same_object_is_refused_with_the_rule_id()
    {
        await OpenNewItemAsync();
        var objectUrl = Page.Url;

        await Page.GetByLabel("Field name (technical)").FillAsync("CustomerName");
        await Page.GetByLabel("Field label").FillAsync("Customer name");
        await PickAsync("Data type", "Text");
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page).ToHaveURLAsync(ItemUrl);
        await Expect(Page.Locator("#revision-state")).ToContainTextAsync("Draft");
        await Expect(Page.Locator("#approval-blockers")).ToContainTextAsync("classification");

        await Interactive.GotoAsync(Page, objectUrl);
        await Page.GetByLabel("Field name (technical)").FillAsync("CUSTOMERNAME");
        await Page.GetByLabel("Field label").FillAsync("Again");
        await PickAsync("Data type", "Text");
        await Page.Locator("#save-item").ClickAsync();
        await Expect(Page.Locator("#item-error")).ToContainTextAsync("R-ITEM-02");
    }

    [Fact]
    public async Task E2E_02_Reader_has_no_New_field_button_and_the_field_list_loads()
    {
        await Page.GotoAsync($"{BaseUrl}/dev-login/reader");
        await Interactive.GotoAsync(Page, $"{BaseUrl}/items");
        await Page.Locator("#grid-status").WaitForAsync();
        await Expect(Page.Locator("#new-item")).ToHaveCountAsync(0);
    }
}
