using System.Text.RegularExpressions;

namespace DataDictionary.Architecture.Tests.Rules;

/// <summary>Text-based rules over source files: clock APIs (AT-ARCH-06), identity and role-assignment code (AT-ARCH-03, AT-ARCH-13), commercial UI packages and commented-out code (AT-ARCH-05).</summary>
internal static partial class SourceRules
{
    [GeneratedRegex(@"\b(?:DateTime|DateTimeOffset)\s*\.\s*(?:Now|UtcNow|Today)\b")]
    private static partial Regex ClockCall();

    [GeneratedRegex(@"\b(?:PasswordHasher|UserManager|SignInManager|AddIdentity|AddDefaultIdentity|IdentityUser|IdentityRole|PasswordHash|HasPassword)\b")]
    private static partial Regex PasswordCode();

    [GeneratedRegex(@"Map(?:Get|Post|Put|Patch|Delete)\(\s*""[^""]*role[^""]*""", RegexOptions.IgnoreCase)]
    private static partial Regex RoleEndpoint();

    [GeneratedRegex(@"\b(?:DevExpress|Telerik|Syncfusion|Infragistics|ComponentOne|Xceed|GrapeCity)[\w.]*", RegexOptions.IgnoreCase)]
    private static partial Regex CommercialUiPackage();

    [GeneratedRegex(@"Microsoft\.AspNetCore\.Identity[\w.]*|Microsoft\.AspNetCore\.Identity\.EntityFrameworkCore", RegexOptions.IgnoreCase)]
    private static partial Regex IdentityPackage();

    public static IEnumerable<string> ClockViolations(string relativePath, string source) =>
        ClockCall().Matches(CodeText.StripCommentsAndStrings(source))
            .Select(m => $"{relativePath}: uses {Regex.Replace(m.Value, @"\s+", string.Empty)}; use IClock");

    public static IEnumerable<string> PasswordViolations(string relativePath, string source)
    {
        var code = CodeText.StripCommentsAndStrings(source);
        foreach (Match match in PasswordCode().Matches(code))
        {
            yield return $"{relativePath}: uses {match.Value} (no local accounts or passwords)";
        }
    }

    public static IEnumerable<string> RoleEndpointViolations(string relativePath, string source)
    {
        // Paths are string literals, so scan the original text but ignore comment-only lines.
        var withoutComments = Regex.Replace(source, @"^\s*//.*$", string.Empty, RegexOptions.Multiline);
        foreach (Match match in RoleEndpoint().Matches(withoutComments))
        {
            yield return $"{relativePath}: role endpoint {match.Value} (roles come only from Entra)";
        }
    }

    public static IEnumerable<string> PackageViolations(string relativePath, string projectXml)
    {
        foreach (Match match in CommercialUiPackage().Matches(projectXml))
        {
            yield return $"{relativePath}: commercial UI package {match.Value}";
        }

        foreach (Match match in IdentityPackage().Matches(projectXml))
        {
            yield return $"{relativePath}: ASP.NET Core Identity package {match.Value} (no local accounts)";
        }
    }

    /// <summary>More than five consecutive comment lines that look like code (end with ; { or }).</summary>
    public static IEnumerable<string> CommentedCodeViolations(string relativePath, string source)
    {
        var run = 0;
        var lineNumber = 0;
        foreach (var raw in source.Split('\n'))
        {
            lineNumber++;
            var line = raw.Trim();
            var isCodeLikeComment = line.StartsWith("//", StringComparison.Ordinal)
                                    && !line.StartsWith("///", StringComparison.Ordinal)
                                    && LooksLikeCode(line[2..].Trim());
            run = isCodeLikeComment ? run + 1 : 0;
            if (run == 6)
            {
                yield return $"{relativePath}:{lineNumber}: more than 5 consecutive lines of commented-out code";
            }
        }
    }

    private static bool LooksLikeCode(string text) =>
        text.EndsWith(';') || text.EndsWith('{') || text.EndsWith('}') || text.EndsWith(");", StringComparison.Ordinal);
}
