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
            "docs/screenshots/shipped-walls.png",
            "docs/screenshots/shipped-corridor.png",
            "docs/screenshots/intended-player.png",
            "docs/screenshots/intended-rings.png",
        }.Select(p => readme.IndexOf(p, StringComparison.Ordinal)).ToList();

        Assert.All(order, i => Assert.True(i > section && i < controls));
        Assert.Equal(order.OrderBy(i => i), order);
    }

    /// <summary>The post-intro shots are byte-identical to asset a-df0ba4e09e982170 (no re-encode or resize).</summary>
    [Theory]
    [InlineData("docs/screenshots/shipped-walls.png", "3fd3f02bcb417a3974da4f9f1cfc67ded62211f9961432d4c623f55fe3cf33c1")]
    [InlineData("docs/screenshots/intended-player.png", "9e126070e0fe7d77409cf5c182c6808e693d59cfb4de1a80f2547dc6a9d2f40e")]
    public void Screenshot_MatchesAssetSha256(string path, string expectedSha256)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepoRoot.Find(), path));
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.Equal(expectedSha256, actual);
    }
}
