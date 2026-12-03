using System.Security.Claims;
using DataDictionary.Application.Abstractions;
using Microsoft.AspNetCore.Components.Authorization;
using AppRoles = DataDictionary.Application.Security.Roles;

namespace DataDictionary.Web.Identity;

/// <summary>
/// Reads the caller. API requests and the first page render have an HTTP context; once a Blazor circuit is connected there
/// is none, so the circuit's authentication state is used instead. The only place that touches either.
/// </summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor, AuthenticationStateProvider authenticationState) : ICurrentUser
{
    private ClaimsPrincipal? Principal
    {
        get
        {
            if (accessor.HttpContext?.User is { Identity.IsAuthenticated: true } httpUser)
            {
                return httpUser;
            }

            try
            {
                var state = authenticationState.GetAuthenticationStateAsync();
                return state.IsCompletedSuccessfully ? state.Result.User : null;
            }
            catch (InvalidOperationException)
            {
                // Outside any request or component scope (startup seeding, background work): there is no caller.
                return null;
            }
        }
    }

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public string? UserId => Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    public string? DisplayName => Principal?.Identity?.Name;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(AppRoles.ClaimType).Select(c => c.Value).ToArray() ?? [];
}
