using System.Text.RegularExpressions;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The documentation is maintained as English/Chinese pairs, and the audit that produced this
/// test found four real drifts (a missing supported-format row, a condensed RAW section, two
/// packaging paragraphs and a stale claim that single-instance forwarding does not exist).
/// These checks catch the mechanical part of that drift without judging translated prose:
/// every relative link must resolve, every user-facing page must have its counterpart, and a
/// pair must keep the same top-level sections.
/// </summary>
public sealed partial class DocumentationTests
{
    /// <summary>Internal engineering notes that are deliberately English only.</summary>
    private static readonly string[] NoCounterpartRequired = ["optimization-backlog.md", "feature-backlog.md"];

    [Fact]
    public void Every_relative_link_resolves()
    {
        var failures = new List<string>();

        foreach (var file in UserFacingDocuments())
        {
            foreach (Match match in LinkPattern().Matches(File.ReadAllText(file)))
            {
                var target = match.Groups[1].Value.Trim();
                if (target.Length == 0 ||
                    target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith('#'))
                {
                    continue;
                }

                var path = target.Split('#')[0];
                if (path.Length == 0)
                {
                    continue;
                }

                var resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, path));
                if (!File.Exists(resolved) && !Directory.Exists(resolved))
                {
                    failures.Add($"{Path.GetFileName(file)}: {target}");
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Every_document_has_its_counterpart()
    {
        var directory = Path.Combine(RepositoryRoot(), "docs");
        var failures = new List<string>();

        foreach (var file in Directory.EnumerateFiles(directory, "*.md"))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".zh-CN.md", StringComparison.Ordinal))
            {
                var english = file[..^".zh-CN.md".Length] + ".md";
                if (!File.Exists(english))
                {
                    failures.Add($"{name}: missing the English page");
                }

                continue;
            }

            if (NoCounterpartRequired.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var chinese = file[..^".md".Length] + ".zh-CN.md";
            if (!File.Exists(chinese))
            {
                failures.Add($"{name}: missing the Chinese page");
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void A_pair_keeps_the_same_top_level_sections()
    {
        var directory = Path.Combine(RepositoryRoot(), "docs");
        var failures = new List<string>();

        foreach (var file in Directory.EnumerateFiles(directory, "*.zh-CN.md"))
        {
            var english = file[..^".zh-CN.md".Length] + ".md";
            if (!File.Exists(english))
            {
                continue;
            }

            var englishSections = CountTopLevelSections(english);
            var chineseSections = CountTopLevelSections(file);
            if (englishSections != chineseSections)
            {
                failures.Add(
                    $"{Path.GetFileName(english)}: {englishSections} sections, {Path.GetFileName(file)}: {chineseSections}");
            }
        }

        Assert.Empty(failures);
    }

    private static IEnumerable<string> UserFacingDocuments()
    {
        var root = RepositoryRoot();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md"))
        {
            yield return file;
        }

        yield return Path.Combine(root, "README.md");
        yield return Path.Combine(root, "README.zh-CN.md");
    }

    private static int CountTopLevelSections(string path) =>
        File.ReadAllLines(path).Count(line => line.StartsWith("## ", StringComparison.Ordinal));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AirGlance.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test binary.");
    }

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex LinkPattern();
}
