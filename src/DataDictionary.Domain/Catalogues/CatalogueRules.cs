using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

public static class CatalogueRules
{
    /// <summary>R-CAT-01 and R-GLO-01: entries in use are deactivated, never deleted.</summary>
    public static void EnsureCanDelete(string entryName, int usageCount)
    {
        if (usageCount > 0)
        {
            throw new RuleViolationException("R-CAT-01", $"'{entryName}' is used by {usageCount} record(s) and cannot be deleted; deactivate it instead.");
        }
    }
}
