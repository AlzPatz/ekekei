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
    public void Readme_ScreenshotsSection_IsTheEightShotsInOrder_BeforeControls()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "README.md"));

        var section = readme.IndexOf("## Screenshots", StringComparison.Ordinal);
        var controls = readme.IndexOf("## Controls", StringComparison.Ordinal);
        Assert.True(section >= 0 && controls > section, "Screenshots must come before Controls");

        var shots = Enumerable.Range(1, 8).Select(n => $"docs/screenshots/ekekei-{n}.png").ToArray();
        foreach (var shot in shots)
        {
            var i = readme.IndexOf(shot, StringComparison.Ordinal);
            Assert.True(i > section && i < controls, $"not in Screenshots: {shot}");
        }

        // README order is ekekei-1 … ekekei-8 and nothing else is referenced.
        var referenced = HtmlImage.Matches(readme).Cast<Match>()
            .Concat(MarkdownImage.Matches(readme).Cast<Match>())
            .OrderBy(m => m.Index)
            .Select(m => m.Groups[1].Value);
        Assert.Equal(shots, referenced);
    }

    [Fact]
    public void ScreenshotsFolder_HoldsExactlyTheEightShots()
    {
        var dir = Path.Combine(RepoRoot.Find(), "docs", "screenshots");
        var names = Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(
            Enumerable.Range(1, 8).Select(n => $"ekekei-{n}.png"),
            names);
    }

    /// <summary>The shots are byte-identical to asset a-8835a15411a4c7b2 (no re-encode or resize).</summary>
    [Theory]
    [InlineData("docs/screenshots/ekekei-1.png", "c2573270bdf0bea13683bb4514018c6b6ba75c111e08a0cffaaad3ce3dc9f891")]
    [InlineData("docs/screenshots/ekekei-2.png", "c8805f4fbb299051a04c235f426a7e6d67d1f8fba2de6858d5a8658a995aa1cf")]
    [InlineData("docs/screenshots/ekekei-3.png", "a0c637c11ea9045acf0e78d90df418a3cb6fd0568579a22536e87d6c809c174c")]
    [InlineData("docs/screenshots/ekekei-4.png", "c149dcba470be9dfcb3b1483b9792760e6b92f3679bb9801a68658150b406399")]
    [InlineData("docs/screenshots/ekekei-5.png", "56ec7c55c989179e280a2debe6e95c274362a0e547595435ec2da2bd34b104fb")]
    [InlineData("docs/screenshots/ekekei-6.png", "cc12ea8c590cc32afa5a7744abc7ab643ff612a1bf3b56ccfdf6fda07b63ed3e")]
    [InlineData("docs/screenshots/ekekei-7.png", "5b45fd9cb58c9385945ced152e592b21bf9e05d034387b54fe005c0f03af22fb")]
    [InlineData("docs/screenshots/ekekei-8.png", "9f0dc6f814411f02a0fcec6264f8c5e9e11b2dc1b8577730d0f2736267414b9c")]
    public void Screenshot_MatchesAssetSha256(string path, string expectedSha256)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepoRoot.Find(), path));
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.Equal(expectedSha256, actual);
    }
}
