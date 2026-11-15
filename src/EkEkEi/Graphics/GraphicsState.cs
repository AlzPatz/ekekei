namespace EkEkEi.Graphics;

/// <summary>
/// The per-step state of the JS <c>graphics</c> object that outlives a screen (no Yak2D): the post-process clock
/// <c>pp_time</c> (<c>e_graphics.js:228-230</c>) and the <see cref="ShockwaveSystem"/>. <see cref="Update"/> is
/// <c>graphics.update</c> (<c>e_graphics.js:1162-1169</c>), which <c>programLoop</c> runs after <c>game.update</c> on
/// every frame, whatever the screen (<c>core.js:412-420</c>), so pp_time also counts the prelude.
/// </summary>
public sealed class GraphicsState
{
    /// <summary>e_graphics.js:229 <c>pp_time_max = 100.0</c>.</summary>
    public const double PpTimeMax = 100.0;

    /// <summary>e_graphics.js:230 and :1166 <c>pp_time_speedscalar = 0.1</c> (re-set to 0.1 every update).</summary>
    public const double PpTimeSpeedScalar = 0.1;

    /// <summary>e_graphics.js:228 <c>pp_time</c>, starting at 0.</summary>
    public double PpTime;

    public readonly ShockwaveSystem Shockwaves = new();

    // e_graphics.js:1162-1169; dt is frameTimer.seconds.
    public void Update(double dt)
    {
        PpTime += dt * PpTimeSpeedScalar;
        if (PpTime > PpTimeMax)
            PpTime -= PpTimeMax;

        Shockwaves.Update(dt);
    }
}
