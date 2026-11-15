namespace EkEkEi.Graphics;

/// <summary>
/// The CPU twin of the full-screen passes 5-7 of <c>graphicsObject.render</c>
/// (<c>legacy/altplayground.xyz/js/engine/e_graphics.js:1312-1318</c>): the ALT feedback blend
/// (<c>Shaders/altBlend.glsl</c>), the OFFS warp view section (<c>Shaders/warpView.glsl</c>) and the post-process
/// (<c>Shaders/postProcess.glsl</c>). Every shader cites the member it mirrors. All values are doubles; uvs are top-down
/// (v = 0 at the image's top row, as the readback and spikes/YakFit/FIT.md "Top-down uv" see images) unless a member
/// says it is GL bottom-up. The original's uvs and uniform shifts are GL bottom-up, so in top-down terms the y of a
/// shift is negated (FIT.md item 5).
/// <para>
/// Reduced per-frame model (ticket P8b), with the WebGL blend over each pass's (0, 0, 0, 1) clear folded in (FIT.md item
/// 3, row 5): ALT = Fold(clamp(0.8·LEVEL + 0.93·ALT_prev(p + shift))); OFFS = Fold(ALT(view_uv + warp));
/// screen = c.rgb·c.a with c = clamp(0.8·(0.36·avg8(OFFS) + 0.4·noise)), opaque (Q14).
/// </para>
/// </summary>
public static class ScreenPassMath
{
    /// <summary><c>blur</c> (e_graphics.js:232), the post-process <c>params.blur</c>.</summary>
    public const double Blur = 0.6;

    /// <summary><c>warpFactor</c> (e_graphics.js:233), the OFFS pass's <c>uWarpFactor</c>.</summary>
    public const double WarpFactor = 0.02;

    /// <summary>ALT and LEVEL edge: r = 800 + 2·256 (e_graphics.js:81, :375).</summary>
    public const int AltSize = RenderPipeline.RenderAreaSize;

    /// <summary>OFFS and the game picture: v = 800 (e_graphics.js:369).</summary>
    public const int OffsSize = 800;

    /// <summary>
    /// The view window's near edge in ALT uv: <c>scale_renderSurfaceBorder / r_width</c> = 256/1312 (e_graphics.js:1065).
    /// The window is symmetric, so it is the same in GL and top-down uv.
    /// </summary>
    public const double ViewBorderUv = 256.0 / 1312.0;

    /// <summary>The view window's span in ALT uv: x1 − x0 = 800/1312 (e_graphics.js:1065-1066).</summary>
    public const double ViewSpanUv = 800.0 / 1312.0;

    /// <summary>levelBlend.frag:17, 19: the weight of the new LEVEL frame.</summary>
    public const double NewWeight = 0.8;

    /// <summary>levelBlend.frag:19: the weight of the previous ALT frame.</summary>
    public const double OldWeight = 0.93;

    /// <summary>
    /// The post-process alpha with opaque OFFS: 0.8·(0.6·0.6·1 + 0.4·1) = 0.608 (postProcess.frag:60, Q14). The player saw
    /// rgb·0.608 (the premultiplied canvas over a black page).
    /// </summary>
    public const double OpaqueScreenAlpha = 0.608;

    /// <summary>An rgba colour in [0, 1] (or unclamped where a member says so).</summary>
    public readonly record struct Rgba(double R, double G, double B, double A)
    {
        public static Rgba operator +(Rgba x, Rgba y) => new(x.R + y.R, x.G + y.G, x.B + y.B, x.A + y.A);

        public static Rgba operator *(double k, Rgba x) => new(k * x.R, k * x.G, k * x.B, k * x.A);
    }

    /// <summary>
    /// <c>uShift</c> of the ALT pass: ((camera − camera_last)·zoom / r) per axis (e_graphics.js:1534-1535), in GL
    /// bottom-up uv. The top-down shift is (x, −y). camera_last is the render side's own, stored after the frame
    /// (:1331-1332), never <c>EkCore.CameraLastX/Y</c> (which equal the camera by render time).
    /// </summary>
    public static (double X, double Y) AltShift(
        double camX, double camY, double camLastX, double camLastY, double zoom = 1.0, double r = AltSize) =>
        ((camX - camLastX) * zoom / r, (camY - camLastY) * zoom / r);

    /// <summary>
    /// levelBlend.frag:16: the shifted coordinate has left the image. The same test in GL and top-down uv (the flip maps
    /// [0, 1] onto itself), and on the unclamped coordinate.
    /// </summary>
    public static bool IsOffEdge(double u, double v) => u < 0.0 || u > 1.0 || v < 0.0 || v > 1.0;

