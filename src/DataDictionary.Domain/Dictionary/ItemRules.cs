using System.Globalization;
using System.Text.RegularExpressions;

namespace DataDictionary.Domain.Dictionary;

/// <summary>
/// All field-level rules for a dictionary item (plan.md section 5.1) in one place, so the form, the API and the tests all
/// use the same logic (D-14). Evaluation normalises first (requirement matrix, PII clearing) and then checks, collecting every
/// problem with the field it belongs to instead of stopping at the first.
/// </summary>
public static class ItemRules
{
    public const int FieldNameMaxLength = 128;
    public const int FieldLabelMaxLength = 200;

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    public static ItemEvaluation Evaluate(ItemContent input, ItemContext context)
    {
        var issues = new List<RuleIssue>();
        var content = Trim(input, issues);

        if (string.IsNullOrEmpty(content.FieldLabel))
        {
            issues.Add(new("R-ITEM-01", nameof(ItemContent.FieldLabel), "Field label is required."));
        }

        content = ApplyRequirement(content);
        content = ApplyPrivacyNormalisation(content);

        CheckDataType(content, context, issues);
        CheckPrecisionAndScale(content, issues);
        CheckOccurrences(content, issues);
        CheckRequirement(content, issues);
        CheckPrivacy(content, issues);
        CheckPattern(content, issues);
        CheckMinMax(content, issues);
        CheckCatalogues(content, context, issues);

        return new ItemEvaluation(content, issues);
    }

    /// <summary>R-ITEM-03: the one place the requirement matrix is applied. Idempotent.</summary>
    public static ItemContent ApplyRequirement(ItemContent content) => content.Requirement switch
    {
        Requirement.Mandatory => RaiseMax(content with { IsNullable = false, MinOccurs = Math.Max(content.MinOccurs, 1) }),
        Requirement.Suppressed => content with { IsNullable = true, MinOccurs = 0 },
        _ => content with { MinOccurs = 0 },
    };

    /// <summary>R-ITEM-12: a blank retention schedule takes the object's at creation; an explicit value always wins.</summary>
    public static ItemContent InheritRetention(ItemContent content, Guid? objectRetentionScheduleId) =>
        content.RetentionScheduleId is null && objectRetentionScheduleId is { } inherited
            ? content with { RetentionScheduleId = inherited }
            : content;

    /// <summary>Which fields the form shows for this content and type (R-ITEM-13, 10, 18, 09, 03).</summary>
    public static FieldVisibility Visibility(ItemContent content, DataTypeRef? dataType)
    {
        var unmapped = dataType is null;
        var pii = content.ContainsPii || content.SpecialCategory != SpecialCategory.None;
        return new FieldVisibility(
            ShowLength: unmapped || dataType!.Value.HasLength,
            ShowPrecisionScale: unmapped || dataType!.Value.HasPrecisionScale,
            ShowNumericSettings: unmapped || dataType!.Value.IsNumeric,
            ShowPiiDetails: pii,
            ShowMaskingRule: pii || content.ProtectionTreatment != ProtectionTreatment.None,
            ShowSpecialCategoryApproval: content.SpecialCategory != SpecialCategory.None,
            ShowExternalIdUnique: content.ExternalIdentifier,
            NullableIsFixed: content.Requirement != Requirement.Optional,
            MinOccursIsFixed: content.Requirement != Requirement.Mandatory);
    }

    private static ItemContent RaiseMax(ItemContent content) =>
        content.MaxOccurs is { } max && max < content.MinOccurs ? content with { MaxOccurs = content.MinOccurs } : content;

