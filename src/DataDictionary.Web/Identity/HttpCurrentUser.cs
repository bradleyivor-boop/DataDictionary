using System.Security.Claims;
using DataDictionary.Application.Abstractions;
using AppRoles = DataDictionary.Application.Security.Roles;

namespace DataDictionary.Web.Identity;

/// <summary>Reads the caller from the request principal. The only place that touches the HTTP context.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public string? UserId => Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    public string? DisplayName => Principal?.Identity?.Name;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(AppRoles.ClaimType).Select(c => c.Value).ToArray() ?? [];
}
