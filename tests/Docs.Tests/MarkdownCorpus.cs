using System.Text.RegularExpressions;

namespace Docs.Tests;

/// <summary>
/// Finds the repository root and reads the documentation files. Fenced code blocks are blanked out first: a link or a type name
/// inside an example (including one that shows a BROKEN link on purpose) is not a claim about the repository.
/// </summary>
internal static partial class MarkdownCorpus
{
    public static string Root { get; } = FindRoot();

    /// <summary>The root README, CLAUDE.md and every .md under /docs.</summary>
    public static IReadOnlyList<string> Files() =>
        new[] { Path.Combine(Root, "README.md"), Path.Combine(Root, "CLAUDE.md") }
            .Concat(Directory.GetFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories))
            .Where(File.Exists)
            .Order(StringComparer.Ordinal)
            .ToList();

    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    /// <summary>The markdown text with every fenced code block replaced by blank lines (line numbers stay correct).</summary>
    public static string WithoutCodeFences(string markdown) =>
        CodeFence().Replace(markdown, match => new string('\n', match.Value.Count(c => c == '\n')));

    public static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CleanArchWithDDD.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find CleanArchWithDDD.sln above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"^(```|~~~).*?^\1[^\n]*$", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeFence();
}
