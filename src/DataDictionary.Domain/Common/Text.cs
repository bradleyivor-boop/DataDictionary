namespace DataDictionary.Domain.Common;

internal static class Text
{
    /// <summary>Trims, and rejects empty or over-long values (the "trimmed, required, max length" part of every R-*-01 rule).</summary>
    public static string Required(string? value, int maxLength, string ruleId, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new RuleViolationException(ruleId, $"{field} is required.");
        }

        return Length(trimmed, maxLength, ruleId, field)!;
    }

    public static string? Optional(string? value, int maxLength, string ruleId, string field)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : Length(trimmed, maxLength, ruleId, field);
    }

    private static string? Length(string value, int maxLength, string ruleId, string field) =>
        value.Length > maxLength
            ? throw new RuleViolationException(ruleId, $"{field} must be at most {maxLength} characters.")
            : value;
}
