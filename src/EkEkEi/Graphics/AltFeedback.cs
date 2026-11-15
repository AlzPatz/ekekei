namespace EkEkEi.Graphics;

/// <summary>
/// One ALT pass: write ALT[<see cref="Write"/>] from LEVEL and ALT[<see cref="Read"/>] shifted by
/// (<see cref="ShiftX"/>, <see cref="ShiftY"/>) (GL bottom-up uv, <see cref="ScreenPassMath.AltShift"/>), first clearing
/// ALT[Read] to zeros when <see cref="ClearReadFirst"/> (Q17). Read is always 1 − Write, so the pass never reads the
/// surface it writes.
/// </summary>
public readonly record struct AltStep(int Write, int Read, double ShiftX, double ShiftY, bool ClearReadFirst);

/// <summary>
/// The ALT ping-pong clock (<c>alt_current_frame</c> and the render side's <c>camera_last</c>,
/// e_graphics.js:138, :103-104, :1323-1332), after runny's <c>FeedbackClock</c>: the feedback advances once per completed
/// fixed step (<c>GameLoop.Tick</c>), not once per rendered frame. Pure C#; <see cref="ScreenPasses"/> asks it for the
/// frame's <see cref="AltStep"/>.
/// </summary>
/// <remarks>
/// <para>
/// The original renders once per <c>requestAnimationFrame</c>, and the reference capture steps exactly one rAF per 1/60 s,
/// so the trail's build-up in the reference frames is a function of the step count. yak2d draws on a loop decoupled from
/// the fixed update, so a per-draw feedback would build up by how often the window is drawn instead.
/// </para>
/// <list type="bullet">
/// <item>First call, or <c>tick</c> &gt; the last tick: one advance. Write = <see cref="Ping"/>, the shift is
/// (camera − <see cref="CameraLast"/>)·zoom / r, then Ping flips and CameraLast = camera (:1323-1332). Only the very
/// first advance clears ALT[Read] first: the original's ALT targets start as zeros (:937-960, Q17).</item>
/// <item><c>tick</c> == the last tick (or below it): the last step again with <see cref="AltStep.ClearReadFirst"/> false.
/// It reads the same ALT[Read], which nothing has written since, with the same LEVEL, so it rewrites ALT[Write] with
/// identical values: re-rendering a step is idempotent.</item>
/// <item>A stall of k ≥ 2 steps between renders still advances once. Capture runs are lockstep
/// (<c>FrameCapture.Lockstep</c>: no step runs while the last completed step has not been rendered), so there k ≤ 1
/// and every advance matches the reference's one render per step; in normal play a stall only shortens the trail's
/// build-up by the skipped advances.</item>
/// </list>
/// </remarks>
public sealed class AltFeedback
{
    private int? _lastTick;
    private AltStep _lastStep;

    /// <summary>The camera zoom of the ALT shift (<c>camera_zoom</c>, 1 in the shipped game).</summary>
    public double Zoom { get; init; } = 1.0;

    /// <summary><c>alt_current_frame</c>: the ALT half the next advance writes (starts at 0, e_graphics.js:138).</summary>
    public int Ping { get; private set; }

    /// <summary>The render side's <c>camera_last</c>: (0, 0) at start (e_graphics.js:104), the camera of the last advance after it.</summary>
    public (double X, double Y) CameraLast { get; private set; }

    /// <summary>
    /// The ALT pass for a render of step <paramref name="tick"/> with the camera at (<paramref name="camX"/>,
    /// <paramref name="camY"/>).
    /// </summary>
    public AltStep Next(int tick, double camX, double camY)
    {
        if (_lastTick is { } last && tick <= last)
        {
            return _lastStep with { ClearReadFirst = false };
        }

        var (sx, sy) = ScreenPassMath.AltShift(camX, camY, CameraLast.X, CameraLast.Y, Zoom);
        var step = new AltStep(Ping, 1 - Ping, sx, sy, ClearReadFirst: _lastTick is null);
        Ping = 1 - Ping;
        CameraLast = (camX, camY);
        _lastTick = tick;
        _lastStep = step;
        return step;
    }
}
