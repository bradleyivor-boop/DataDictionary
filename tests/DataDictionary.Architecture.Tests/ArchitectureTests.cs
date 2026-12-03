using System.Reflection;
using System.Text.RegularExpressions;
using DataDictionary.Architecture.Tests.Rules;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;
using ApplicationAbstractions = DataDictionary.Application.Abstractions;
using InfrastructureAssembly = DataDictionary.Infrastructure.SystemClock;

namespace DataDictionary.Architecture.Tests;

/// <summary>
/// Architecture and hygiene rules applied to the real repository (AC-P0-04). DetectorTests proves each rule
/// fails when it should, so a green run here means the rule really found nothing.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly[] Layers =
    [
        typeof(Domain.AssemblyMarker).Assembly,
        typeof(ApplicationAbstractions.IClock).Assembly,
        typeof(InfrastructureAssembly).Assembly,
        typeof(Program).Assembly,
    ];

    private static readonly string[] SourceFolders = ["src", "spikes"];
    private static readonly string[] AllFolders = ["src", "tests", "spikes"];

    private static IEnumerable<string> AllCSharp() => AllFolders.SelectMany(Repository.CSharpFiles);

    private static IModel BuildModel() => new DataDictionaryDbContext(
        new DbContextOptionsBuilder<DataDictionaryDbContext>().UseSqlServer("Server=(localdb)\\unused;Database=unused").Options).Model;

    [Fact]
    public void AT_ARCH_01_No_static_mutable_state_in_any_layer()
    {
        StaticStateRule.Violations(Layers).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_03_No_local_accounts_passwords_or_password_columns()
    {
        var code = SourceFolders.SelectMany(Repository.CSharpFiles)
            .SelectMany(path => SourceRules.PasswordViolations(Repository.Relative(path), File.ReadAllText(path)));
        var columns = BuildModel().GetEntityTypes()
            .SelectMany(e => e.GetProperties().Select(p => $"{e.DisplayName()}.{p.Name}"))
            .Where(name => Regex.IsMatch(name, "password", RegexOptions.IgnoreCase));

        code.Concat(columns).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_04_No_secrets_in_the_repository()
    {
        var findings = Repository.TextFiles()
            .SelectMany(path => SecretScanRule.Violations(Repository.Relative(path), File.ReadAllText(path)));

        findings.ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_05_No_commercial_UI_packages_and_no_commented_out_code_blocks()
    {
        var packages = Repository.TextFiles()
            .Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                           || Path.GetFileName(path) is "Directory.Packages.props" or "Directory.Build.props")
            .SelectMany(path => SourceRules.PackageViolations(Repository.Relative(path), File.ReadAllText(path)));
        var commented = AllCSharp()
            .SelectMany(path => SourceRules.CommentedCodeViolations(Repository.Relative(path), File.ReadAllText(path)));

        packages.Concat(commented).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_06_System_clock_properties_are_banned_and_not_used()
    {
        var used = AllCSharp()
            .SelectMany(path => SourceRules.ClockViolations(Repository.Relative(path), File.ReadAllText(path)));
        used.ShouldBeEmpty();

        var banned = File.ReadAllText(Path.Combine(Repository.Root, "BannedSymbols.txt"));
        foreach (var symbol in new[] { "DateTime.Now", "DateTime.UtcNow", "DateTime.Today", "DateTimeOffset.Now", "DateTimeOffset.UtcNow" })
        {
            banned.ShouldContain($"P:System.{symbol};");
        }

        var props = File.ReadAllText(Path.Combine(Repository.Root, "Directory.Build.props"));
        props.ShouldContain("Microsoft.CodeAnalysis.BannedApiAnalyzers");
        props.ShouldContain("BannedSymbols.txt");
    }

    [Fact]
    public void AT_ARCH_08_Layering_is_respected()
    {
        var assemblyViolations = LayeringRule.Violations(Layers);
        var sourceViolations = Repository.CSharpFiles("src").SelectMany(path =>
            LayeringRule.SourceViolations(Repository.Relative(path), CodeText.StripCommentsAndStrings(File.ReadAllText(path))));

        assemblyViolations.Concat(sourceViolations).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_09_Every_entity_has_one_Guid_key_generated_on_add()
    {
        // No entities exist yet (they arrive in P1), so this passes vacuously until then; DetectorTests shows it fails on bad keys.
        KeyStrategyRule.Violations(BuildModel()).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_11_Lock_files_exist_and_CI_generates_an_SBOM_and_fails_on_vulnerable_packages()
    {
        var missingLockFiles = Directory.EnumerateFiles(Repository.Root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !Repository.Relative(path).Contains("/obj/", StringComparison.Ordinal)
                           && !Repository.Relative(path).Contains("/bin/", StringComparison.Ordinal))
            .Where(path => !File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "packages.lock.json")))
            .Select(Repository.Relative);
        missingLockFiles.ShouldBeEmpty("run `dotnet restore` to create packages.lock.json and commit it");

        var props = File.ReadAllText(Path.Combine(Repository.Root, "Directory.Build.props"));
        props.ShouldContain("<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>");
        props.ShouldContain("<RestoreLockedMode Condition=\"'$(CI)' == 'true'\">true</RestoreLockedMode>");
        props.ShouldContain("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>");

        var workflow = File.ReadAllText(Path.Combine(Repository.Root, ".github", "workflows", "ci.yml"));
        workflow.ShouldContain("anchore/sbom-action");
        workflow.ShouldContain("package --vulnerable --include-transitive");
    }

    [Fact]
    public void AT_ARCH_13_No_role_assignment_tables_or_endpoints()
    {
        var tables = BuildModel().GetEntityTypes()
            .Select(e => e.DisplayName())
            .Where(name => Regex.IsMatch(name, "UserRole|RoleAssignment|AppUser|AppRole", RegexOptions.IgnoreCase));
        var endpoints = Repository.CSharpFiles("src")
            .SelectMany(path => SourceRules.RoleEndpointViolations(Repository.Relative(path), File.ReadAllText(path)));

        tables.Concat(endpoints).ShouldBeEmpty();
    }
}
