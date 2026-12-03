namespace DataDictionary.Web.Identity;

/// <summary>
/// Local-development identity (no passwords, synthetic users). Configured only in appsettings.Development.json.
/// Never active in a Release build or outside the Development environment (R-SEC-04, D-15).
/// </summary>
public sealed class DevIdentityOptions
{
    public const string Section = "DevIdentity";

    public bool Enabled { get; init; }

    public List<DevUser> Users { get; } = [];
}

public sealed class DevUser
{
    public string Key { get; init; } = "";

    public string Name { get; init; } = "";

    public List<string> Roles { get; } = [];
}
