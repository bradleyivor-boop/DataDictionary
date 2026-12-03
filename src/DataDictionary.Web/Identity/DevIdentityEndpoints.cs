#if DEBUG
using System.Net;
using System.Security.Claims;
using System.Text;
using DataDictionary.Application.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using AppRoles = DataDictionary.Application.Security.Roles;

namespace DataDictionary.Web.Identity;

/// <summary>Debug-only sign-in for local development. Compiled out of Release builds (D-15).</summary>
internal static class DevIdentityEndpoints
{
    public const string SchemeName = "DevIdentity";

    public static void AddAuthentication(IServiceCollection services)
    {
        services.AddAuthentication(SchemeName)
            .AddCookie(SchemeName, cookie =>
            {
                cookie.Cookie.Name = "DataDictionary.Dev";
                cookie.Cookie.HttpOnly = true;
                cookie.Cookie.SameSite = SameSiteMode.Lax;
                cookie.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                cookie.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });
    }

    public static void Map(WebApplication app, DevIdentityOptions options)
    {
        app.MapGet("/dev-login", () =>
        {
            var page = new StringBuilder("<!doctype html><title>Dev sign-in</title><h1>Dev sign-in (synthetic users)</h1><ul>");
            foreach (var user in options.Users)
            {
                var roles = user.Roles.Count == 0 ? "no role" : string.Join(", ", user.Roles);
                page.Append("<li><a href=\"/dev-login/").Append(WebUtility.HtmlEncode(user.Key)).Append("?returnUrl=%2Fcatalogues\">")
                    .Append(WebUtility.HtmlEncode(user.Name)).Append("</a> (")
                    .Append(WebUtility.HtmlEncode(roles)).Append(")</li>");
            }

            page.Append("</ul>");
            return Results.Content(page.ToString(), "text/html");
        }).AllowAnonymous();

        app.MapGet("/dev-login/{key}", async (string key, string? returnUrl, HttpContext context) =>
        {
            var user = options.Users.FirstOrDefault(u => string.Equals(u.Key, key, StringComparison.OrdinalIgnoreCase));
            if (user is null)
            {
                return Results.NotFound();
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, $"dev:{user.Key}"),
                new(ClaimTypes.Name, user.Name),
            };
            claims.AddRange(user.Roles.Select(role => new Claim(AppRoles.ClaimType, role)));

            var identity = new ClaimsIdentity(claims, SchemeName, ClaimTypes.Name, AppRoles.ClaimType);
            await context.SignInAsync(SchemeName, new ClaimsPrincipal(identity));
            // Only local paths, so the sign-in cannot be used as an open redirect.
            var local = returnUrl is { Length: > 0 } && returnUrl[0] == '/' && !returnUrl.StartsWith("//", StringComparison.Ordinal)
                && !returnUrl.StartsWith("/\\", StringComparison.Ordinal);
            return Results.Redirect(local ? returnUrl! : "/whoami");
        }).AllowAnonymous();

        app.MapGet("/dev-logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(SchemeName);
            return Results.Redirect("/dev-login");
        }).AllowAnonymous();

        // Any authenticated caller, including one with no role (R-SEC-02: authenticated but no access to content).
        app.MapGet("/whoami", (ICurrentUser user) =>
            Results.Ok(new { user.UserId, user.DisplayName, user.Roles }));
    }
}
#endif
