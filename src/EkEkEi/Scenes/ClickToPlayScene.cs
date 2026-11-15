using Yak2D;
using EkEkEi.Engine;

namespace EkEkEi.Scenes;

/// <summary>
/// The "clicktoplay" screen (<c>legacy/altplayground.xyz/js/game/e_game.js:57-72</c>): a left release anywhere starts
/// the splash (<c>:68-71</c>, <c>input.inputListOfMouseButtonsReleased[0]</c>, no position check). The original draws
/// nothing (its "Click To Play" string, <c>:58-67</c>, is commented out); EkEkEi draws one centred line
/// <see cref="Text"/> in <see cref="FontName"/> (a deliberate change, decisions e46ed1a9 / 14895ecd), in the colour of
/// that commented-out call (<c>:66</c>).
/// </summary>
public sealed class ClickToPlayScene(IScene splash) : IScene
{
    /// <summary>The one line drawn.</summary>
    public const string Text = "click to play";

    /// <summary>The BMFont it is drawn in: assets/fonts/minstrel_28.fnt with page minstrel_28_0.png.</summary>
    public const string FontName = "minstrel_28";

    /// <summary>The size minstrel_28 was generated at (<c>e_game.js:19</c>).</summary>
    public const float FontSize = 28f;

    /// <summary>The tint: (0.0, 0.8, 0.95, 1.0), as <c>e_game.js:66</c>.</summary>
    public static readonly Colour TextColour = new(0f, 0.8f, 0.95f, 1f);

    public string Name => "clicktoplay";

    public void Enter() { }

    public void Update(StepContext ctx)
    {
        // e_game.js:68-71: any left release; the splash's initialise is its Enter, applied after this step.
        if (ctx.Input.LeftReleased)
        {
            ctx.Scenes.ChangeTo(splash);
        }
    }

    /// <summary>The line, centred on the 800×800 picture.</summary>
    public void Draw(SceneDrawContext ctx) =>
        ctx.Text?.DrawCentredLine(
            ctx.Drawing, ctx.Stage, Text, CoordinateHelper.HalfWidth, CoordinateHelper.HalfHeight, TextColour);

    public void Exit() { }
}
