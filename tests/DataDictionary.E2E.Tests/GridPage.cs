using System.Diagnostics;
using System.Globalization;
using Microsoft.Playwright;

namespace DataDictionary.E2E.Tests;

/// <summary>
/// Helpers for the grid spike page. Waits poll an attribute instead of using WaitForFunction, because
/// WaitForFunction evaluates a string and the app's CSP (correctly) forbids unsafe-eval.
/// </summary>
internal static class GridPage
{
    public static string BaseUrl { get; } =
        Environment.GetEnvironmentVariable("E2E_BASE_URL") ?? "https://localhost:7100";

    public static async Task<IResponse> OpenAsync(IPage page, string user = "reader")
    {
        await page.GotoAsync($"{BaseUrl}/dev-login/{user}");
        var response = await page.GotoAsync($"{BaseUrl}/spikes/grid") ?? throw new InvalidOperationException("No response.");
        await WaitForSequenceAsync(page, seq => seq >= 1);
        await page.Locator("tbody tr").First.WaitForAsync();
        return response;
    }

    public static async Task<int> SequenceAsync(IPage page) =>
        int.Parse(await page.Locator("#grid-status").GetAttributeAsync("data-query-seq") ?? "0", CultureInfo.InvariantCulture);

    public static async Task WaitForSequenceAsync(IPage page, Func<int, bool> condition, int timeoutMs = 10_000)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            var status = page.Locator("#grid-status");
            if (await status.CountAsync() > 0
                && int.TryParse(await status.GetAttributeAsync("data-query-seq"), CultureInfo.InvariantCulture, out var seq)
                && condition(seq))
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"Grid query sequence did not reach the expected value within {timeoutMs} ms.");
    }
}
