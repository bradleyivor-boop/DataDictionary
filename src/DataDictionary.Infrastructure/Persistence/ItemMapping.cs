using DataDictionary.Application.Items;
using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;

namespace DataDictionary.Infrastructure.Persistence;

/// <summary>Translates between the form model (enums as names) and the domain's item content.</summary>
internal static class ItemMapping
{
    public static ItemContent ToContent(ItemDetail d) => new()
    {
        FieldLabel = d.FieldLabel, CanonicalName = d.CanonicalName, GlossaryTermId = d.GlossaryTermId, FieldDescription = d.FieldDescription,
        ObjectTabOrSection = d.ObjectTabOrSection, DataTypeId = d.DataTypeId, UnmappedTypeText = d.UnmappedTypeText,
        IsoDefinitionFieldType = d.IsoDefinitionFieldType, FieldLength = d.FieldLength, Precision = d.Precision, DecimalSpaces = d.DecimalSpaces,
        MinValue = d.MinValue, MaxValue = d.MaxValue, UnitOfMeasure = d.UnitOfMeasure, DefaultFormatting = d.DefaultFormatting,
        DefaultValue = d.DefaultValue, CalculationOrFormula = d.CalculationOrFormula,
        Requirement = Parse<Requirement>(d.Requirement, "Requirement"), IsNullable = d.IsNullable, IsUnique = d.IsUnique, IsKey = d.IsKey,
        IsCriticalDataElement = d.IsCriticalDataElement, Pattern = d.Pattern, PatternDialect = Parse<PatternDialect>(d.PatternDialect, "Pattern dialect"),
        ExampleValue = d.ExampleValue, ApplicationHelpDescription = d.ApplicationHelpDescription, BusinessPurpose = d.BusinessPurpose,
        DataDependency = d.DataDependency, ExternalIdentifier = d.ExternalIdentifier, ExternalIdUnique = d.ExternalIdUnique,
        MinOccurs = d.MinOccurs, MaxOccurs = d.MaxOccurs, ClassificationId = d.ClassificationId,
        ProtectionTreatment = Parse<ProtectionTreatment>(d.ProtectionTreatment, "Protection treatment"), ContainsPii = d.ContainsPii,
        PiiCategory = Parse<PiiCategory>(d.PiiCategory, "PII category"), SpecialCategory = Parse<SpecialCategory>(d.SpecialCategory, "Special category"),
        SpecialCategoryApprovalRef = d.SpecialCategoryApprovalRef, MaskingRule = d.MaskingRule, RetentionScheduleId = d.RetentionScheduleId,
        ReviewFrequencyMonths = d.ReviewFrequencyMonths, PlatformId = d.PlatformId, EffectiveFrom = d.EffectiveFrom, VersionLabel = d.VersionLabel,
    };

    /// <summary>Copies content back onto a detail (used for the normalised preview).</summary>
    public static void ApplyContent(ItemDetail d, ItemContent c)
    {
        d.FieldLabel = c.FieldLabel;
        d.CanonicalName = c.CanonicalName;
        d.GlossaryTermId = c.GlossaryTermId;
        d.FieldDescription = c.FieldDescription;
        d.ObjectTabOrSection = c.ObjectTabOrSection;
        d.DataTypeId = c.DataTypeId;
        d.UnmappedTypeText = c.UnmappedTypeText;
        d.IsoDefinitionFieldType = c.IsoDefinitionFieldType;
        d.FieldLength = c.FieldLength;
        d.Precision = c.Precision;
        d.DecimalSpaces = c.DecimalSpaces;
        d.MinValue = c.MinValue;
        d.MaxValue = c.MaxValue;
        d.UnitOfMeasure = c.UnitOfMeasure;
        d.DefaultFormatting = c.DefaultFormatting;
        d.DefaultValue = c.DefaultValue;
        d.CalculationOrFormula = c.CalculationOrFormula;
        d.Requirement = c.Requirement.ToString();
        d.IsNullable = c.IsNullable;
        d.IsUnique = c.IsUnique;
        d.IsKey = c.IsKey;
        d.IsCriticalDataElement = c.IsCriticalDataElement;
        d.Pattern = c.Pattern;
        d.PatternDialect = c.PatternDialect.ToString();
        d.ExampleValue = c.ExampleValue;
        d.ApplicationHelpDescription = c.ApplicationHelpDescription;
        d.BusinessPurpose = c.BusinessPurpose;
        d.DataDependency = c.DataDependency;
        d.ExternalIdentifier = c.ExternalIdentifier;
        d.ExternalIdUnique = c.ExternalIdUnique;
        d.MinOccurs = c.MinOccurs;
        d.MaxOccurs = c.MaxOccurs;
        d.ClassificationId = c.ClassificationId;
        d.ProtectionTreatment = c.ProtectionTreatment.ToString();
        d.ContainsPii = c.ContainsPii;
        d.PiiCategory = c.PiiCategory.ToString();
        d.SpecialCategory = c.SpecialCategory.ToString();
        d.SpecialCategoryApprovalRef = c.SpecialCategoryApprovalRef;
        d.MaskingRule = c.MaskingRule;
        d.RetentionScheduleId = c.RetentionScheduleId;
        d.ReviewFrequencyMonths = c.ReviewFrequencyMonths;
        d.PlatformId = c.PlatformId;
        d.EffectiveFrom = c.EffectiveFrom;
        d.VersionLabel = c.VersionLabel;
    }

    public static List<ItemIssue> ToIssues(IEnumerable<RuleIssue> issues) =>
        issues.Select(i => new ItemIssue(i.RuleId, i.Field, i.Message, i.IsWarning)).ToList();

    public static ItemVisibility ToVisibility(FieldVisibility v) => new(
        v.ShowLength, v.ShowPrecisionScale, v.ShowNumericSettings, v.ShowPiiDetails, v.ShowMaskingRule,
        v.ShowSpecialCategoryApproval, v.ShowExternalIdUnique, v.NullableIsFixed, v.MinOccursIsFixed);

    private static TEnum Parse<TEnum>(string? value, string field) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new RuleViolationException("R-ITEM-01", $"{field} must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
}
