namespace EkEkEi.Engine;

/// <summary>
/// Fixed 60 Hz logic clock: an accumulator over the frame delta reported by the engine.
/// </summary>
/// <remarks>
/// The original game (<c>legacy/altplayground.xyz/js/engine/frametimer.js</c>) ran its logic once per rendered frame
/// with a variable dt and never clamped it. The port fixes that: an incoming dt larger than
/// <see cref="MaxFrameSeconds"/> (100 ms) is clamped to it (cap, not drop), and game logic advances in whole,
/// deterministic <see cref="StepSeconds"/> ticks. The sim's own step length is <see cref="StepTime.Fixed"/> (exactly
/// 1.0/60 in double); this float constant only counts how many steps a frame makes.
/// </remarks>
public sealed class FixedStepClock
{
    /// <summary>Length of one logic tick (60 Hz).</summary>
    public const float StepSeconds = 1f / 60f;

    /// <summary>Largest frame delta accepted per call: 100 ms.</summary>
    public const float MaxFrameSeconds = 0.1f;

    private double _accumulator;

    /// <summary>Time carried over to the next call (always less than one step).</summary>
    public float Remainder => (float)_accumulator;

    /// <summary>
    /// Adds a frame's elapsed time and returns how many whole logic steps should run now.
    /// NaN or negative input counts as zero; input above <see cref="MaxFrameSeconds"/> is capped.
    /// </summary>
    public int Advance(float dtSeconds)
    {
        if (float.IsNaN(dtSeconds) || dtSeconds < 0f)
        {
            dtSeconds = 0f;
        }

        if (dtSeconds > MaxFrameSeconds)
        {
            dtSeconds = MaxFrameSeconds;
        }

        _accumulator += dtSeconds;

        // Accumulate in double and allow a tiny epsilon so e.g. 0.1 s (= 6 steps in exact arithmetic)
        // is not lost to float rounding as 5 steps plus a remainder of ~1/60.
        const double step = StepSeconds;
        const double epsilon = 1e-6;
        var steps = (int)Math.Floor((_accumulator + epsilon) / step);
        if (steps > 0)
        {
            _accumulator -= steps * step;
            if (_accumulator < 0)
            {
                _accumulator = 0;
            }
        }

        return steps;
    }
}
