using System.Text.RegularExpressions;

namespace DataDictionary.Architecture.Tests.Rules;

internal static partial class CodeText
{
    /// <summary>Removes comments and string literals so rules only see executable code.</summary>
    public static string StripCommentsAndStrings(string source)
    {
        var withoutBlockComments = BlockComment().Replace(source, " ");
        var withoutLineComments = LineComment().Replace(withoutBlockComments, string.Empty);
        var withoutVerbatim = VerbatimString().Replace(withoutLineComments, "\"\"");
        return RegularString().Replace(withoutVerbatim, "\"\"");
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockComment();

    [GeneratedRegex(@"//[^\r\n]*")]
    private static partial Regex LineComment();

    [GeneratedRegex("@\"(?:[^\"]|\"\")*\"")]
    private static partial Regex VerbatimString();

    [GeneratedRegex("\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"")]
    private static partial Regex RegularString();
}
