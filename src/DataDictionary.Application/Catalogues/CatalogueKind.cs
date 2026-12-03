using DataDictionary.Application.Security;

namespace DataDictionary.Application.Catalogues;

public enum CatalogueKind
{
    Platform,
    Domain,
    DataType,
    Classification,
    Retention,
    Glossary,
}

/// <summary>Display and permission facts for each catalogue (plan.md section 4.2).</summary>
public static class CatalogueKinds
{
    private static readonly string[] ReadRoles = [Roles.Reader, Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] AdminOnly = [Roles.Admin];
    private static readonly string[] AdminAndSteward = [Roles.Admin, Roles.Steward];

    public static string Slug(CatalogueKind kind) => kind switch
    {
        CatalogueKind.Platform => "platforms",
        CatalogueKind.Domain => "domains",
        CatalogueKind.DataType => "data-types",
        CatalogueKind.Classification => "classification-levels",
        CatalogueKind.Retention => "retention-schedules",
        CatalogueKind.Glossary => "glossary",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Title(CatalogueKind kind) => kind switch
    {
        CatalogueKind.Platform => "Platforms",
        CatalogueKind.Domain => "Data domains",
        CatalogueKind.DataType => "Data types",
        CatalogueKind.Classification => "Classification levels",
        CatalogueKind.Retention => "Retention schedules",
        CatalogueKind.Glossary => "Glossary terms",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParse(string? slug, out CatalogueKind kind)
    {
        foreach (var candidate in Enum.GetValues<CatalogueKind>())
        {
            if (string.Equals(Slug(candidate), slug, StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    public static bool CanRead(CatalogueKind kind, IEnumerable<string> roles) => roles.Any(r => ReadRoles.Contains(r));

    /// <summary>Admin maintains every catalogue; Stewards maintain domains and glossary (domain scoping arrives with R-SEC-09).</summary>
    public static bool CanWrite(CatalogueKind kind, IEnumerable<string> roles)
    {
        var allowed = kind is CatalogueKind.Domain or CatalogueKind.Glossary ? AdminAndSteward : AdminOnly;
        return roles.Any(r => allowed.Contains(r));
    }

    /// <summary>R-CAT-01: classification and retention changes also need a Security or Privacy approval reference.</summary>
    public static bool NeedsApprovalReference(CatalogueKind kind) => kind is CatalogueKind.Classification or CatalogueKind.Retention;

    /// <summary>Glossary and platform edits have no change note (R-CAT-01 lists data types, classification, retention and domains).</summary>
    public static bool NeedsChangeNote(CatalogueKind kind) => kind is not (CatalogueKind.Platform or CatalogueKind.Glossary);
}
