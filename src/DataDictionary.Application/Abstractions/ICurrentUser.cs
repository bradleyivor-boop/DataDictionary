namespace DataDictionary.Application.Abstractions;

/// <summary>The authenticated caller. Roles come only from Entra app roles (D-16, D-18).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    string? UserId { get; }
    string? DisplayName { get; }
    IReadOnlyCollection<string> Roles { get; }
}
