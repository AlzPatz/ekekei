using System.Text.Json;

namespace EkEkEi.Tests;

/// <summary>
/// The build output's assets folder holds exactly the five files the app csproj links from legacy/ (the test project
/// gets them through its reference to the app project, at the same relative paths).
/// </summary>
public class AssetOutputTests
{
    private static readonly string[] Expected =
    [
        "data/test_03.ekl",
        "fonts/minstrel_28.fnt",
        "fonts/minstrel_28_0.png",
        "textures/system/noise.png",
        "textures/system/shock.png",
    ];

    [Fact]
    public void OutputAssets_AreExactlyTheFiveLinkedFiles()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "assets");
        Assert.True(Directory.Exists(root), root);

        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(Expected, files);
    }

    [Fact]
    public void OutputAssets_AreByteCopiesOfTheLegacyFiles()
    {
        var legacy = Path.Combine(RepoRoot.Find(), "legacy", "altplayground.xyz", "assets");
        foreach (var relative in Expected)
        {
            var native = relative.Replace('/', Path.DirectorySeparatorChar);
            Assert.Equal(
                File.ReadAllBytes(Path.Combine(legacy, native)),
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", native)));
        }
    }

    [Fact]
    public void AppAssetPaths_PointAtTheLinkedFiles()
    {
        string Under(string relative) =>
            Path.Combine(AppContext.BaseDirectory, relative.Replace('/', Path.DirectorySeparatorChar));

        Assert.True(File.Exists(Under(EkEkEiApp.TextureFolderRoot + "/" + EkEkEiApp.NoiseTexture + ".png")));
        Assert.True(File.Exists(Under(EkEkEiApp.TextureFolderRoot + "/" + EkEkEiApp.ShockTexture + ".png")));
        Assert.True(File.Exists(Under(EkEkEiApp.TextureFolderRoot + "/" + EkEkEiApp.FontPageTexture + ".png")));
        Assert.True(File.Exists(Under(EkEkEiApp.FontFile)));
        Assert.True(File.Exists(Under(EkEkEiApp.LevelFile)));
        Assert.True(Directory.Exists(Under(EkEkEiApp.FontFolder)));
    }

    [Fact]
    public void Level_ParsesAsJson()
    {
        using var level = EkEkEiApp.LoadLevel(AppContext.BaseDirectory);

        Assert.Equal(JsonValueKind.Object, level.RootElement.ValueKind);
        Assert.Equal(256, level.RootElement.GetProperty("ArraySize").GetInt32());
    }
}
