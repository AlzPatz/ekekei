using EkEkEi.Graphics;
using EkEkEi.Scenes;

namespace EkEkEi.Engine;

/// <summary>
/// The fixed 60 Hz step loop, without yak2d, trimmed from runny's (no sound, camera, draw list or effects hook). Per
/// step: the step's input (<see cref="StepInput.Consume"/> with the tick the step completes), the scene's Update, the
/// <paramref name="graphics"/> update (<c>graphics.update</c> after <c>game.update</c> on every frame, whatever the
/// screen, <c>core.js:412-420</c>; null runs none), then any scene change the Update asked for (the old scene's Exit and the new scene's Enter, i.e. the JS screen's
/// <c>initialise</c> inside <c>game.update</c>, <c>e_game.js:68-71</c>, <c>splashscreen.js:20-26</c>; the new scene's
/// first Update is the next step), then the tick and <paramref name="onTick"/>.
/// Step k reports tick k, the same count as the P0b reference's <c>tick</c> (programLoop frames completed): the
/// scripted release on step 33 switches to the splash at tick 33, and main's first Update is step 95.
/// <paramref name="holdSteps"/> (frame capture) is asked before every step; while it returns true no further step
/// runs, and the clock's remaining steps for that frame are dropped. Null (the default) never holds.
/// With <paramref name="time"/> null or <see cref="StepTime.Fixed"/> a frame runs the whole 1/60 steps the
/// <see cref="FixedStepClock"/> makes of its dt. With a variable time a frame's dt is capped at
/// <see cref="StepTime.MaxSeconds"/> and run as equal substeps (<see cref="StepTime.SetFrame"/>); <paramref name="holdSteps"/>
/// is never asked then. EkEkEi always runs fixed.
/// </summary>
public sealed class GameLoop(
    SceneManager scenes,
    StepInput input,
    Action<int>? onTick = null,
    Func<bool>? holdSteps = null,
    StepTime? time = null,
    GraphicsState? graphics = null)
{
    private readonly FixedStepClock _clock = new();
    private readonly StepTime _time = time ?? StepTime.Fixed;

    /// <summary>Completed fixed steps; tick N is the state after N steps.</summary>
    public int Tick { get; private set; }

    /// <summary>Feeds one engine frame and runs the whole steps it makes. Returns the number of steps run.</summary>
    public int Frame(float dtSeconds, FrameInput frameInput)
    {
        input.Frame(frameInput);
        int steps;
        if (_time.IsFixed)
        {
            steps = _clock.Advance(dtSeconds);
        }
        else
        {
            steps = _time.SetFrame(dtSeconds);
        }

        for (var i = 0; i < steps; i++)
        {
            if (_time.IsFixed && holdSteps is not null && holdSteps())
            {
                return i;
            }

            // The step is numbered by the tick it completes.
            var state = input.Consume(Tick + 1);
            scenes.Current.Update(new StepContext(state, scenes));
            // graphics.update after game.update, on every programLoop frame in every screen (core.js:412-420).
            graphics?.Update(_time.Seconds);
            // A change asked for in this Update applies now (Exit, then the new scene's Enter). The new scene's first
            // Update is the next step.
            scenes.ApplyPendingChange();
            Tick++;
            onTick?.Invoke(Tick);
        }

        return steps;
    }
}
