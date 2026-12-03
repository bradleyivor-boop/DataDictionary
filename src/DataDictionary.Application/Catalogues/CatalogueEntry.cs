namespace DataDictionary.Application.Catalogues;

/// <summary>
/// One catalogue row as the UI and API see it. A single shape serves all six catalogues; <see cref="CatalogueKinds"/> and the
/// form decide which fields apply to which kind. RowVersion is the concurrency token (base64) and must be sent back unchanged.
/// </summary>
public sealed class CatalogueEntry
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    public string? RowVersion { get; set; }

    /// <summary>Domain: parent domain. DataType: owning platform (null = logical type).</summary>
    public Guid? ParentId { get; set; }

    public string? ParentName { get; set; }

    /// <summary>DataType: String, Integer, Decimal, Boolean, Date, DateTime, Binary or Other.</summary>
    public string? LogicalType { get; set; }

    public bool HasLength { get; set; }

    public bool HasPrecisionScale { get; set; }

    public int Rank { get; set; }

    public int? RetentionPeriodDays { get; set; }

    public string? TriggerEvent { get; set; }

    /// <summary>Retention: Delete, Anonymise, Archive or Review.</summary>
    public string? DisposalAction { get; set; }

    public string? LegalBasis { get; set; }

    public string? Synonyms { get; set; }

    /// <summary>Required for data types, domains, classification and retention (R-CAT-01); not stored on the row.</summary>
    public string? ChangeNote { get; set; }

    public string? ApprovalReference { get; set; }

    /// <summary>How many objects use this entry (shown on the list with a link); filled for lists and single reads.</summary>
    public int UsedByObjects { get; set; }

    /// <summary>How many fields use this entry.</summary>
    public int UsedByFields { get; set; }
}

public sealed record LookupItem(Guid Id, string Name);

public sealed record PagedQuery(string? Search, string? SortBy, bool Descending, int Skip, int Take)
{
    public const int MaxTake = 200;

    public int SafeTake => Math.Clamp(Take, 1, MaxTake);

    public int SafeSkip => Math.Max(Skip, 0);
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total);
