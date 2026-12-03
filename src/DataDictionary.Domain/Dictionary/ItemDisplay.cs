namespace DataDictionary.Domain.Dictionary;

/// <summary>D-13: item display text built from possibly-missing parts, never throwing.</summary>
public static class ItemDisplay
{
    public const string Unnamed = "(unnamed field)";

    public static string Name(string? objectName, string? fieldName, string? label)
    {
        var field = string.IsNullOrWhiteSpace(fieldName) ? Unnamed : fieldName.Trim();
        var prefix = string.IsNullOrWhiteSpace(objectName) ? "" : $"{objectName.Trim()}.";
        var suffix = string.IsNullOrWhiteSpace(label) ? "" : $" ({label.Trim()})";
        return $"{prefix}{field}{suffix}";
    }
}
