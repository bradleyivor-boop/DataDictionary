using DataDictionary.Architecture.Tests.Rules;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Architecture.Tests;

/// <summary>
/// AC-P0-04: each architecture rule is shown failing against a deliberate violation (and passing on clean input),
/// so a green ArchitectureTests run cannot be a rule that detects nothing.
/// </summary>
public class DetectorTests
{
    public sealed class BadState
    {
#pragma warning disable CA2211 // The violation is the point: AT-ARCH-01 must detect it.
        public static int Counter;
#pragma warning restore CA2211
    }

    public sealed class GoodState
    {
        public const int Limit = 5;

        public static readonly int Fixed = 1;
    }

    public sealed class IntKeyEntity
    {
        public int Id { get; set; }
    }

    public sealed class RandomGuidEntity
    {
        public Guid Id { get; set; }
    }

    public sealed class GoodEntity
    {
        public Guid Id { get; set; }
    }

    public sealed class BadModelContext(DbContextOptions<BadModelContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IntKeyEntity>();
            modelBuilder.Entity<RandomGuidEntity>().Property(e => e.Id).HasDefaultValueSql("NEWID()");
        }
    }

    public sealed class GoodModelContext(DbContextOptions<GoodModelContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<GoodEntity>();
    }

    private static TContext Context<TContext>(Func<DbContextOptions<TContext>, TContext> create) where TContext : DbContext =>
        create(new DbContextOptionsBuilder<TContext>().UseSqlServer("Server=(localdb)\\unused;Database=unused").Options);

    [Fact]
    public void AT_ARCH_01_detects_static_mutable_fields_and_allows_constants_and_readonly()
    {
        StaticStateRule.Violations(typeof(BadState)).ShouldHaveSingleItem().ShouldContain("Counter");
        StaticStateRule.Violations(typeof(GoodState)).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_03_detects_identity_and_password_code_and_ignores_comments_and_strings()
    {
        SourceRules.PasswordViolations("x.cs", "var m = new UserManager<IdentityUser>(); services.AddIdentity();").ShouldNotBeEmpty();
        SourceRules.PasswordViolations("x.cs", "// UserManager is not used\nvar text = \"IdentityUser\";").ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_04_detects_each_kind_of_secret_and_passes_clean_text()
    {
        var samples = new[]
        {
            "-----BEGIN " + "RSA PRIVATE KEY-----",
            "AKIA" + new string('A', 16),
            "ghp_" + new string('a', 36),
            "xoxb-" + new string('1', 12),
            "eyJ" + new string('a', 12) + ".eyJ" + new string('b', 12) + "." + new string('c', 12),
            "Server=x;Database=y;Password=" + "hunter2",
        };

        foreach (var sample in samples)
        {
            SecretScanRule.Violations("file.txt", sample).ShouldNotBeEmpty(sample[..6]);
        }

        SecretScanRule.Violations("file.txt", "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True").ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_04_detects_secret_like_settings_with_values_in_appsettings_and_ignores_empty_ones()
    {
        SecretScanRule.Violations("src/appsettings.json", "{\"Auth\":{\"ClientSecret\":\"abc123\"}}").ShouldNotBeEmpty();
        SecretScanRule.Violations("src/appsettings.json", "{\"Auth\":{\"ClientSecret\":\"\"}}").ShouldBeEmpty();
        SecretScanRule.Violations("src/appsettings.json", "{\"Logging\":{\"Level\":\"Warning\"}}").ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_05_detects_commercial_UI_packages_and_long_commented_out_code()
    {
        SourceRules.PackageViolations("a.csproj", "<PackageReference Include=\"DevExpress.Blazor\" />").ShouldNotBeEmpty();
        SourceRules.PackageViolations("a.csproj", "<PackageReference Include=\"MudBlazor\" />").ShouldBeEmpty();

        var sixLines = string.Join('\n', Enumerable.Range(0, 6).Select(i => $"// var x{i} = {i};"));
        var fiveLines = string.Join('\n', Enumerable.Range(0, 5).Select(i => $"// var x{i} = {i};"));
        SourceRules.CommentedCodeViolations("a.cs", sixLines).ShouldNotBeEmpty();
        SourceRules.CommentedCodeViolations("a.cs", fiveLines).ShouldBeEmpty();
        SourceRules.CommentedCodeViolations("a.cs", "// Explains why, in words.\n// Still words\n").ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_06_detects_system_clock_use_and_ignores_comments_and_strings()
    {
        SourceRules.ClockViolations("a.cs", "var t = DateTime.UtcNow;").ShouldNotBeEmpty();
        SourceRules.ClockViolations("a.cs", "var t = DateTimeOffset . Now;").ShouldNotBeEmpty();
        SourceRules.ClockViolations("a.cs", "// DateTime.Now is banned\nvar s = \"DateTime.UtcNow\";").ShouldBeEmpty();
        SourceRules.ClockViolations("a.cs", "var t = timeProvider.GetUtcNow();").ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_08_detects_wrong_references_and_misplaced_infrastructure_or_framework_use()
    {
        LayeringRule.Violations(new Dictionary<string, string[]> { ["DataDictionary.Domain"] = ["DataDictionary.Web"] })
            .ShouldHaveSingleItem();
        LayeringRule.Violations(new Dictionary<string, string[]> { ["DataDictionary.Application"] = ["DataDictionary.Infrastructure"] })
            .ShouldHaveSingleItem();
        LayeringRule.Violations(new Dictionary<string, string[]> { ["DataDictionary.Web"] = ["DataDictionary.Application", "DataDictionary.Infrastructure"] })
            .ShouldBeEmpty();

        LayeringRule.SourceViolations("src/DataDictionary.Web/Pages/X.cs", "using DataDictionary.Infrastructure;").ShouldNotBeEmpty();
        LayeringRule.SourceViolations("src/DataDictionary.Web/Program.cs", "using DataDictionary.Infrastructure;").ShouldBeEmpty();
        LayeringRule.SourceViolations("src/DataDictionary.Application/X.cs", "using Microsoft.EntityFrameworkCore;").ShouldNotBeEmpty();
        LayeringRule.SourceViolations("src/DataDictionary.Domain/X.cs", "using Microsoft.AspNetCore.Http;").ShouldNotBeEmpty();
    }

    [Fact]
    public void AT_ARCH_09_detects_non_Guid_and_random_Guid_keys_and_accepts_a_generated_Guid_key()
    {
        using var bad = Context<BadModelContext>(options => new BadModelContext(options));
        using var good = Context<GoodModelContext>(options => new GoodModelContext(options));

        KeyStrategyRule.Violations(bad.Model).Count().ShouldBe(2);
        KeyStrategyRule.Violations(good.Model).ShouldBeEmpty();
    }

    [Fact]
    public void AT_ARCH_13_detects_role_endpoints()
    {
        SourceRules.RoleEndpointViolations("a.cs", "app.MapPost(\"/api/users/roles\", Assign);").ShouldNotBeEmpty();
        SourceRules.RoleEndpointViolations("a.cs", "app.MapGet(\"/health\", Ok);").ShouldBeEmpty();
        SourceRules.RoleEndpointViolations("a.cs", "// app.MapPost(\"/roles\", X);").ShouldBeEmpty();
    }
}
