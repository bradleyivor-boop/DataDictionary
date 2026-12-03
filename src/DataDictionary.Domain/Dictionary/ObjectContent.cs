namespace DataDictionary.Domain.Dictionary;

/// <summary>A catalogue entry the caller has already looked up: its id and whether it is still active (R-OBJ-03, R-ITEM-20).</summary>
public readonly record struct CatalogueRef(Guid Id, bool IsActive);

/// <summary>The versioned content of an object revision (plan.md section 3.2).</summary>
public sealed record ObjectContent(
    ObjectType ObjectType,
    string? BusinessDefinition,
    string? SystemOfRecord,
    Guid? GoldenRecordPlatformId,
    CatalogueRef? RetentionSchedule,
    int? ReviewFrequencyMonths,
    string? VersionLabel);
