namespace DataDictionary.Domain.Dictionary;

/// <summary>R-OBJ-05 and D-13: display text built from possibly-missing parts, never throwing.</summary>
public static class ObjectDisplay
{
    public const string Unnamed = "(unnamed object)";

    public static string Name(string? domainName, string? objectName)
    {
        var name = string.IsNullOrWhiteSpace(objectName) ? Unnamed : objectName.Trim();
        return string.IsNullOrWhiteSpace(domainName) ? name : $"{domainName.Trim()} / {name}";
    }
}
