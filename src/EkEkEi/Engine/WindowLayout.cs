using System.Numerics;

namespace EkEkEi.Engine;

/// <summary>
/// How the 800×800 game picture sits in a window of <paramref name="WindowWidth"/>×<paramref name="WindowHeight"/>
/// pixels: a centred square viewport at (<paramref name="X"/>, <paramref name="Y"/>) of
/// <paramref name="W"/>×<paramref name="H"/>, with black bars on the extra axis only, and the whole-number prescale
/// <paramref name="N"/> (the intermediate target is 800N×800N, copied nearest-pixel, then bilinear to the viewport:
/// "sharp bilinear", as runny). Pure: ints and <see cref="Vector2"/> only.
/// </summary>
public sealed record WindowLayout(int WindowWidth, int WindowHeight, int X, int Y, int W, int H, int N)
{
    /// <summary>Height kept free for the window's title bar when picking the default size.</summary>
    public const int TitleBarAllowance = 64;

    /// <summary>
    /// The smallest window width a drag can reach, in SDL window units: half the 800-wide game, so a corner drag can't
    /// collapse the window to nothing.
    /// </summary>
    public const int MinWindowWidth = 400;

    /// <summary>The smallest window height a drag can reach: half the 800-high game.</summary>
    public const int MinWindowHeight = 400;

    private const int GameWidth = (int)CoordinateHelper.Width;
    private const int GameHeight = (int)CoordinateHelper.Height;

    public int IntermediateWidth => GameWidth * N;

    public int IntermediateHeight => GameHeight * N;

    /// <summary>The square fit of the game into a window; sizes below 1 are treated as 1.</summary>
    public static WindowLayout Fit(int windowW, int windowH)
    {
        windowW = Math.Max(1, windowW);
        windowH = Math.Max(1, windowH);
        var scale = Math.Min(windowW / (double)GameWidth, windowH / (double)GameHeight);
        var w = Math.Max(1, (int)Math.Round(GameWidth * scale, MidpointRounding.AwayFromZero));
        var h = Math.Max(1, (int)Math.Round(GameHeight * scale, MidpointRounding.AwayFromZero));
        var n = Math.Max(1, (int)Math.Floor(scale));
        return new WindowLayout(windowW, windowH, (windowW - w) / 2, (windowH - h) / 2, w, h, n);
    }

    /// <summary>
    /// A window pixel (top-left origin) to a game pixel (800×800, top-left origin). <c>Inside</c> is false in the bars
    /// and anywhere outside the viewport.
    /// </summary>
    public (Vector2 Game, bool Inside) WindowToGame(Vector2 windowPx)
    {
        var game = new Vector2(
            (windowPx.X - X) * CoordinateHelper.Width / W,
            (windowPx.Y - Y) * CoordinateHelper.Height / H);
        var inside = game.X >= 0f && game.X < CoordinateHelper.Width && game.Y >= 0f && game.Y < CoordinateHelper.Height;
        return (game, inside);
    }

    /// <summary>
    /// The largest whole multiple of 800×800 that fits a monitor's usable area, allowing
    /// <see cref="TitleBarAllowance"/> for the title bar; at least 1.
    /// </summary>
    public static int DefaultScale(int usableW, int usableH) =>
        Math.Max(1, (int)Math.Floor(Math.Min(
            usableW / (double)GameWidth,
            (usableH - TitleBarAllowance) / (double)GameHeight)));

    /// <summary>
    /// The intersection of a display's usable area with its full bounds (both X, Y, W, H), or the display bounds when
    /// they don't intersect. Under X11 the usable area is the _NET_WORKAREA, which can span every monitor.
    /// </summary>
    public static (int X, int Y, int W, int H) ClampToDisplay(
        (int X, int Y, int W, int H) usable, (int X, int Y, int W, int H) display)
    {
        var left = Math.Max(usable.X, display.X);
        var top = Math.Max(usable.Y, display.Y);
        var right = Math.Min((long)usable.X + usable.W, (long)display.X + display.W);
        var bottom = Math.Min((long)usable.Y + usable.H, (long)display.Y + display.H);
        if (right <= left || bottom <= top)
        {
            return display;
        }

        return (left, top, (int)(right - left), (int)(bottom - top));
    }
}
