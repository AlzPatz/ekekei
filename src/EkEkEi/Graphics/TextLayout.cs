using System.Numerics;
using EkEkEi.Engine;

namespace EkEkEi.Graphics;

/// <summary>
/// One glyph's quad in yak2d screen space (centre origin, y up, 800×800) with its page UVs (top-left origin).
/// </summary>
public readonly record struct GlyphQuad(
    Vector2 TopLeft,
    Vector2 TopRight,
    Vector2 BottomLeft,
    Vector2 BottomRight,
    float U0,
    float V0,
    float U1,
    float V1,
    int Page);

/// <summary>
/// Lays out one line of BMFont text. Pure: no yak2d types, so the centring is testable without a GPU.
/// </summary>
public static class TextLayout
{
    /// <summary>The summed xadvance of <paramref name="text"/> (missing glyphs measure as the '#' fallback).</summary>
    public static int Advance(BitmapFont font, string text)
    {
        var total = 0;
        foreach (var c in text)
        {
            total += GlyphFor(font, c).XAdvance;
        }

        return total;
    }

    /// <summary>
    /// The quads of one line centred on the GUI point (<paramref name="guiX"/>, <paramref name="guiY"/>) (top-left
    /// origin, y down): the pen starts at guiX − advance/2, rounded down to a whole pixel, and the line's top is
    /// guiY − size/2, so the line sits centred on the point in both axes. Each glyph's box is (pen + xoffset,
    /// top + yoffset) by width × height in GUI pixels, converted to screen space with
    /// <see cref="CoordinateHelper.GuiToScreen(float, float)"/>. Whitespace and glyphs with no pixels give no quad.
    /// </summary>
    public static IReadOnlyList<GlyphQuad> Centred(BitmapFont font, string text, float guiX, float guiY)
    {
        var quads = new List<GlyphQuad>();
        var pen = MathF.Floor(guiX - (Advance(font, text) / 2f));
        var top = MathF.Floor(guiY - (font.Size / 2f));
        foreach (var c in text)
        {
            var g = GlyphFor(font, c);
            // minstrel_28's space is a 3×1 box (minstrel_28.fnt line 5) with nothing to show: whitespace only advances.
            if (!char.IsWhiteSpace(c) && g.Width > 0 && g.Height > 0)
            {
                var x0 = pen + g.XOffset;
                var y0 = top + g.YOffset;
                var x1 = x0 + g.Width;
                var y1 = y0 + g.Height;
                quads.Add(new GlyphQuad(
                    CoordinateHelper.GuiToScreen(x0, y0),
                    CoordinateHelper.GuiToScreen(x1, y0),
                    CoordinateHelper.GuiToScreen(x0, y1),
                    CoordinateHelper.GuiToScreen(x1, y1),
                    g.U0,
                    g.V0,
                    g.U1,
                    g.V1,
                    g.Page));
            }

            pen += g.XAdvance;
        }

        return quads;
    }

    private static Glyph GlyphFor(BitmapFont font, char c) => font.TryGetGlyph(c, out var g) ? g : font.Fallback;
}
