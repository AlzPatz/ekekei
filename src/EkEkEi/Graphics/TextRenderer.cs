using Yak2D;

namespace EkEkEi.Graphics;

/// <summary>
/// Draws BMFont text as textured yak2d draw requests in screen space, one quad per glyph, from a font's page 0 texture
/// (EkEkEi's fonts have one page). The layout is <see cref="TextLayout"/>.
/// </summary>
public sealed class TextRenderer(BitmapFont font, ITexture page)
{
    // Two triangles per quad over the corner order TL, TR, BL, BR.
    private static readonly int[] QuadIndices = [0, 1, 2, 2, 1, 3];
    private static readonly Colour White = new(1f, 1f, 1f, 1f);

    public BitmapFont Font => font;

    /// <summary>
    /// One line of <paramref name="text"/> centred on the GUI point (<paramref name="guiX"/>, <paramref name="guiY"/>)
    /// (top-left origin, y down), tinted <paramref name="colour"/>, into <paramref name="stage"/>.
    /// </summary>
    public void DrawCentredLine(
        IDrawing drawing, IDrawStage stage, string text, float guiX, float guiY, Colour colour, float depth = 0.5f)
    {
        foreach (var q in TextLayout.Centred(font, text, guiX, guiY))
        {
            var vertices = new[]
            {
                Vertex(q.TopLeft, q.U0, q.V0),
                Vertex(q.TopRight, q.U1, q.V0),
                Vertex(q.BottomLeft, q.U0, q.V1),
                Vertex(q.BottomRight, q.U1, q.V1),
            };

            drawing.Draw(stage, new DrawRequest
            {
                CoordinateSpace = CoordinateSpace.Screen,
                FillType = FillType.Textured,
                Vertices = vertices,
                Indices = QuadIndices,
                Colour = colour,
                Texture0 = page,
                Texture1 = null,
                TextureWrap0 = TextureCoordinateMode.None,
                TextureWrap1 = TextureCoordinateMode.None,
                Depth = depth,
                Layer = 0,
            });
        }
    }

    private static Vertex2D Vertex(System.Numerics.Vector2 position, float u, float v) => new()
    {
        Position = position,
        TexCoord0 = new System.Numerics.Vector2(u, v),
        TexCoord1 = new System.Numerics.Vector2(u, v),
        TexWeighting = 1f,
        Colour = White,
    };
}
