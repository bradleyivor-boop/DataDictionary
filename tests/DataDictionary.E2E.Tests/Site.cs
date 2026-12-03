namespace DataDictionary.E2E.Tests;

internal static class Site
{
    /// <summary>The running app's address; tests/run-e2e.ps1 sets E2E_BASE_URL.</summary>
    public static string BaseUrl { get; } = Environment.GetEnvironmentVariable("E2E_BASE_URL") ?? "https://localhost:7100";
}
