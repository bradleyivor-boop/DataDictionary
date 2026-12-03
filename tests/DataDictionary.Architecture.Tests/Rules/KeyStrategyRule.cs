using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DataDictionary.Architecture.Tests.Rules;

/// <summary>AT-ARCH-09 (D-14, ADR-0015): every entity has a single Guid key, generated on add, with no random database default.</summary>
internal static class KeyStrategyRule
{
    public static IEnumerable<string> Violations(IModel model)
    {
        foreach (var entity in model.GetEntityTypes().Where(e => !e.IsOwned() && e.FindPrimaryKey() is not null))
        {
            var key = entity.FindPrimaryKey()!;
            if (key.Properties.Count != 1)
            {
                yield return $"{entity.DisplayName()}: key has {key.Properties.Count} columns, expected 1";
                continue;
            }

            var property = key.Properties[0];
            if (property.ClrType != typeof(Guid))
            {
                yield return $"{entity.DisplayName()}.{property.Name}: key is {property.ClrType.Name}, expected Guid";
            }
            else if (property.ValueGenerated != ValueGenerated.OnAdd)
            {
                yield return $"{entity.DisplayName()}.{property.Name}: key is not generated on add";
            }
            else if (property.GetDefaultValueSql() is { } sql && sql.Contains("NEWID", StringComparison.OrdinalIgnoreCase))
            {
                yield return $"{entity.DisplayName()}.{property.Name}: key uses a random NEWID() default";
            }
        }
    }
}
