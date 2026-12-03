using System.Diagnostics;
using Microsoft.Playwright;

namespace DataDictionary.E2E.Tests;

internal static class Interactive
{
    /// <summary>
    /// Blazor Server pages render first and become interactive once the circuit connects; clicks before that do nothing.
    /// The menu button only responds when the circuit works, so toggling it and seeing the state change proves it is ready.
    /// (WaitForFunction cannot be used: the app's CSP forbids evaluating strings.)
    /// </summary>
    public static async Task WaitAsync(IPage page, int timeoutMs = 20_000)
    {
        var button = page.GetByLabel("Toggle navigation menu");
        await button.WaitForAsync();
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            var before = await button.GetAttributeAsync("aria-expanded");
            await button.ClickAsync();
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(100);
                if (await button.GetAttributeAsync("aria-expanded") != before)
                {
                    return;
                }
            }
        }

        throw new TimeoutException($"The page did not become interactive within {timeoutMs} ms.");
    }

    static Interactive()
    {
        // The tests run in parallel against one app and one database, so a save can take longer than Playwright's 5 s default wait.
        Assertions.SetDefaultExpectTimeout(20_000);
    }

    public static async Task GotoAsync(IPage page, string url)
    {
        await page.GotoAsync(url, new() { WaitUntil = WaitUntilState.NetworkIdle });
        await WaitAsync(page);
    }
}
