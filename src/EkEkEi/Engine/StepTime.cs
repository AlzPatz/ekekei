namespace EkEkEi.Engine;

/// <summary>
/// The length of the step being run. <see cref="Fixed"/> is the fixed step, exactly <c>1.0 / 60.0</c> in double: the
/// P0b reference forces <c>frameTimer.seconds</c> to that value on every frame (<c>reference/p0/manifest.json</c>
/// <c>step</c> = 0.016666666666666666), and <c>splashscreen.js:75</c> adds it to <c>timeCount</c>, so the splash's
/// <c>splashTimeCounts</c> are reproduced bit for bit only with this value (runny used <c>(double)(1f/60f)</c>, which
/// gives the same 61 updates but different sums). <see cref="Variable"/> is kept from runny for a variable-dt frame
/// (<see cref="GameLoop"/>), capped at <see cref="MaxSeconds"/>; EkEkEi always runs fixed.
/// </summary>
public sealed class StepTime
{
    /// <summary>The largest step a variable time accepts: 1/30 s.</summary>
    public const double MaxSeconds = 1.0 / 30.0;

    /// <summary>The fixed 1/60 step (exactly <c>1.0 / 60.0</c>); <see cref="Set"/> on it throws.</summary>
    public static readonly StepTime Fixed = new(true, 1.0 / 60.0);

    private StepTime(bool isFixed, double seconds)
    {
        IsFixed = isFixed;
        Seconds = seconds;
    }

    /// <summary>True for <see cref="Fixed"/>.</summary>
    public bool IsFixed { get; }

    /// <summary>This step's length in seconds.</summary>
    public double Seconds { get; private set; }

    /// <summary>A new mutable time. Its Seconds is the fixed step until the first <see cref="Set"/>.</summary>
    public static StepTime Variable() => new(false, Fixed.Seconds);

    /// <summary>
    /// Sets this step's length to <c>min(dt, MaxSeconds)</c> and returns true; a non-finite or non-positive
    /// <paramref name="dt"/> leaves it unchanged and returns false (no step runs). Throws on <see cref="Fixed"/>.
    /// </summary>
    internal bool Set(float dt)
    {
        if (IsFixed)
        {
            throw new InvalidOperationException("StepTime.Fixed is immutable.");
        }

        if (!float.IsFinite(dt) || dt <= 0f)
        {
            return false;
        }

        Seconds = Math.Min((double)dt, MaxSeconds);
        return true;
    }

    /// <summary>
    /// Sets the frame's time and returns the number of equal sim steps the frame runs: 0 for a non-finite or
    /// non-positive <paramref name="dt"/> (Seconds unchanged, no step); else n = ceil(min(dt, MaxSeconds) / Fixed.Seconds),
    /// with Seconds = the capped dt / n. Throws on <see cref="Fixed"/>.
    /// </summary>
    internal int SetFrame(float dt)
    {
        if (!Set(dt))
        {
            return 0;
        }

        var n = (int)Math.Ceiling(Seconds / Fixed.Seconds);
        Seconds /= n;
        return n;
    }
}
