using EkEkEi.Engine;
using EkEkEi.Graphics;
using EkEkEi.Scenes;

namespace EkEkEi.Tests;

/// <summary>The one "click to play" line in minstrel_28, centred on the 800×800 picture.</summary>
public class ClickToPlayTextTests
{
    private static BitmapFont Font() => BitmapFont.Load(
        ClickToPlayScene.FontName, ClickToPlayScene.FontSize,
        Path.Combine(AppContext.BaseDirectory, EkEkEiApp.FontFile.Replace('/', Path.DirectorySeparatorChar)));

    [Fact]
    public void Scene_DrawsClickToPlay_InMinstrel28()
    {
        Assert.Equal("click to play", ClickToPlayScene.Text);
        Assert.Equal("minstrel_28", ClickToPlayScene.FontName);
        Assert.Equal("assets/fonts/minstrel_28.fnt", EkEkEiApp.FontFile);
        Assert.Equal("fonts/minstrel_28_0", EkEkEiApp.FontPageTexture);
    }

    [Fact]
    public void Minstrel28_HasOnePage_AndEveryCharacterOfTheLine()
    {
        var font = Font();

        Assert.Equal(1, font.PageCount);
        Assert.Equal("minstrel_28_0", font.PageTextureName(0));
        foreach (var c in ClickToPlayScene.Text)
        {
            Assert.True(font.TryGetGlyph(c, out var g), $"no glyph for '{c}'");
            Assert.Equal(0, g!.Page);
        }
    }

    [Fact]
    public void Line_IsCentredOnThePicture()
    {
        var font = Font();
        var quads = TextLayout.Centred(font, ClickToPlayScene.Text, CoordinateHelper.HalfWidth, CoordinateHelper.HalfHeight);

        // One quad per visible glyph (the two spaces have no pixels).
        Assert.Equal(ClickToPlayScene.Text.Count(c => c != ' '), quads.Count);

        // The pen run (sum of xadvance) is centred on screen x = 0 to within the half pixel lost to flooring.
        var advance = TextLayout.Advance(font, ClickToPlayScene.Text);
        var penStart = MathF.Floor(CoordinateHelper.HalfWidth - (advance / 2f)) - CoordinateHelper.HalfWidth;
        Assert.InRange(penStart + (advance / 2f), -0.5f, 0.5f);

        // Everything is inside the 800x800 picture and straddles its centre line in y (screen: centre origin, y up).
        var minX = quads.Min(q => q.TopLeft.X);
        var maxX = quads.Max(q => q.TopRight.X);
        var maxY = quads.Max(q => q.TopLeft.Y);
        var minY = quads.Min(q => q.BottomLeft.Y);
        Assert.True(minX < 0f && maxX > 0f, $"x {minX}..{maxX}");
        Assert.True(minY < 0f && maxY > 0f, $"y {minY}..{maxY}");
        Assert.All(quads, q =>
        {
            Assert.InRange(q.TopLeft.X, -400f, 400f);
            Assert.InRange(q.BottomRight.X, -400f, 400f);
            Assert.InRange(q.TopLeft.Y, -400f, 400f);
            Assert.InRange(q.BottomRight.Y, -400f, 400f);
            // y up: the top edge is above the bottom edge; uvs are top-left origin.
            Assert.True(q.TopLeft.Y > q.BottomLeft.Y);
            Assert.True(q.U1 > q.U0 && q.V1 > q.V0);
        });
    }

    [Fact]
    public void SplashAndMain_DrawNothing()
    {
        var list = EkEkEiApp.CreateScenes();

        // A null drawing service would throw if either scene drew; they don't touch the context at all.
        list[1].Draw(new SceneDrawContext(null!, null!, null));
        list[2].Draw(new SceneDrawContext(null!, null!, null));
        // Clicktoplay without a text renderer (before resources) draws nothing either.
        list[0].Draw(new SceneDrawContext(null!, null!, null));
    }
}
