using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Shouldly;
using Xunit.Abstractions;

namespace DataDictionary.E2E.Tests;

/// <summary>
/// NF-SCL-01 / AC-P0-12. Needs two app instances behind the spike proxy: run tests/run-scaleout.ps1, never plain dotnet test.
/// Phase 1 (ScaleOut) checks affinity, isolation and circuit stability; phase 2 (ScaleOutFailover) runs after the script stops
/// the instance that served the recorded session.
/// </summary>
public class ScaleOutTests(ITestOutputHelper output) : PageTest
{
    private static readonly string[] Users = ["reader", "steward", "approver", "admin"];
    private static readonly string[] Terms = ["Customer1", "Order2", "Product3", "Asset3"];

    private sealed record Session(IBrowserContext Context, IPage Page, string User, string Instance);

    [Fact]
    [Trait("Category", "ScaleOut")]
    public async Task NF_SCL_01_Users_stay_on_one_instance_and_never_see_each_others_state()
    {
        var sessions = await Task.WhenAll(Users.Select(OpenAsync));
        try
        {
            output.WriteLine("Instances: " + string.Join(", ", sessions.Select(s => $"{s.User}->{s.Instance}")));
            sessions.Select(s => s.Instance).Distinct().Count().ShouldBeGreaterThan(1, "load balancer should spread new users");

            await Task.WhenAll(sessions.Select((s, i) => SearchAsync(s.Page, Terms[i])));

            // Idle long enough for SignalR keep-alives to run, then use the same circuits again.
            await Task.Delay(15_000);

            for (var i = 0; i < sessions.Length; i++)
            {
                var session = sessions[i];
                (await session.Page.GetByLabel("Search object, field or label").InputValueAsync()).ShouldBe(Terms[i]);
                (await session.Page.Locator("tbody tr").First.InnerTextAsync()).ShouldContain(Terms[i], Case.Insensitive);
                (await session.Page.Locator("#components-reconnect-modal").IsVisibleAsync())
                    .ShouldBeFalse($"{session.User} circuit showed the reconnect dialog");

                await session.Page.Locator("span.column-header", new() { HasText = "Field" }).First.ClickAsync();
                var before = await GridPage.SequenceAsync(session.Page);
                await session.Page.GetByRole(AriaRole.Button, new() { Name = "Next page" }).ClickAsync();
                await GridPage.WaitForSequenceAsync(session.Page, seq => seq > before);

                var who = await session.Context.APIRequest.GetAsync($"{GridPage.BaseUrl}/whoami");
                (await who.JsonAsync())!.Value.GetProperty("userId").GetString().ShouldBe($"dev:{session.User}");
                who.Headers["x-instance-id"].ShouldBe(session.Instance, "affinity must hold for API calls too");

                var reload = await session.Page.ReloadAsync();
                reload!.Headers["x-instance-id"].ShouldBe(session.Instance, "reload must reach the same instance");
            }
        }
        finally
        {
            foreach (var session in sessions)
            {
                await session.Context.CloseAsync();
            }
        }
    }

    [Fact]
    [Trait("Category", "ScaleOut")]
    public async Task NF_SCL_01_Records_a_signed_in_session_for_the_failover_phase()
    {
        var session = await OpenAsync("reader");
        try
        {
            var directory = ArtifactsDirectory();
            await session.Context.StorageStateAsync(new() { Path = Path.Combine(directory, "scaleout-state.json") });
            await File.WriteAllTextAsync(Path.Combine(directory, "scaleout-instance.txt"), session.Instance);
            output.WriteLine($"Recorded session served by instance {session.Instance}.");
        }
        finally
        {
            await session.Context.CloseAsync();
        }
    }

    [Fact]
    [Trait("Category", "ScaleOutFailover")]
    public async Task NF_SCL_01_After_an_instance_stops_a_reload_lands_on_a_survivor_still_signed_in()
    {
        var dead = Environment.GetEnvironmentVariable("DEAD_INSTANCE");
        dead.ShouldNotBeNullOrWhiteSpace("DEAD_INSTANCE must name the stopped instance (set by run-scaleout.ps1)");

        await using var context = await Browser.NewContextAsync(new()
        {
            StorageStatePath = Path.Combine(ArtifactsDirectory(), "scaleout-state.json"),
        });
        var page = await context.NewPageAsync();

        var response = await page.GotoAsync($"{GridPage.BaseUrl}/spikes/grid");

        response!.Status.ShouldBe(200, "old cookies must still be accepted by the other instance (shared Data Protection keys)");
        response.Headers["x-instance-id"].ShouldNotBe(dead);
        await GridPage.WaitForSequenceAsync(page, seq => seq >= 1);
        await page.Locator("tbody tr").First.WaitForAsync();
        await SearchAsync(page, "Customer1");
        output.WriteLine($"Instance {dead} stopped; reload served by {response.Headers["x-instance-id"]}, still signed in and interactive.");
    }

    private async Task<Session> OpenAsync(string user)
    {
        var context = await Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(15_000);
        var response = await GridPage.OpenAsync(page, user);
        return new Session(context, page, user, response.Headers["x-instance-id"]);
    }

    private static async Task SearchAsync(IPage page, string term)
    {
        var before = await GridPage.SequenceAsync(page);
        await page.GetByLabel("Search object, field or label").FillAsync(term);
        await GridPage.WaitForSequenceAsync(page, seq => seq > before);
        await page.Locator("tbody tr").First.WaitForAsync();
    }

    private static string ArtifactsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DataDictionary.slnx")))
        {
            directory = directory.Parent;
        }

        return Directory.CreateDirectory(Path.Combine(
            directory?.FullName ?? throw new InvalidOperationException("Repository root not found."), "artifacts")).FullName;
    }
}