    private static ItemContent ApplyPrivacyNormalisation(ItemContent content)
    {
        // R-ITEM-18: a special category is always personal data.
        if (content.SpecialCategory != SpecialCategory.None)
        {
            content = content with { ContainsPii = true };
        }

        // R-ITEM-07: not personal data means no categories; a masking rule survives only with a protection treatment.
        if (!content.ContainsPii)
        {
            content = content with { PiiCategory = PiiCategory.None, SpecialCategory = SpecialCategory.None, SpecialCategoryApprovalRef = null };
            if (content.ProtectionTreatment == ProtectionTreatment.None)
            {
                content = content with { MaskingRule = null };
            }
        }

        // R-ITEM-10.
        return content.ExternalIdentifier ? content : content with { ExternalIdUnique = false };
    }

    /// <summary>
    /// What the form does when the user changes "Contains PII": turning it off clears the categories (R-ITEM-07). Evaluation alone
    /// cannot tell "just switched off" from "special category set", so it forces PII on (R-ITEM-18) and the form calls this instead.
    /// </summary>
    public static ItemContent WithContainsPii(ItemContent content, bool containsPii) =>
        containsPii
            ? content with { ContainsPii = true }
            : content with { ContainsPii = false, PiiCategory = PiiCategory.None, SpecialCategory = SpecialCategory.None, SpecialCategoryApprovalRef = null };

    private static void CheckDataType(ItemContent c, ItemContext context, List<RuleIssue> issues)
    {
        if (c.DataTypeId is null && string.IsNullOrEmpty(c.UnmappedTypeText))
        {
            issues.Add(new("R-ITEM-01", nameof(ItemContent.DataTypeId), "A data type is required (or the original type text for an unmapped type)."));
            CheckLength(c, issues);
            return;
        }

        if (context.DataType is not { } type)
        {
            if (c.DataTypeId is not null)
            {
                issues.Add(new("R-ITEM-13", nameof(ItemContent.DataTypeId), "The chosen data type does not exist."));
            }
            else
            {
                issues.Add(new("R-ITEM-13", nameof(ItemContent.UnmappedTypeText),
                    "The type is unmapped: map it to the data type catalogue before the item can be approved.", IsWarning: true));
            }

            CheckLength(c, issues);
            return;
        }

        if (!type.IsActive)
        {
            issues.Add(new("R-ITEM-13", nameof(ItemContent.DataTypeId), $"Data type '{type.Name}' is inactive; choose an active one."));
        }

        CheckLength(c, issues);
        if (c.FieldLength is not null && !type.HasLength)
        {
            issues.Add(new("R-ITEM-13", nameof(ItemContent.FieldLength), $"Data type '{type.Name}' has no length."));
        }

        if ((c.Precision is not null || c.DecimalSpaces is not null) && !type.HasPrecisionScale)
        {
            issues.Add(new("R-ITEM-13", nameof(ItemContent.Precision), $"Data type '{type.Name}' has no precision or scale."));
        }

        if ((c.MinValue is not null || c.MaxValue is not null || c.UnitOfMeasure is not null) && !type.IsNumeric)
        {
            issues.Add(new("R-ITEM-13", nameof(ItemContent.MinValue), $"Minimum, maximum and unit of measure apply only to numeric types, not '{type.Name}'."));
        }
    }

    private static void CheckLength(ItemContent c, List<RuleIssue> issues)
    {
        if (c.FieldLength is < 1)
        {
            issues.Add(new("R-ITEM-13", nameof(ItemContent.FieldLength), "Field length must be at least 1."));
        }
    }

    private static void CheckPrecisionAndScale(ItemContent c, List<RuleIssue> issues)
    {
        if (c.Precision is < 1 or > 38)
        {
            issues.Add(new("R-ITEM-05", nameof(ItemContent.Precision), "Precision must be between 1 and 38."));
        }

        if (c.DecimalSpaces is < 0)
        {
            issues.Add(new("R-ITEM-05", nameof(ItemContent.DecimalSpaces), "Decimal places cannot be negative."));
        }
        else if (c.DecimalSpaces is { } scale && (c.Precision is null || scale > c.Precision))
        {
            issues.Add(new("R-ITEM-05", nameof(ItemContent.DecimalSpaces), "Decimal places cannot exceed the precision."));
        }
    }

