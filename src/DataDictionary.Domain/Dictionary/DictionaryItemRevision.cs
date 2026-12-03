using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>One version of an item's content. Only a Draft revision is ever edited (R-LIFE-07, R-ITEM-17).</summary>
public class DictionaryItemRevision : Entity
{
    private DictionaryItemRevision()
    {
    }

    internal DictionaryItemRevision(int revisionNumber, ItemEvaluation evaluation)
    {
        RevisionNumber = revisionNumber;
        Apply(evaluation);
    }

    public Guid ItemId { get; private set; }

    public int RevisionNumber { get; private set; }

    public RevisionState State { get; private set; } = RevisionState.Draft;

    public string? ChangeSummary { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTime? ApprovedUtc { get; private set; }

    public DateTime? SupersededUtc { get; private set; }

    public string? FieldLabel { get; private set; }

    public string? CanonicalName { get; private set; }

    public Guid? GlossaryTermId { get; private set; }

    public string? FieldDescription { get; private set; }

    public string? ObjectTabOrSection { get; private set; }

    public Guid? DataTypeId { get; private set; }

    public string? UnmappedTypeText { get; private set; }

    public string? IsoDefinitionFieldType { get; private set; }

    public int? FieldLength { get; private set; }

    public int? Precision { get; private set; }

    public int? DecimalSpaces { get; private set; }

    public string? MinValue { get; private set; }

    public string? MaxValue { get; private set; }

    public string? UnitOfMeasure { get; private set; }

    public string? DefaultFormatting { get; private set; }

    public string? DefaultValue { get; private set; }

    public string? CalculationOrFormula { get; private set; }

    public Requirement Requirement { get; private set; }

    public bool IsNullable { get; private set; } = true;

    public bool IsUnique { get; private set; }

    public bool IsKey { get; private set; }

    public bool IsCriticalDataElement { get; private set; }

    public string? Pattern { get; private set; }

    public PatternDialect PatternDialect { get; private set; }

    public string? ExampleValue { get; private set; }

    public string? ApplicationHelpDescription { get; private set; }

    public string? BusinessPurpose { get; private set; }

    public string? DataDependency { get; private set; }

    public bool ExternalIdentifier { get; private set; }

    public bool ExternalIdUnique { get; private set; }

    public int MinOccurs { get; private set; }

    public int? MaxOccurs { get; private set; }

    public Guid? ClassificationId { get; private set; }

    public ProtectionTreatment ProtectionTreatment { get; private set; }

    public bool ContainsPii { get; private set; }

    public PiiCategory PiiCategory { get; private set; }

    public SpecialCategory SpecialCategory { get; private set; }

    public string? SpecialCategoryApprovalRef { get; private set; }

    public string? MaskingRule { get; private set; }

    public Guid? RetentionScheduleId { get; private set; }

    public int? ReviewFrequencyMonths { get; private set; }

    public Guid? PlatformId { get; private set; }

    public DateOnly? EffectiveFrom { get; private set; }

    public string? VersionLabel { get; private set; }

    /// <summary>R-ITEM-18: items with special-category data are highlighted in lists and reports.</summary>
    public bool IsSpecialCategory => SpecialCategory != SpecialCategory.None;

    /// <summary>The content as the rules see it, for re-evaluation and the edit form.</summary>
    public ItemContent ToContent() => new()
    {
        FieldLabel = FieldLabel, CanonicalName = CanonicalName, GlossaryTermId = GlossaryTermId, FieldDescription = FieldDescription,
        ObjectTabOrSection = ObjectTabOrSection, DataTypeId = DataTypeId, UnmappedTypeText = UnmappedTypeText,
        IsoDefinitionFieldType = IsoDefinitionFieldType, FieldLength = FieldLength, Precision = Precision, DecimalSpaces = DecimalSpaces,
        MinValue = MinValue, MaxValue = MaxValue, UnitOfMeasure = UnitOfMeasure, DefaultFormatting = DefaultFormatting,
        DefaultValue = DefaultValue, CalculationOrFormula = CalculationOrFormula, Requirement = Requirement, IsNullable = IsNullable,
        IsUnique = IsUnique, IsKey = IsKey, IsCriticalDataElement = IsCriticalDataElement, Pattern = Pattern, PatternDialect = PatternDialect,
        ExampleValue = ExampleValue, ApplicationHelpDescription = ApplicationHelpDescription, BusinessPurpose = BusinessPurpose,
        DataDependency = DataDependency, ExternalIdentifier = ExternalIdentifier, ExternalIdUnique = ExternalIdUnique,
        MinOccurs = MinOccurs, MaxOccurs = MaxOccurs, ClassificationId = ClassificationId, ProtectionTreatment = ProtectionTreatment,
        ContainsPii = ContainsPii, PiiCategory = PiiCategory, SpecialCategory = SpecialCategory,
        SpecialCategoryApprovalRef = SpecialCategoryApprovalRef, MaskingRule = MaskingRule, RetentionScheduleId = RetentionScheduleId,
        ReviewFrequencyMonths = ReviewFrequencyMonths, PlatformId = PlatformId, EffectiveFrom = EffectiveFrom, VersionLabel = VersionLabel,
    };

    /// <summary>R-ITEM-19: a classification is required before a revision can be proposed.</summary>
    public void EnsureCanPropose()
    {
        if (ClassificationId is null)
        {
            throw new RuleViolationException("R-ITEM-19", "A classification level is required before the item can be proposed.");
        }
    }

    /// <summary>R-ITEM-13 and R-ITEM-18: an unmapped type, or special-category data without a Privacy reference, blocks approval.</summary>
    public void EnsureCanApprove()
    {
        if (DataTypeId is null)
        {
            throw new RuleViolationException("R-ITEM-13", "The data type is unmapped; map it to the catalogue before approval.");
        }

        if (IsSpecialCategory && string.IsNullOrWhiteSpace(SpecialCategoryApprovalRef))
        {
            throw new RuleViolationException("R-ITEM-18", "Special-category data needs a Privacy approval reference before approval.");
        }
    }

    /// <summary>Everything that currently blocks approval, for the form to list.</summary>
    public IReadOnlyList<string> ApprovalBlockers()
    {
        var blockers = new List<string>();
        foreach (var check in new Action[] { EnsureCanPropose, EnsureCanApprove })
        {
            try
            {
                check();
            }
            catch (RuleViolationException ex)
            {
                blockers.Add(ex.Message);
            }
        }

        return blockers;
    }

    internal void Apply(ItemEvaluation evaluation)
    {
        if (evaluation.Errors.FirstOrDefault() is { } first)
        {
            throw new RuleViolationException(first.RuleId, first.Message);
        }

        var c = evaluation.Content;
        FieldLabel = c.FieldLabel;
        CanonicalName = c.CanonicalName;
        GlossaryTermId = c.GlossaryTermId;
        FieldDescription = c.FieldDescription;
        ObjectTabOrSection = c.ObjectTabOrSection;
        DataTypeId = c.DataTypeId;
        UnmappedTypeText = c.DataTypeId is null ? c.UnmappedTypeText : null;
        IsoDefinitionFieldType = c.IsoDefinitionFieldType;
        FieldLength = c.FieldLength;
        Precision = c.Precision;
        DecimalSpaces = c.DecimalSpaces;
        MinValue = c.MinValue;
        MaxValue = c.MaxValue;
        UnitOfMeasure = c.UnitOfMeasure;
        DefaultFormatting = c.DefaultFormatting;
        DefaultValue = c.DefaultValue;
        CalculationOrFormula = c.CalculationOrFormula;
        Requirement = c.Requirement;
        IsNullable = c.IsNullable;
        IsUnique = c.IsUnique;
        IsKey = c.IsKey;
        IsCriticalDataElement = c.IsCriticalDataElement;
        Pattern = c.Pattern;
        PatternDialect = c.PatternDialect;
        ExampleValue = c.ExampleValue;
        ApplicationHelpDescription = c.ApplicationHelpDescription;
        BusinessPurpose = c.BusinessPurpose;
        DataDependency = c.DataDependency;
        ExternalIdentifier = c.ExternalIdentifier;
        ExternalIdUnique = c.ExternalIdUnique;
        MinOccurs = c.MinOccurs;
        MaxOccurs = c.MaxOccurs;
        ClassificationId = c.ClassificationId;
        ProtectionTreatment = c.ProtectionTreatment;
        ContainsPii = c.ContainsPii;
        PiiCategory = c.PiiCategory;
        SpecialCategory = c.SpecialCategory;
        SpecialCategoryApprovalRef = c.SpecialCategoryApprovalRef;
        MaskingRule = c.MaskingRule;
        RetentionScheduleId = c.RetentionScheduleId;
        ReviewFrequencyMonths = c.ReviewFrequencyMonths;
        PlatformId = c.PlatformId;
        EffectiveFrom = c.EffectiveFrom;
        VersionLabel = c.VersionLabel;
    }

    /// <summary>Lifecycle transitions are built in P3; until then tests and the loader need to place a revision in a state.</summary>
    internal void SetState(RevisionState state) => State = state;
}
