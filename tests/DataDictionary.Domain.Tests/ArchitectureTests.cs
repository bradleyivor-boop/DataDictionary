using System.Reflection;
using Shouldly;

namespace DataDictionary.Domain.Tests;

public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(AssemblyMarker).Assembly;

    [Fact]
    public void AT_ARCH_Domain_references_no_other_project_assembly()
    {
        var referenced = Domain.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.ShouldNotContain(n => n.StartsWith("DataDictionary.", StringComparison.Ordinal));
    }

    [Fact]
    public void AT_ARCH_01_No_static_mutable_fields_in_Domain()
    {
        const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // Compiler-generated lambda caches are not application state (same exclusion as the Architecture project).
        var offenders = Domain.GetTypes()
            .Where(t => t.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() is null)
            .SelectMany(t => t.GetFields(all))
            .Where(f => !f.IsInitOnly && !f.IsLiteral)
            .Select(f => $"{f.DeclaringType!.FullName}.{f.Name}")
            .ToList();

        offenders.ShouldBeEmpty();
    }
}
