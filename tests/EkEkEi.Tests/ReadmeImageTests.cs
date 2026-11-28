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
    public void Readme_ScreenshotsSection_IsTheFourIntendedShots_BeforeControls()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "README.md"));

        var section = readme.IndexOf("## Screenshots", StringComparison.Ordinal);
        var controls = readme.IndexOf("## Controls", StringComparison.Ordinal);
        Assert.True(section >= 0 && controls > section, "Screenshots must come before Controls");

        var shots = new[]
        {
            "docs/screenshots/intended-ring.png",
            "docs/screenshots/intended-junction.png",
            "docs/screenshots/intended-dot.png",
            "docs/screenshots/intended-rays.png",
        };
        foreach (var shot in shots)
        {
            var i = readme.IndexOf(shot, StringComparison.Ordinal);
            Assert.True(i > section && i < controls, $"not in Screenshots: {shot}");
        }

        var referenced = HtmlImage.Matches(readme).Select(m => m.Groups[1].Value)
            .Concat(MarkdownImage.Matches(readme).Select(m => m.Groups[1].Value))
            .OrderBy(p => p, StringComparer.Ordinal);
        Assert.Equal(shots.OrderBy(p => p, StringComparer.Ordinal), referenced);
    }

    [Fact]
    public void ScreenshotsFolder_HoldsExactlyTheFourIntendedShots()
    {
        var dir = Path.Combine(RepoRoot.Find(), "docs", "screenshots");
        var names = Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(
            new[] { "intended-dot.png", "intended-junction.png", "intended-rays.png", "intended-ring.png" },
            names);
    }

    /// <summary>The shots are byte-identical to asset a-22f0307aed3bb0e8 (no re-encode or resize).</summary>
    [Theory]
    [InlineData("docs/screenshots/intended-ring.png", "3cd8f8e43888796341ab45222017766af7051950e9b8957deb4e773db99fc874")]
    [InlineData("docs/screenshots/intended-junction.png", "5c4efc3e9e9a04031ca4b27da6e7a6da3e77795c26097dbbb2c966bc17c4438c")]
    [InlineData("docs/screenshots/intended-dot.png", "8ba2b370e8e21df164256940ddcb88e3b270745aa2cd8d677e4c4afdb87d6dae")]
    [InlineData("docs/screenshots/intended-rays.png", "345663c273162a56bb80747cff5535ab59f5827847334a2d4f640de451d57d8c")]
    public void Screenshot_MatchesAssetSha256(string path, string expectedSha256)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepoRoot.Find(), path));
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.Equal(expectedSha256, actual);
    }
}
