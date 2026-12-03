using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataDictionary.Web.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace DataDictionary.Integration.Tests;

public class DevIdentityTests
{
    private static WebApplicationFactory<Program> Factory(string environment, bool? devIdentityEnabled = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("Database:MigrateAndSeedOnStart", "false");
            if (devIdentityEnabled is { } enabled)
            {
                builder.UseSetting("DevIdentity:Enabled", enabled ? "true" : "false");
            }
        });

    [Theory]
    [InlineData(true, true, true, false)]   // Debug build, Development, enabled: allowed
    [InlineData(false, true, true, true)]   // Release build, enabled: refused
    [InlineData(true, false, true, true)]   // Debug build but not Development, enabled: refused
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, false)] // disabled is always fine
    [InlineData(true, true, false, false)]
    public void IT_SEC_04_Guard_refuses_dev_identity_outside_Debug_Development(
        bool debugBuild, bool development, bool enabled, bool expectRefused)
    {
        var call = () => DevIdentityGuard.EnsureAllowed(enabled, development, debugBuild);

        if (expectRefused)
        {
            call.ShouldThrow<InvalidOperationException>();
        }
        else
        {
            call.ShouldNotThrow();
        }
    }

    [Fact]
    public void IT_SEC_04_Host_refuses_to_start_in_Production_with_dev_identity_enabled()
    {
        using var factory = Factory("Production", devIdentityEnabled: true);

        var start = () => factory.CreateClient();

        start.ShouldThrow<InvalidOperationException>().Message.ShouldContain("dev identity");
    }

#if !DEBUG
    [Fact]
    public void IT_SEC_04_Release_build_contains_no_dev_sign_in_code()
    {
        typeof(Program).Assembly.GetType("DataDictionary.Web.Identity.DevIdentityEndpoints").ShouldBeNull();
    }
#endif

    [Fact]
    public async Task R_SEC_01_Health_is_anonymous_and_everything_else_is_denied_by_default()
    {
        using var factory = Factory("Production");
        using var client = factory.CreateClient();

        (await client.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/whoami")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/does-not-exist")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

#if DEBUG
    [Fact]
    public async Task Dev_identity_unauthenticated_request_gets_401()
    {
        using var factory = Factory("Development");
        using var client = factory.CreateClient();

        (await client.GetAsync("/whoami")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("reader", new[] { "Reader" })]
    [InlineData("approver", new[] { "Approver" })]
    [InlineData("admin", new[] { "Admin" })]
    [InlineData("steward-approver", new[] { "Steward", "Approver" })]
    [InlineData("norole", new string[0])]
    public async Task Dev_identity_signs_in_with_the_configured_roles(string key, string[] expectedRoles)
    {
        using var factory = Factory("Development");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/dev-login/{key}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("userId").GetString().ShouldBe($"dev:{key}");
        body.GetProperty("roles").EnumerateArray().Select(e => e.GetString()).ShouldBe(expectedRoles, ignoreOrder: true);
    }

    [Fact]
    public async Task Dev_identity_unknown_user_is_404_and_sign_out_ends_the_session()
    {
        using var factory = Factory("Development");
        using var client = factory.CreateClient();

        (await client.GetAsync("/dev-login/nobody")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await client.GetAsync("/dev-login/reader")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await client.GetAsync("/dev-logout");
        (await client.GetAsync("/whoami")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
#endif
}
