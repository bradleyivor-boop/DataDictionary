using System.Diagnostics;
using System.Globalization;
using System.Text;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Shouldly;
using Xunit.Abstractions;

namespace DataDictionary.E2E.Tests;

/// <summary>
/// AC-P0-11 grid spike: 100 000 synthetic rows, server-side paging/sort/filter in a MudBlazor grid.
/// Checks axe (NF-A11Y-01: zero serious/critical) and interaction latency (NF-PERF-01: p95 under 2 s, no errors).
/// Needs the app running in Development (dev identity): use tests/run-e2e.ps1. E2E_USERS sets concurrent users (default 10).
/// </summary>
public class GridSpikeTests(ITestOutputHelper output) : PageTest
{
    private const double P95LimitMs = 2000;
    private const int ActionsPerUser = 10;

    private static readonly string BaseUrl =
        Environment.GetEnvironmentVariable("E2E_BASE_URL") ?? "https://localhost:7100";

    [Fact]
    public async Task NF_A11Y_01_Grid_page_has_no_serious_or_critical_axe_violations()
    {
        await OpenGridAsync(Page);

        var results = await Page.RunAxe();

        var lines = results.Violations
            .Select(v => $"{v.Impact,-9} {v.Id}: {v.Help} ({v.Nodes.Length} nodes)")
            .ToList();
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        WriteReport("axe", $"{results.Violations.Length} violations in total.\n\n" + string.Join("\n", lines.Select(l => "- " + l)));

        results.Violations.Where(v => v.Impact is "serious" or "critical").ShouldBeEmpty(string.Join("\n", lines));
    }

    [Fact]
    public async Task NF_PERF_01_Grid_interactions_p95_is_under_2_seconds_for_concurrent_users()
    {
        var users = int.TryParse(Environment.GetEnvironmentVariable("E2E_USERS"), CultureInfo.InvariantCulture, out var n) ? n : 10;

        var runs = await Task.WhenAll(Enumerable.Range(0, users).Select(_ => RunUserAsync()));

        var latencies = runs.SelectMany(r => r.Latencies).Order().ToList();
        var errors = runs.Sum(r => r.Errors);
        var total = latencies.Count + errors;
        var p50 = Percentile(latencies, 0.50);
        var p95 = Percentile(latencies, 0.95);
        var max = latencies.Count == 0 ? double.NaN : latencies[^1];
        var initialLoads = runs.Select(r => r.InitialLoadMs).Order().ToList();

        var summary = string.Join(
            " ",
            FormattableString.Invariant(
                $"{users} concurrent users x {ActionsPerUser} actions (sort, search, next page): {total} actions, {errors} errors."),
            FormattableString.Invariant($"Action latency p50 {p50:F0} ms, p95 {p95:F0} ms, max {max:F0} ms."),
            FormattableString.Invariant(
                $"Initial page load median {Percentile(initialLoads, 0.5):F0} ms, max {initialLoads[^1]:F0} ms."),
            "Client and server share one machine, so figures include browser CPU on the same host.");
        output.WriteLine(summary);
        WriteReport("perf", summary + "\n\n" + string.Join("\n", runs.SelectMany(r => r.Failures).Select(f => "- " + f)));

        errors.ShouldBe(0, string.Join("\n", runs.SelectMany(r => r.Failures)));
        p95.ShouldBeLessThan(P95LimitMs);
    }

    private async Task<UserRun> RunUserAsync()
    {
        await using var context = await Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10_000);

        var load = Stopwatch.StartNew();
        await OpenGridAsync(page);
        load.Stop();

        var latencies = new List<double>();
        var failures = new List<string>();
        var actions = new (string Name, Func<Task> Run)[]
        {
            ("sort Field", () => page.Locator("span.column-header", new() { HasText = "Field" }).First.ClickAsync()),
            ("sort Field desc", () => page.Locator("span.column-header", new() { HasText = "Field" }).First.ClickAsync()),
            ("sort Object", () => page.Locator("span.column-header", new() { HasText = "Object" }).First.ClickAsync()),
            ("sort Status", () => page.Locator("span.column-header", new() { HasText = "Status" }).First.ClickAsync()),
            ("search Customer1", () => page.GetByLabel("Search object, field or label").FillAsync("Customer1")),
            ("search Order2", () => page.GetByLabel("Search object, field or label").FillAsync("Order2")),
            ("search clear", () => page.GetByLabel("Search object, field or label").FillAsync("")),
            ("next page", () => page.GetByRole(AriaRole.Button, new() { Name = "Next page" }).ClickAsync()),
            ("next page 2", () => page.GetByRole(AriaRole.Button, new() { Name = "Next page" }).ClickAsync()),
            ("next page 3", () => page.GetByRole(AriaRole.Button, new() { Name = "Next page" }).ClickAsync()),
        };

        foreach (var (name, run) in actions)
        {
            try
            {
                latencies.Add(await TimeActionAsync(page, run));
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                failures.Add($"{name}: {ex.Message.Split('\n')[0]}");
            }
        }

        return new UserRun(load.Elapsed.TotalMilliseconds, latencies, failures.Count, failures);
    }

    private static async Task OpenGridAsync(IPage page)
    {
        await page.GotoAsync($"{BaseUrl}/dev-login/reader");
        await page.GotoAsync($"{BaseUrl}/spikes/grid");
        await page.WaitForFunctionAsync("() => Number(document.querySelector('#grid-status')?.dataset.querySeq) >= 1");
        await page.Locator("tbody tr").First.WaitForAsync();
    }

    private static async Task<double> TimeActionAsync(IPage page, Func<Task> action)
    {
        var before = int.Parse(
            await page.Locator("#grid-status").GetAttributeAsync("data-query-seq") ?? "0", CultureInfo.InvariantCulture);
        var watch = Stopwatch.StartNew();
        await action();
        await page.WaitForFunctionAsync(
            "before => Number(document.querySelector('#grid-status').dataset.querySeq) > before", before);
        watch.Stop();
        return watch.Elapsed.TotalMilliseconds;
    }

    private static double Percentile(List<double> sorted, double p) =>
        sorted.Count == 0 ? double.NaN : sorted[Math.Max(0, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private static void WriteReport(string name, string body)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DataDictionary.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            return;
        }

        var artifacts = Directory.CreateDirectory(Path.Combine(directory.FullName, "artifacts"));
        File.WriteAllText(Path.Combine(artifacts.FullName, $"grid-spike-{name}.md"), body, new UTF8Encoding(false));
    }

    private sealed record UserRun(double InitialLoadMs, List<double> Latencies, int Errors, List<string> Failures);
}
