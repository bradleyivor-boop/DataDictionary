using DataDictionary.Application.Catalogues;

namespace DataDictionary.Application.Items;

public sealed record ItemSummary(
    Guid Id,
    Guid ObjectId,
    string ObjectName,
    string FieldName,
    string? FieldLabel,
    string? DataTypeName,
    string? ClassificationName,
    string Requirement,
    bool ContainsPii,
    bool IsSpecialCategory,
    bool IsCriticalDataElement,
    string RevisionState,
    string LifecycleStatus,
    bool IsDeleted,
    string? PlatformName = null,
    string? RowVersion = null);

/// <summary>One finding from the rules, with the field it belongs to so the form can show it beside that field (AC-P1-06).</summary>
public sealed record ItemIssue(string RuleId, string Field, string Message, bool IsWarning);

public sealed record ItemVisibility(
    bool ShowLength,
    bool ShowPrecisionScale,
    bool ShowNumericSettings,
    bool ShowPiiDetails,
    bool ShowMaskingRule,
    bool ShowSpecialCategoryApproval,
    bool ShowExternalIdUnique,
    bool NullableIsFixed,
    bool MinOccursIsFixed);

/// <summary>An item as the form edits it. Enumerations travel as their names; ids are catalogue ids.</summary>
public sealed class ItemDetail
{
    public Guid Id { get; set; }

    public Guid ObjectId { get; set; }

    public string? ObjectName { get; set; }

    public string FieldName { get; set; } = "";

    public string? FieldLabel { get; set; }

    public string? CanonicalName { get; set; }

    public Guid? GlossaryTermId { get; set; }

    public string? FieldDescription { get; set; }

    public string? ObjectTabOrSection { get; set; }

    public Guid? DataTypeId { get; set; }

    public string? UnmappedTypeText { get; set; }

    public string? IsoDefinitionFieldType { get; set; }

    public int? FieldLength { get; set; }

    public int? Precision { get; set; }

    public int? DecimalSpaces { get; set; }

    public string? MinValue { get; set; }

    public string? MaxValue { get; set; }

    public string? UnitOfMeasure { get; set; }

    public string? DefaultFormatting { get; set; }

    public string? DefaultValue { get; set; }

    public string? CalculationOrFormula { get; set; }

    /// <summary>Optional, Mandatory or Suppressed.</summary>
    public string Requirement { get; set; } = "Optional";

    public bool IsNullable { get; set; } = true;

    public bool IsUnique { get; set; }

    public bool IsKey { get; set; }

    public bool IsCriticalDataElement { get; set; }

    public string? Pattern { get; set; }

    /// <summary>Ecma, DotNet, Sql or Other.</summary>
    public string PatternDialect { get; set; } = "Ecma";

    public string? ExampleValue { get; set; }

    public string? ApplicationHelpDescription { get; set; }

    public string? BusinessPurpose { get; set; }

    public string? DataDependency { get; set; }

    public bool ExternalIdentifier { get; set; }

    public bool ExternalIdUnique { get; set; }

    public int MinOccurs { get; set; }

    public int? MaxOccurs { get; set; } = 1;

    public Guid? ClassificationId { get; set; }

    /// <summary>None, Masked, Tokenised, Encrypted or Hashed.</summary>
    public string ProtectionTreatment { get; set; } = "None";

    public bool ContainsPii { get; set; }

    public string PiiCategory { get; set; } = "None";

    public string SpecialCategory { get; set; } = "None";

    public string? SpecialCategoryApprovalRef { get; set; }

    public string? MaskingRule { get; set; }

    public Guid? RetentionScheduleId { get; set; }

    public int? ReviewFrequencyMonths { get; set; }

    public Guid? PlatformId { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public string? VersionLabel { get; set; }

    public DateOnly? LastReviewedOn { get; set; }

    public string LifecycleStatus { get; set; } = "Active";

    public string RevisionState { get; set; } = "Draft";

    public int RevisionNumber { get; set; } = 1;

    public bool IsEditable { get; set; } = true;

    public bool CanDelete { get; set; }

    public string? RowVersion { get; set; }

    /// <summary>Findings from the rules for the content shown; filled by the store, ignored on input.</summary>
    public List<ItemIssue> Issues { get; set; } = [];

    /// <summary>What stops the item being proposed or approved yet; filled by the store, ignored on input.</summary>
    public List<string> ApprovalBlockers { get; set; } = [];

    public ItemVisibility? Visibility { get; set; }

    /// <summary>Names of the reference-data entries this field points at, for display and links.</summary>
    public string? DataTypeName { get; set; }

    public string? ClassificationName { get; set; }

    public string? RetentionScheduleName { get; set; }

    public string? GlossaryTermName { get; set; }

    public string? PlatformName { get; set; }
}

public sealed record DataTypeOption(Guid Id, string Name, string? PlatformName, string LogicalType, bool HasLength, bool HasPrecisionScale, Guid? PlatformId = null);

public sealed class ItemLookups
{
    public IReadOnlyList<LookupItem> Objects { get; init; } = [];

    public IReadOnlyList<DataTypeOption> DataTypes { get; init; } = [];

    public IReadOnlyList<LookupItem> ClassificationLevels { get; init; } = [];

    public IReadOnlyList<LookupItem> RetentionSchedules { get; init; } = [];

    public IReadOnlyList<LookupItem> GlossaryTerms { get; init; } = [];

    public IReadOnlyList<LookupItem> Platforms { get; init; } = [];
}

/// <summary>Which fields to list: all, or those of one object, or those using one reference-data entry.</summary>
public sealed record ItemQuery(Guid? ObjectId, PagedQuery Paging)
{
    public Guid? DataTypeId { get; init; }

    public Guid? ClassificationId { get; init; }

    public Guid? GlossaryTermId { get; init; }

    public Guid? RetentionScheduleId { get; init; }

    public Guid? PlatformId { get; init; }
}