    private static void CheckOccurrences(ItemContent c, List<RuleIssue> issues)
    {
        if (c.MinOccurs < 0)
        {
            issues.Add(new("R-ITEM-06", nameof(ItemContent.MinOccurs), "Minimum occurrences cannot be negative."));
        }

        if (c.MaxOccurs is { } max && max < Math.Max(c.MinOccurs, 1))
        {
            issues.Add(new("R-ITEM-06", nameof(ItemContent.MaxOccurs), "Maximum occurrences must be unbounded or at least the minimum and at least 1."));
        }
    }

    private static void CheckRequirement(ItemContent c, List<RuleIssue> issues)
    {
        if (c.Requirement == Requirement.Optional && !c.IsNullable && string.IsNullOrWhiteSpace(c.DefaultValue))
        {
            issues.Add(new("R-ITEM-03", nameof(ItemContent.DefaultValue), "An optional field that cannot be null needs a default value."));
        }
    }

    private static void CheckPrivacy(ItemContent c, List<RuleIssue> issues)
    {
        if (c.ContainsPii && c.PiiCategory == PiiCategory.None && c.SpecialCategory == SpecialCategory.None)
        {
            issues.Add(new("R-ITEM-08", nameof(ItemContent.PiiCategory), "A field with personal data needs a PII category or a special category."));
        }

        if ((c.ContainsPii || c.ProtectionTreatment != ProtectionTreatment.None) && string.IsNullOrEmpty(c.MaskingRule))
        {
            issues.Add(new("R-ITEM-09", nameof(ItemContent.MaskingRule), "A masking or protection rule is required for personal data or a protection treatment."));
        }
    }

    private static void CheckPattern(ItemContent c, List<RuleIssue> issues)
    {
        if (string.IsNullOrEmpty(c.Pattern) || c.PatternDialect is PatternDialect.Sql or PatternDialect.Other)
        {
            return;
        }

        Regex regex;
        try
        {
            var options = c.PatternDialect == PatternDialect.Ecma ? RegexOptions.ECMAScript : RegexOptions.None;
            regex = new Regex(c.Pattern, options, RegexTimeout);
        }
        catch (ArgumentException ex)
        {
            issues.Add(new("R-ITEM-11", nameof(ItemContent.Pattern), $"The pattern is not valid for the {c.PatternDialect} dialect: {ex.Message}"));
            return;
        }

        if (string.IsNullOrEmpty(c.ExampleValue))
        {
            return;
        }

        try
        {
            if (!regex.IsMatch(c.ExampleValue))
            {
                issues.Add(new("R-ITEM-11", nameof(ItemContent.ExampleValue), "The example value does not match the pattern.", IsWarning: true));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            issues.Add(new("R-ITEM-11", nameof(ItemContent.Pattern),
                "Testing the example against the pattern took too long; the pattern may be inefficient.", IsWarning: true));
        }
    }

    private static void CheckMinMax(ItemContent c, List<RuleIssue> issues)
    {
        decimal? min = null;
        decimal? max = null;
        if (!string.IsNullOrEmpty(c.MinValue) && !TryNumber(c.MinValue, out min))
        {
            issues.Add(new("R-ITEM-15", nameof(ItemContent.MinValue), "The minimum value must be a number."));
        }

        if (!string.IsNullOrEmpty(c.MaxValue) && !TryNumber(c.MaxValue, out max))
        {
            issues.Add(new("R-ITEM-15", nameof(ItemContent.MaxValue), "The maximum value must be a number."));
        }

        if (min is { } lo && max is { } hi && lo > hi)
        {
            issues.Add(new("R-ITEM-15", nameof(ItemContent.MinValue), "The minimum value cannot be greater than the maximum."));
        }
    }

    private static bool TryNumber(string text, out decimal? value)
    {
        var ok = decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed);
        value = ok ? parsed : null;
        return ok;
    }

