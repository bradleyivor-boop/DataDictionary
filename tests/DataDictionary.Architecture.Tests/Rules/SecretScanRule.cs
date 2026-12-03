using System.Text.Json;
using System.Text.RegularExpressions;

namespace DataDictionary.Architecture.Tests.Rules;

/// <summary>AT-ARCH-04 (D-17): an in-repo secret scan (the CI pipeline relies on GitHub secret scanning as well) and a check that appsettings files hold no keys.</summary>
internal static partial class SecretScanRule
{
    private static readonly (string Name, Regex Pattern)[] Patterns =
    [
        ("private key", PrivateKey()),
        ("AWS access key", AwsKey()),
        ("GitHub token", GitHubToken()),
        ("Slack token", SlackToken()),
        ("JWT", Jwt()),
        ("password or key in a connection string", ConnectionStringSecret()),
    ];

    [GeneratedRegex(@"-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----")]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"\bAKIA[0-9A-Z]{16}\b")]
    private static partial Regex AwsKey();

    [GeneratedRegex(@"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{36,}\b|\bgithub_pat_[A-Za-z0-9_]{20,}\b")]
    private static partial Regex GitHubToken();

    [GeneratedRegex(@"\bxox[baprs]-[A-Za-z0-9-]{10,}")]
    private static partial Regex SlackToken();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"\b(?:Password|Pwd|AccountKey|SharedAccessKey)\s*=\s*[^;\s""'<>$%]{3,}", RegexOptions.IgnoreCase)]
    private static partial Regex ConnectionStringSecret();

    [GeneratedRegex(@"password|pwd|secret|apikey|api_key|token|privatekey|accountkey|sharedaccesskey|clientsecret", RegexOptions.IgnoreCase)]
    private static partial Regex SecretLikeName();

    public static IEnumerable<string> Violations(string relativePath, string content)
    {
        foreach (var (name, pattern) in Patterns)
        {
            if (pattern.IsMatch(content))
            {
                yield return $"{relativePath}: looks like a {name}";
            }
        }

        if (Path.GetFileName(relativePath).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
            && relativePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var path in SecretLikeNonEmptyValues(content))
            {
                yield return $"{relativePath}: setting '{path}' has a value but its name suggests a secret";
            }
        }
    }

    private static List<string> SecretLikeNonEmptyValues(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return Walk(document.RootElement, string.Empty).ToList();
    }

    private static IEnumerable<string> Walk(JsonElement element, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var childPath = path.Length == 0 ? property.Name : $"{path}:{property.Name}";
                    if (property.Value.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(property.Value.GetString())
                        && SecretLikeName().IsMatch(property.Name))
                    {
                        yield return childPath;
                    }

                    foreach (var nested in Walk(property.Value, childPath))
                    {
                        yield return nested;
                    }
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var nested in Walk(item, $"{path}[{index++}]"))
                    {
                        yield return nested;
                    }
                }

                break;
        }
    }
}
