using System.Numerics;

namespace EkEkEi.Engine;

/// <summary>
/// The game picture's size and the GUI ↔ yak2d screen conversion, cut down from runny's CoordinateHelper to what
/// EkEkEi uses today. The original canvas is 800×800 (<c>legacy/altplayground.xyz/index.html</c>; decision: 800×800
/// window).
/// </summary>
/// <remarks>
/// Spaces:
/// <list type="bullet">
/// <item><b>Game GUI / mouse</b>: top-left origin, y down, game pixels (800×800).</item>
/// <item><b>yak2d screen</b>: centre origin, y up, virtual-resolution units (800×800 here).</item>
/// </list>
/// </remarks>
public static class CoordinateHelper
{
    public const float Width = 800f;
    public const float Height = 800f;
    public const float HalfWidth = 400f;
    public const float HalfHeight = 400f;

    /// <summary>Game GUI (top-left, y down) to yak2d screen (centre, y up): x − 400, 400 − y.</summary>
    public static Vector2 GuiToScreen(float x, float y) => new(x - HalfWidth, HalfHeight - y);

    public static Vector2 GuiToScreen(Vector2 gui) => GuiToScreen(gui.X, gui.Y);

    /// <summary>yak2d screen to game GUI: x + 400, 400 − y.</summary>
    public static Vector2 ScreenToGui(float x, float y) => new(x + HalfWidth, HalfHeight - y);

    public static Vector2 ScreenToGui(Vector2 screen) => ScreenToGui(screen.X, screen.Y);
}
