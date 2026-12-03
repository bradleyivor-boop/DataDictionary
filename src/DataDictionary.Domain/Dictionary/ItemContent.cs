namespace DataDictionary.Domain.Dictionary;

/// <summary>
/// The versioned content of a dictionary item revision (plan.md section 3.2). The defaults are the "new item" defaults of
/// R-ITEM-04. Reference lists are added with P4.
/// </summary>
public sealed record ItemContent
{
    public string? FieldLabel { get; init; }

    public string? CanonicalName { get; init; }

    public Guid? GlossaryTermId { get; init; }

    public string? FieldDescription { get; init; }

    public string? ObjectTabOrSection { get; init; }

    public Guid? DataTypeId { get; init; }

    public string? UnmappedTypeText { get; init; }

    public string? IsoDefinitionFieldType { get; init; }

    public int? FieldLength { get; init; }

    public int? Precision { get; init; }

    public int? DecimalSpaces { get; init; }

    public string? MinValue { get; init; }

    public string? MaxValue { get; init; }

    public string? UnitOfMeasure { get; init; }

    public string? DefaultFormatting { get; init; }

    public string? DefaultValue { get; init; }

    public string? CalculationOrFormula { get; init; }

    public Requirement Requirement { get; init; } = Requirement.Optional;

    public bool IsNullable { get; init; } = true;

    public bool IsUnique { get; init; }

    public bool IsKey { get; init; }

    public bool IsCriticalDataElement { get; init; }

    public string? Pattern { get; init; }

    public PatternDialect PatternDialect { get; init; } = PatternDialect.Ecma;

    public string? ExampleValue { get; init; }

    public string? ApplicationHelpDescription { get; init; }

    public string? BusinessPurpose { get; init; }

    public string? DataDependency { get; init; }

    public bool ExternalIdentifier { get; init; }

    public bool ExternalIdUnique { get; init; }

    public int MinOccurs { get; init; }

    public int? MaxOccurs { get; init; } = 1;

    public Guid? ClassificationId { get; init; }

    public ProtectionTreatment ProtectionTreatment { get; init; } = ProtectionTreatment.None;

    public bool ContainsPii { get; init; }

    public PiiCategory PiiCategory { get; init; } = PiiCategory.None;

    public SpecialCategory SpecialCategory { get; init; } = SpecialCategory.None;

    public string? SpecialCategoryApprovalRef { get; init; }

    public string? MaskingRule { get; init; }

    public Guid? RetentionScheduleId { get; init; }

    public int? ReviewFrequencyMonths { get; init; }

    /// <summary>The platform this field lives on (R-ITEM-21); optional.</summary>
    public Guid? PlatformId { get; init; }

    public DateOnly? EffectiveFrom { get; init; }

    public string? VersionLabel { get; init; }
}

/// <summary>A data type the caller has already looked up (R-ITEM-13): what it allows, never inferred from its name.</summary>
public readonly record struct DataTypeRef(Guid Id, string Name, bool IsActive, bool HasLength, bool HasPrecisionScale, bool IsNumeric, Guid? PlatformId = null);

/// <summary>Everything the rules need to know about the catalogue entries an item points at, plus today's date.</summary>
public sealed record ItemContext(
    DataTypeRef? DataType,
    CatalogueRef? Classification,
    CatalogueRef? Retention,
    CatalogueRef? GlossaryTerm,
    DateOnly Today)
{
    /// <summary>The field's platform, when it has one (R-ITEM-21).</summary>
    public CatalogueRef? Platform { get; init; }
}

/// <summary>One finding from the item rules: shown beside the field with its rule ID (AC-P1-06).</summary>
public sealed record RuleIssue(string RuleId, string Field, string Message, bool IsWarning = false);

public sealed record ItemEvaluation(ItemContent Content, IReadOnlyList<RuleIssue> Issues)
{
    public IEnumerable<RuleIssue> Errors => Issues.Where(i => !i.IsWarning);

    public IEnumerable<RuleIssue> Warnings => Issues.Where(i => i.IsWarning);
}

/// <summary>Which form fields apply, from the same rules the server enforces (R-ITEM-13, 10, 18, 09).</summary>
public sealed record FieldVisibility(
    bool ShowLength,
    bool ShowPrecisionScale,
    bool ShowNumericSettings,
    bool ShowPiiDetails,
    bool ShowMaskingRule,
    bool ShowSpecialCategoryApproval,
    bool ShowExternalIdUnique,
    bool NullableIsFixed,
    bool MinOccursIsFixed);
