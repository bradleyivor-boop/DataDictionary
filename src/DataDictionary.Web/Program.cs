using DataDictionary.Application.Abstractions;
using DataDictionary.Infrastructure;
using DataDictionary.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using AuthenticationSchemeOptions = Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions;

var builder = WebApplication.CreateBuilder(args);

var devIdentity = builder.Configuration.GetSection(DevIdentityOptions.Section).Get<DevIdentityOptions>()
    ?? new DevIdentityOptions();
DevIdentityGuard.EnsureAllowed(devIdentity.Enabled, builder.Environment.IsDevelopment(), DevIdentityGuard.IsDebugBuild);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddHealthChecks();

// Deny by default (R-SEC-01): every route needs an authenticated caller unless it opts out with AllowAnonymous.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

if (!DevIdentityRegistration.AddIfEnabled(builder.Services, devIdentity))
{
    // Entra sign-in is added in P2; until then nobody can authenticate.
    builder.Services.AddAuthentication(NoIdentityAuthenticationHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, NoIdentityAuthenticationHandler>(NoIdentityAuthenticationHandler.SchemeName, null);
}

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
DevIdentityRegistration.MapIfEnabled(app, devIdentity);

app.Run();

// Exposed for integration tests (WebApplicationFactory).
public partial class Program;
