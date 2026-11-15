using System.Numerics;
using EkEkEi.Tools;

namespace EkEkEi.Engine;

/// <summary>
/// The keys EkEkEi reads: W, A, S and D held (<c>legacy/altplayground.xyz/js/game/ek_core.js:55-73</c> reads
/// <c>input.inputListOfKeysDown[87]</c> W up, <c>[83]</c> S down, <c>[65]</c> A left and <c>[68]</c> D right every
/// main frame). Decision: WASD only.
/// </summary>
[Flags]
public enum HeldKeys
{
    None = 0,

    /// <summary>keyCode 87, up.</summary>
    W = 1,

    /// <summary>keyCode 65, left.</summary>
    A = 2,

    /// <summary>keyCode 83, down.</summary>
    S = 4,

    /// <summary>keyCode 68, right.</summary>
    D = 8,
}

/// <summary>
/// What one engine frame reports: the mouse's edges, the held state, the position in game pixels (800×800, top-left
/// origin, through <see cref="WindowLayout.WindowToGame"/>), whether the mouse is over the game picture
/// (<c>input.inputMouse_isOverCanvas</c> in the original <c>input.js</c>) and the W/A/S/D keys held now.
/// </summary>
public readonly record struct FrameInput(
    bool LeftPressed,
    bool LeftReleased,
    bool LeftHeld,
    bool RightPressed,
    bool RightReleased,
    bool RightHeld,
    Vector2 MousePosition,
    bool MouseOverWindow = false,
    HeldKeys Keys = HeldKeys.None);

/// <summary>
/// The input one fixed step sees. In the JS the pressed/released flags live for exactly one update (the input buffers
/// are cleared after each frame); here they live for one step. <see cref="MousePosition"/> is in game pixels (800×800,
/// top-left origin). <see cref="Keys"/> are the W/A/S/D keys held during the step: the real keys of the last frame ORed
/// with the keys an EKEKEI_INPUT_SCRIPT holds.
/// </summary>
public readonly record struct StepInputState(
    bool LeftPressed,
    bool LeftReleased,
    bool LeftHeld,
    bool RightPressed,
    bool RightReleased,
    bool RightHeld,
    Vector2 MousePosition,
    bool MouseOverWindow = false,
    HeldKeys Keys = HeldKeys.None)
{
    /// <summary>True when every key in <paramref name="k"/> is held this step.</summary>
    public bool IsHeld(HeldKeys k) => k != HeldKeys.None && (Keys & k) == k;
}

/// <summary>
/// Per-step input latch. Each frame ORs its pressed/released edges into the latch and overwrites the held flags, the
/// held keys, the position and the over-window flag; the first step that runs consumes the edges. An edge seen in a
/// frame that runs no step is kept for the next step; in a frame that runs two steps only the first sees it. Scripted
/// key downs/ups (EKEKEI_INPUT_SCRIPT) change a persistent scripted key set on their step, before the step's state is
/// reported, so a key down on step N and its key up on step M hold the key on steps N..M−1. Pure: no yak2d types.
/// </summary>
public sealed class StepInput
{
    /// <summary>Where a scripted click is released: the picture centre, in game pixels (800×800, top-left origin).</summary>
    public static readonly Vector2 AutoclickPosition = new(CoordinateHelper.HalfWidth, CoordinateHelper.HalfHeight);

    private readonly HashSet<int> _autoclick;
    private readonly Dictionary<int, List<InputScriptEvent>> _script = new();

    private bool _leftPressed;
    private bool _leftReleased;
    private bool _rightPressed;
    private bool _rightReleased;
    private bool _leftHeld;
    private bool _rightHeld;
    private Vector2 _mouse;
    private bool _overWindow;
    private HeldKeys _frameKeys;

    // EKEKEI_INPUT_SCRIPT state: held from a scripted press until a scripted release; the position from the first move;
    // the keys held from their scripted keydown until their scripted keyup.
    private bool _scriptHeld;
    private bool _scriptPositionActive;
    private Vector2 _scriptPosition;
    private HeldKeys _scriptKeys;

    /// <param name="autoclickTicks">
    /// Steps (numbered by the tick they complete, as FrameCapture counts) that report a scripted left release at the
    /// picture centre (EKEKEI_AUTOCLICK_TICKS).
    /// </param>
    /// <param name="script">
    /// Scripted events (EKEKEI_INPUT_SCRIPT, <see cref="InputScriptSettings"/>), on the steps numbered the same way.
    /// </param>
    public StepInput(IReadOnlyCollection<int> autoclickTicks, IReadOnlyList<InputScriptEvent> script)
    {
        _autoclick = [.. autoclickTicks];
        foreach (var e in script)
        {
            if (!_script.TryGetValue(e.Tick, out var list))
            {
                list = [];
                _script[e.Tick] = list;
            }

            list.Add(e);
        }
    }

    public StepInput(IReadOnlyCollection<int> autoclickTicks)
        : this(autoclickTicks, [])
    {
    }

    public StepInput()
        : this([])
    {
    }

    /// <summary>Records one engine frame's input.</summary>
    public void Frame(FrameInput f)
    {
        _leftPressed |= f.LeftPressed;
        _leftReleased |= f.LeftReleased;
        _rightPressed |= f.RightPressed;
        _rightReleased |= f.RightReleased;
        _leftHeld = f.LeftHeld;
        _rightHeld = f.RightHeld;
        _mouse = f.MousePosition;
        _overWindow = f.MouseOverWindow;
        _frameKeys = f.Keys;
    }

    /// <summary>
    /// The input for the step that completes tick <paramref name="stepTick"/>. Clears the pressed/released latch;
    /// held flags, held keys, position and over-window persist.
    /// </summary>
    public StepInputState Consume(int stepTick)
    {
        var state = new StepInputState(
            _leftPressed, _leftReleased, _leftHeld, _rightPressed, _rightReleased, _rightHeld, _mouse, _overWindow);
        _leftPressed = false;
        _leftReleased = false;
        _rightPressed = false;
        _rightReleased = false;

        if (_autoclick.Contains(stepTick))
        {
            state = state with { LeftReleased = true, MousePosition = AutoclickPosition };
        }

        if (_script.TryGetValue(stepTick, out var events))
        {
            foreach (var e in events)
            {
                switch (e.Kind)
                {
                    case InputScriptKind.Press:
                        state = state with { LeftPressed = true };
                        _scriptHeld = true;
                        break;
                    case InputScriptKind.Release:
                        state = state with { LeftReleased = true };
                        _scriptHeld = false;
                        break;
                    case InputScriptKind.Move:
                        _scriptPosition = e.Position;
                        _scriptPositionActive = true;
                        break;
                    case InputScriptKind.KeyDown:
                        _scriptKeys |= e.Key;
                        break;
                    case InputScriptKind.KeyUp:
                        _scriptKeys &= ~e.Key;
                        break;
                }
            }
        }

        // From the first scripted move on, the scripted position is reported with the mouse over the window; before
        // it, the real mouse.
        if (_scriptPositionActive)
        {
            state = state with { MousePosition = _scriptPosition, MouseOverWindow = true };
        }

        if (_scriptHeld)
        {
            state = state with { LeftHeld = true };
        }

        return state with { Keys = _frameKeys | _scriptKeys };
    }
}
