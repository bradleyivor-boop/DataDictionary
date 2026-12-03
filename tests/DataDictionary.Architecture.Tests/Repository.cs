namespace DataDictionary.Architecture.Tests;

/// <summary>Locates the repository and lists its text files, skipping build output and tooling folders.</summary>
internal static class Repository
{
    private static readonly string[] SkippedFolders = ["bin", "obj", ".git", ".vs", "artifacts", "TestResults", "node_modules"];

    private static readonly string[] TextExtensions =
    [
        ".cs", ".razor", ".json", ".md", ".yml", ".yaml", ".ps1", ".props", ".csproj", ".slnx",
        ".bicep", ".bicepparam", ".txt", ".config", ".xml", ".editorconfig",
    ];

    public static string Root { get; } = FindRoot();

    public static IEnumerable<string> TextFiles() =>
        Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Where(path => !IsSkipped(path))
            .Where(path => TextExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                           || Path.GetFileName(path) == ".editorconfig")
            .Where(path => !Path.GetFileName(path).Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<string> CSharpFiles(string folder) =>
        Directory.EnumerateFiles(Path.Combine(Root, folder), "*.cs", SearchOption.AllDirectories).Where(path => !IsSkipped(path));

    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static bool IsSkipped(string path) =>
        Relative(path).Split('/').Any(segment => SkippedFolders.Contains(segment, StringComparer.OrdinalIgnoreCase));

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DataDictionary.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (DataDictionary.slnx) not found.");
    }
}