    /// <summary>Clamps every channel to [0, 1] (the UNORM target clamps the fragment before blending).</summary>
    public static Rgba Clamp01(Rgba c) => new(Math.Clamp(c.R, 0, 1), Math.Clamp(c.G, 0, 1), Math.Clamp(c.B, 0, 1), Math.Clamp(c.A, 0, 1));

    /// <summary>
    /// The WebGL blend <c>SRC_ALPHA, ONE_MINUS_SRC_ALPHA</c> on all four channels (e_graphics.js:465) of
    /// <paramref name="c"/> over the pass's (0, 0, 0, 1) clear: (rgb·a, a² + 1 − a), after clamping c to [0, 1]
    /// (FIT.md item 3).
    /// </summary>
    public static Rgba Fold(Rgba c)
    {
        var k = Clamp01(c);
        return new Rgba(k.R * k.A, k.G * k.A, k.B * k.A, (k.A * k.A) + 1.0 - k.A);
    }

    /// <summary>
    /// The ALT pass (levelBlend.frag:16-19, FIT.md row 5): Fold(clamp(0.8·level + 0.93·prev)), or Fold(clamp(0.8·level))
    /// when the shifted coordinate is off the image. On the first frame prev is zeros (Q17).
    /// </summary>
    public static Rgba AltBlend(Rgba level, Rgba prev, bool offEdge) =>
        Fold(offEdge ? NewWeight * level : (NewWeight * level) + (OldWeight * prev));

    /// <summary>CLAMP_TO_EDGE as a uv clamp to the outer texel centres, [0.5/size, 1 − 0.5/size] (FIT.md item 4).</summary>
    public static double ClampToEdge(double u, double size) => Math.Clamp(u, 0.5 / size, 1.0 - (0.5 / size));

    /// <summary>GL <c>MIRRORED_REPEAT</c> on a uv: 1 − |mod(u, 2) − 1|, with GLSL's mod (u − 2·floor(u/2)).</summary>
    public static double MirrorRepeat(double u)
    {
        var m = u - (2.0 * Math.Floor(u / 2.0));
        return 1.0 - Math.Abs(m - 1.0);
    }

    /// <summary>
    /// The eight blur taps of postProcess.frag:50-57 in texels (units of 1/800): ±x, ±y and the four diagonals, with no
    /// centre tap. The set is symmetric in y, so it is the same in GL and top-down uv.
    /// </summary>
    public static readonly (int X, int Y)[] BlurTapOffsets =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
    };

    /// <summary>
    /// One blur tap's uv: <paramref name="t"/> + offset/800 per axis, clamped to the edge of the 800² OFFS
    /// (postProcess.frag:15-16, 50-57; CLAMP_TO_EDGE by hand).
    /// </summary>
    public static (double U, double V) BlurTapUv(double u, double v, (int X, int Y) offset) =>
        (ClampToEdge(u + (offset.X / (double)OffsSize), OffsSize), ClampToEdge(v + (offset.Y / (double)OffsSize), OffsSize));

    /// <summary>
    /// The post-process colour before the opaque compose (postProcess.frag:46-60): with <paramref name="avg8"/> the mean
    /// of the eight taps, col = 8·avg8·(blur/8) = 0.6·avg8 and c = clamp(0.8·(0.6·col + 0.4·(n, n, n, 1))).
    /// </summary>
    public static Rgba PostProcess(Rgba avg8, double noise)
    {
        var col = Blur * avg8;
        return Clamp01(0.8 * ((0.6 * col) + (0.4 * new Rgba(noise, noise, noise, 1.0))));
    }

    /// <summary>
    /// What reaches the screen (Q14): the canvas is premultiplied with a = c.a² + 1 − c.a over a black page, so the
    /// player saw the stored c.rgb·c.a; the port writes it opaque, (c.rgb·c.a, 1).
    /// </summary>
    public static Rgba Screen(Rgba c)
    {
        var folded = Fold(c);
        return new Rgba(folded.R, folded.G, folded.B, 1.0);
    }

    /// <summary>
    /// The OFFS pass's view uv into ALT for the output uv <paramref name="t"/> (0..1): x0 + t·(x1 − x0)
    /// (vertexBuffer_QuadWarpEffect, e_graphics.js:1065-1081).
    /// </summary>
    public static double ViewUv(double t) => ViewBorderUv + (t * ViewSpanUv);

    /// <summary>
    /// warpEffect.frag:14-16: (WARP.gb − 0.5)·2·warpFactor, in GL bottom-up uv; the top-down shift is (x, −y).
    /// </summary>
    public static (double X, double Y) WarpShift(double g, double b) =>
        ((g - 0.5) * 2.0 * WarpFactor, (b - 0.5) * 2.0 * WarpFactor);
}
