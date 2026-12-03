using System.Reflection;

namespace DataDictionary.Architecture.Tests.Rules;

/// <summary>AT-ARCH-08: Domain references no project; Application only Domain; Infrastructure only Application and Domain; Web only Application and Infrastructure.</summary>
internal static class LayeringRule
{
    private const string Prefix = "DataDictionary.";

    public static readonly IReadOnlyDictionary<string, string[]> Allowed = new Dictionary<string, string[]>
    {
        ["DataDictionary.Domain"] = [],
        ["DataDictionary.Application"] = ["DataDictionary.Domain"],
        ["DataDictionary.Infrastructure"] = ["DataDictionary.Application", "DataDictionary.Domain"],
        ["DataDictionary.Web"] = ["DataDictionary.Application", "DataDictionary.Infrastructure"],
    };

    public static IEnumerable<string> Violations(IEnumerable<Assembly> assemblies) =>
        Violations(assemblies.ToDictionary(
            a => a.GetName().Name!,
            a => a.GetReferencedAssemblies().Select(r => r.Name!).ToArray()));

    public static IEnumerable<string> Violations(IReadOnlyDictionary<string, string[]> referencesByAssembly)
    {
        foreach (var (assembly, references) in referencesByAssembly)
        {
            var allowed = Allowed.TryGetValue(assembly, out var list) ? list : [];
            foreach (var reference in references.Where(r => r.StartsWith(Prefix, StringComparison.Ordinal)).Except(allowed))
            {
                yield return $"{assembly} must not reference {reference}";
            }
        }
    }

    /// <summary>Web may use Infrastructure only in the composition root (Program.cs). Domain and Application must not use EF Core or ASP.NET Core.</summary>
    public static IEnumerable<string> SourceViolations(string relativePath, string codeWithoutCommentsAndStrings)
    {
        if (relativePath.StartsWith("src/DataDictionary.Web/", StringComparison.Ordinal)
            && !relativePath.EndsWith("/Program.cs", StringComparison.Ordinal)
            && codeWithoutCommentsAndStrings.Contains("DataDictionary.Infrastructure", StringComparison.Ordinal))
        {
            yield return $"{relativePath}: Web code outside Program.cs uses DataDictionary.Infrastructure";
        }

        var inInnerLayer = relativePath.StartsWith("src/DataDictionary.Domain/", StringComparison.Ordinal)
                           || relativePath.StartsWith("src/DataDictionary.Application/", StringComparison.Ordinal);
        if (inInnerLayer
            && (codeWithoutCommentsAndStrings.Contains("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || codeWithoutCommentsAndStrings.Contains("Microsoft.AspNetCore", StringComparison.Ordinal)))
        {
            yield return $"{relativePath}: Domain or Application uses EF Core or ASP.NET Core";
        }
    }
}
