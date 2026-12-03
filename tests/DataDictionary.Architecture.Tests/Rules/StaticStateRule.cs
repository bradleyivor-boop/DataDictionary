using System.Reflection;
using System.Runtime.CompilerServices;

namespace DataDictionary.Architecture.Tests.Rules;

/// <summary>AT-ARCH-01 (D-01): no static mutable fields or settable static properties in any layer. Constants and readonly fields are allowed.</summary>
internal static class StaticStateRule
{
    private const BindingFlags Declared = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static IEnumerable<string> Violations(IEnumerable<Assembly> assemblies) =>
        assemblies.SelectMany(a => a.GetTypes()).SelectMany(Violations);

    public static IEnumerable<string> Violations(Type type)
    {
        // Compiler-generated closures and lambda caches hold static fields that are not application state.
        if (type.GetCustomAttribute<CompilerGeneratedAttribute>() is not null)
        {
            yield break;
        }

        foreach (var field in type.GetFields(Declared).Where(f => !f.IsInitOnly && !f.IsLiteral))
        {
            yield return $"{type.FullName}.{field.Name}";
        }
    }
}
