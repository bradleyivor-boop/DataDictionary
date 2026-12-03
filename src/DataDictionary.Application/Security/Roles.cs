namespace DataDictionary.Application.Security;

/// <summary>
/// Application role names, as they appear in the Entra app roles ("roles" claim) (ADR-0013).
/// Admin is platform administration only and cannot approve.
/// </summary>
public static class Roles
{
    public const string ClaimType = "roles";

    public const string Reader = "Reader";
    public const string Steward = "Steward";
    public const string Approver = "Approver";
    public const string Admin = "Admin";
    public const string Integration = "Integration";
}
