using System.Text.RegularExpressions;

namespace EkEkEi.Tests;

/// <summary>Every image the README references (markdown or &lt;img src&gt;) is a relative path that exists in the repo.</summary>
public class ReadmeImageTests
{
    private static readonly Regex MarkdownImage = new(@"!\[[^\]]*\]\(\s*([^)\s]+)", RegexOptions.Compiled);
    private static readonly Regex HtmlImage = new(@"<img\b[^>]*\bsrc\s*=\s*""([^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Fact]
    public void Readme_EveryImagePathExists()
    {
        var root = RepoRoot.Find();
        var readme = File.ReadAllText(Path.Combine(root, "README.md"));

        var paths = MarkdownImage.Matches(readme).Select(m => m.Groups[1].Value)
            .Concat(HtmlImage.Matches(readme).Select(m => m.Groups[1].Value))
            .ToList();

        Assert.NotEmpty(paths);
        foreach (var path in paths)
        {
            Assert.False(path.Contains("://") || Path.IsPathRooted(path), $"not relative: {path}");
            Assert.True(File.Exists(Path.Combine(root, path)), $"missing: {path}");
        }
    }

    [Fact]
    public void Readme_ScreenshotsSection_ShippedBeforeIntended_BeforeControls()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "README.md"));

        var section = readme.IndexOf("## Screenshots", StringComparison.Ordinal);
        var controls = readme.IndexOf("## Controls", StringComparison.Ordinal);
        Assert.True(section >= 0 && controls > section, "Screenshots must come before Controls");

        var order = new[]
        {
            "docs/screenshots/shipped-spawn.png",
            "docs/screenshots/shipped-corridor.png",
            "docs/screenshots/intended-spawn.png",
            "docs/screenshots/intended-rings.png",
        }.Select(p => readme.IndexOf(p, StringComparison.Ordinal)).ToList();

        Assert.All(order, i => Assert.True(i > section && i < controls));
        Assert.Equal(order.OrderBy(i => i), order);
    }
}
