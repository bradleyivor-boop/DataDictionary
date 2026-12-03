using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Infrastructure.Persistence;
using DataDictionary.Web.Api;
using DataDictionary.Infrastructure;
using DataDictionary.Web.Components;
using DataDictionary.Web.Identity;
using DataDictionary.Web.Security;
using DataDictionary.Web.Spikes;
using MudBlazor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using AuthenticationSchemeOptions = Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions;

var builder = WebApplication.CreateBuilder(args);

var devIdentity = builder.Configuration.GetSection(DevIdentityOptions.Section).Get<DevIdentityOptions>()
    ?? new DevIdentityOptions();
DevIdentityGuard.EnsureAllowed(devIdentity.Enabled, builder.Environment.IsDevelopment(), DevIdentityGuard.IsDebugBuild);

// Two or more instances must share Data Protection keys, or one instance cannot read another's cookies and antiforgery tokens.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("DataDictionary");
var keyDirectory = builder.Configuration["DataProtection:KeyDirectory"];
if (!string.IsNullOrWhiteSpace(keyDirectory))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddHealthChecks();

// A missing connection string only fails when the database is first used; /health and the deny-by-default checks still work.
var connectionString = builder.Configuration.GetConnectionString("DataDictionary") ?? "";
builder.Services.AddPersistence(connectionString);
builder.Services.AddScoped<ICatalogueStore, CatalogueStore>();
builder.Services.AddScoped<CatalogueService>();
builder.Services.AddScoped<IObjectStore, ObjectStore>();
builder.Services.AddScoped<ObjectService>();
builder.Services.AddScoped<ICompositionStore, CompositionStore>();
builder.Services.AddScoped<CompositionService>();
builder.Services.AddScoped<IItemStore, ItemStore>();
builder.Services.AddScoped<ItemService>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSingleton<SyntheticItemSource>(); // grid spike only (AC-P0-11); removed after ADR-0018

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

// Local development only: bring the dev database up to date and add the synthetic placeholder catalogues.
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:MigrateAndSeedOnStart"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<DataDictionaryDbContext>();
    await db.Database.MigrateAsync();
    await CatalogueSeeder.SeedAsync(db);
}

app.UseSecurityHeaders();

// Scale-out spike only (AC-P0-12): lets tests see which instance answered. Removed after the ADR is accepted.
var instanceId = app.Configuration["Instance:Id"];
if (!string.IsNullOrWhiteSpace(instanceId))
{
    app.Use((context, next) =>
    {
        context.Response.Headers["X-Instance-Id"] = instanceId;
        return next(context);
    });
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
DevIdentityRegistration.MapIfEnabled(app, devIdentity);
app.MapCatalogueApi();
app.MapObjectApi();
app.MapItemApi();

app.Run();

// Exposed for integration tests (WebApplicationFactory).
public partial class Program;
