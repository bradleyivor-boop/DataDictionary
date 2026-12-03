using Microsoft.Playwright.Xunit;
using Shouldly;

namespace DataDictionary.E2E.Tests;

/// <summary>
/// E2E-00 harness smoke test. The app must already be running; tests/run-e2e.ps1 starts it.
/// Replaced by login-and-home once the UI and dev identity exist.
/// </summary>
public class SmokeTests : PageTest
{
    private static readonly string BaseUrl =
        Environment.GetEnvironmentVariable("E2E_BASE_URL") ?? "https://localhost:7100";

    [Fact]
    public async Task E2E_00_Health_endpoint_responds_healthy()
    {
        var response = await Page.GotoAsync($"{BaseUrl}/health");

        response.ShouldNotBeNull();
        response.Status.ShouldBe(200);
        (await Page.InnerTextAsync("body")).ShouldBe("Healthy");
    }
}
