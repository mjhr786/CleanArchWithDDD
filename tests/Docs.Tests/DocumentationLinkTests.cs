using System.Text.RegularExpressions;

namespace Docs.Tests;

/// <summary>
/// Rule (a): every relative link in the documentation points at a file or folder that exists.
/// See docs/12-keeping-docs-honest.md.
/// </summary>
public partial class DocumentationLinkTests
{
    [Fact]
    public void The_corpus_is_not_empty_so_the_tests_cannot_pass_vacuously()
    {
        MarkdownCorpus.Files().Should().HaveCountGreaterThan(40);
        MarkdownCorpus.Files().Should().Contain(path => path.EndsWith("README.md", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_relative_link_resolves_to_an_existing_file_or_folder()
    {
        var broken = new List<string>();

        foreach (var file in MarkdownCorpus.Files())
        {
            var text = MarkdownCorpus.WithoutCodeFences(File.ReadAllText(file));
            foreach (var link in LinksIn(text))
            {
                if (!Resolves(file, link.Target))
                {
                    broken.Add($"{MarkdownCorpus.Relative(file)}:{link.Line} -> {link.Target}");
                }
            }
        }

        broken.Should().BeEmpty("a doc that links to a missing file is a doc that has drifted from the code:\n" + string.Join('\n', broken));
    }

    [Fact]
    public void Every_heading_anchor_in_a_link_exists_in_the_target_document()
    {
        var broken = new List<string>();

        foreach (var file in MarkdownCorpus.Files())
        {
            var text = MarkdownCorpus.WithoutCodeFences(File.ReadAllText(file));
            foreach (var link in LinksIn(text).Where(link => link.Anchor is not null))
            {
                var target = link.Target.Length == 0 ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, link.Target));
                if (!target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                {
                    continue; // links into source files (#L10) are not heading anchors; missing files are reported by the other test
                }

                if (!Anchors(target).Contains(link.Anchor!))
                {
                    broken.Add($"{MarkdownCorpus.Relative(file)}:{link.Line} -> {link.Target}#{link.Anchor}");
                }
            }
        }

        broken.Should().BeEmpty(string.Join('\n', broken));
    }

    [Fact]
    public void Link_extraction_finds_links_and_ignores_external_ones_and_code_fences()
    {
        const string sample = "See [a](x/y.md) and [b](https://example.com) and [c](#top) and [d](z.md#part).\n```\n[e](ghost.md)\n```\n";

        var links = LinksIn(MarkdownCorpus.WithoutCodeFences(sample)).ToList();

        links.Select(link => link.Target).Should().Equal("x/y.md", "", "z.md");
    }

    [Fact]
    public void A_missing_target_is_reported_as_unresolved()
    {
        Resolves(Path.Combine(MarkdownCorpus.Root, "docs", "README.md"), "no-such-file.md").Should().BeFalse();
        Resolves(Path.Combine(MarkdownCorpus.Root, "docs", "README.md"), "08-decision-records/README.md").Should().BeTrue();
    }

    private static bool Resolves(string fromFile, string target)
    {
        if (target.Length == 0)
        {
            return true; // a pure "#anchor" link points inside the same file
        }

        var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(fromFile)!, Uri.UnescapeDataString(target)));
        return File.Exists(path) || Directory.Exists(path);
    }

    private sealed record Link(string Target, string? Anchor, int Line);

    private static IEnumerable<Link> LinksIn(string text)
    {
        foreach (Match match in MarkdownLink().Matches(text))
        {
            var raw = match.Groups["target"].Value.Trim();
            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hash = raw.IndexOf('#', StringComparison.Ordinal);
            var target = hash >= 0 ? raw[..hash] : raw;
            var anchor = hash >= 0 ? raw[(hash + 1)..] : null;
            yield return new Link(target, anchor, MarkdownCorpus.LineOf(text, match.Index));
        }
    }

    /// <summary>GitHub-style heading anchors: lower case, punctuation removed, spaces to dashes.</summary>
    private static HashSet<string> Anchors(string markdownFile) =>
        File.ReadAllLines(markdownFile)
            .Where(line => line.StartsWith('#'))
            .Select(line => line.TrimStart('#').Trim().ToLowerInvariant())
            .Select(heading => NonAnchorChar().Replace(heading, string.Empty).Replace(' ', '-'))
            .ToHashSet(StringComparer.Ordinal);

    // [text](target) where target has no spaces; images and reference definitions are not used in this repo.
    [GeneratedRegex(@"\[[^\]\n]*\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"[^\p{L}\p{N}\s-]", RegexOptions.CultureInvariant)]
    private static partial Regex NonAnchorChar();
}