    private static void CheckCatalogues(ItemContent c, ItemContext context, List<RuleIssue> issues)
    {
        if (c.ClassificationId is not null && context.Classification is not { IsActive: true })
        {
            issues.Add(new("R-ITEM-19", nameof(ItemContent.ClassificationId), "The classification level must exist and be active."));
        }

        if (c.RetentionScheduleId is not null && context.Retention is not { IsActive: true })
        {
            issues.Add(new("R-ITEM-20", nameof(ItemContent.RetentionScheduleId), "The retention schedule must exist and be active."));
        }

        if (c.ReviewFrequencyMonths is < 1 or > 60)
        {
            issues.Add(new("R-ITEM-20", nameof(ItemContent.ReviewFrequencyMonths), "Review frequency must be between 1 and 60 months."));
        }

        if (c.PlatformId is not null && context.Platform is not { IsActive: true })
        {
            issues.Add(new("R-ITEM-21", nameof(ItemContent.PlatformId), "The platform must exist and be active."));
        }
        else if (c.PlatformId is { } platformId && context.DataType is { PlatformId: { } typePlatform } && typePlatform != platformId)
        {
            issues.Add(new("R-ITEM-21", nameof(ItemContent.DataTypeId), "This data type belongs to a different platform; choose one for this platform or a general type."));
        }

        if (c.GlossaryTermId is not null && context.GlossaryTerm is not { IsActive: true })
        {
            issues.Add(new("R-GLO-01", nameof(ItemContent.GlossaryTermId), "The glossary term must exist and be active."));
        }
    }

    private static ItemContent Trim(ItemContent c, List<RuleIssue> issues)
    {
        string? Clean(string? value, int max, string field)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return null;
            }

            if (trimmed.Length > max)
            {
                issues.Add(new("R-ITEM-01", field, $"{field} must be at most {max} characters."));
            }

            return trimmed;
        }

        return c with
        {
            FieldLabel = Clean(c.FieldLabel, FieldLabelMaxLength, nameof(ItemContent.FieldLabel)),
            CanonicalName = Clean(c.CanonicalName, 256, nameof(ItemContent.CanonicalName)),
            ObjectTabOrSection = Clean(c.ObjectTabOrSection, 200, nameof(ItemContent.ObjectTabOrSection)),
            UnmappedTypeText = Clean(c.UnmappedTypeText, 200, nameof(ItemContent.UnmappedTypeText)),
            IsoDefinitionFieldType = Clean(c.IsoDefinitionFieldType, 200, nameof(ItemContent.IsoDefinitionFieldType)),
            MinValue = Clean(c.MinValue, 200, nameof(ItemContent.MinValue)),
            MaxValue = Clean(c.MaxValue, 200, nameof(ItemContent.MaxValue)),
            UnitOfMeasure = Clean(c.UnitOfMeasure, 50, nameof(ItemContent.UnitOfMeasure)),
            DefaultFormatting = Clean(c.DefaultFormatting, 200, nameof(ItemContent.DefaultFormatting)),
            ExampleValue = Clean(c.ExampleValue, 500, nameof(ItemContent.ExampleValue)),
            SpecialCategoryApprovalRef = Clean(c.SpecialCategoryApprovalRef, 100, nameof(ItemContent.SpecialCategoryApprovalRef)),
            MaskingRule = Clean(c.MaskingRule, 200, nameof(ItemContent.MaskingRule)),
            VersionLabel = Clean(c.VersionLabel, 50, nameof(ItemContent.VersionLabel)),
            FieldDescription = c.FieldDescription?.Trim(),
            DefaultValue = c.DefaultValue,
            CalculationOrFormula = c.CalculationOrFormula,
            Pattern = c.Pattern,
            ApplicationHelpDescription = c.ApplicationHelpDescription?.Trim(),
            BusinessPurpose = c.BusinessPurpose?.Trim(),
            DataDependency = c.DataDependency?.Trim(),
        };
    }
}
