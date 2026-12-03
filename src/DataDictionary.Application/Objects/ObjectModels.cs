namespace DataDictionary.Application.Objects;

/// <summary>One row in the object list.</summary>
public sealed record ObjectSummary(
    Guid Id,
    string Name,
    string? DomainName,
    string ObjectType,
    string RevisionState,
    int RevisionNumber,
    string LifecycleStatus,
    int OwnerCount,
    bool IsDeleted,
    string? PlatformName = null,
    string? RowVersion = null);

public sealed class OwnerEntry
{
    public Guid Id { get; set; }

    /// <summary>Owner, Steward, Custodian or Stakeholder.</summary>
    public string Role { get; set; } = "Owner";

    /// <summary>User, Group or External.</summary>
    public string PrincipalType { get; set; } = "User";

    /// <summary>Entra object id for users and groups; empty for external people.</summary>
    public string? PrincipalId { get; set; }

    public string? DisplayName { get; set; }

    public string? Email { get; set; }
}

/// <summary>An object as the form edits it: header fields plus the content of the revision being shown.</summary>
public sealed class ObjectDetail
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public Guid? DomainId { get; set; }

    /// <summary>MasterData, Transactional or Canonical.</summary>
    public string ObjectType { get; set; } = "MasterData";

    public string? BusinessDefinition { get; set; }

    public string? SystemOfRecord { get; set; }

    public Guid? GoldenRecordPlatformId { get; set; }

    public Guid? RetentionScheduleId { get; set; }

    public int? ReviewFrequencyMonths { get; set; }

    public string? VersionLabel { get; set; }

    public string LifecycleStatus { get; set; } = "Active";

    public string RevisionState { get; set; } = "Draft";

    public int RevisionNumber { get; set; } = 1;

    /// <summary>True when the shown revision is a Draft of an Active object, so the form may be edited.</summary>
    public bool IsEditable { get; set; } = true;

    public bool CanDelete { get; set; }

    public string? RowVersion { get; set; }

    public string? DomainName { get; set; }

    public string? GoldenRecordPlatformName { get; set; }

    public string? RetentionScheduleName { get; set; }

    public int FieldCount { get; set; }

    public int PiiFieldCount { get; set; }

    public int SpecialCategoryFieldCount { get; set; }

    public List<OwnerEntry> Owners { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

public sealed class ObjectLookups
{
    public IReadOnlyList<Catalogues.LookupItem> Objects { get; init; } = [];

    public IReadOnlyList<Catalogues.LookupItem> Domains { get; init; } = [];

    public IReadOnlyList<Catalogues.LookupItem> Platforms { get; init; } = [];

    public IReadOnlyList<Catalogues.LookupItem> RetentionSchedules { get; init; } = [];
}

/// <summary>Which objects to list: all, or those using one reference-data entry.</summary>
public sealed record ObjectFilter(Guid? DomainId, Guid? RetentionScheduleId, Guid? GoldenRecordPlatformId)
{
    public static ObjectFilter None { get; } = new(null, null, null);
}
