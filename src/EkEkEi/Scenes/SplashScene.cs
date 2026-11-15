using EkEkEi.Engine;

namespace EkEkEi.Scenes;

/// <summary>
/// The "splash" screen (<c>legacy/altplayground.xyz/js/game/splashscreen.js</c>): blank, and after
/// <see cref="SplashTime"/> it hands over to main. The JS tests <c>timeCount &gt;= splash_time</c> <i>before</i>
/// adding the step (<c>:20</c>), clamps to 1.0 on the switching update (<c>:21</c>) and then always adds
/// <c>frameTimer.seconds</c> (<c>:75</c>), so with the exact 1.0/60 step (<see cref="StepTime.Fixed"/>) the sum reaches
/// 1.0000000000000013 after 60 updates and the 61st switches (P0b <c>prelude.splashUpdates</c> = 61).
/// </summary>
/// <remarks>
/// Dropped: the fade alpha (<c>:28</c>, <c>:42-53</c>, only fed the commented-out draw at <c>:55-74</c>), the
/// commented-out shockwave (<c>:29-40</c>), the camera reset (<c>:14-16</c>, no camera yet) and <c>inTime</c> /
/// <c>outTime</c> (<c>:11-12</c>, computed from the undefined <c>this.splash_fadepercent</c>, NaN and never read).
/// </remarks>
public sealed class SplashScene(IScene main, StepTime? time = null) : IScene
{
    /// <summary><c>game.splash_time</c> (<c>e_game.js:9</c>).</summary>
    public const double SplashTime = 1.0;

    // The step's time (null: the fixed step).
    private readonly StepTime _time = time ?? StepTime.Fixed;

    // splashscreen.js:2
    private double _timeCount;

    /// <summary>The splash's elapsed time in seconds (<c>timeCount</c>), as left by the last Update.</summary>
    public double TimeCount => _timeCount;

    /// <summary>Updates run since the last Enter.</summary>
    public int Updates { get; private set; }

    public string Name => "splash";

    /// <summary><c>initialise</c> (<c>splashscreen.js:9-17</c>).</summary>
    public void Enter()
    {
        _timeCount = 0.0;
        Updates = 0;
    }

    /// <summary><c>update</c> (<c>splashscreen.js:19-76</c>).</summary>
    public void Update(StepContext ctx)
    {
        Updates++;
        if (_timeCount >= SplashTime)
        {
            // :21-24; main's Enter (game.ekCore.initialise) is applied after this Update.
            _timeCount = SplashTime;
            ctx.Scenes.ChangeTo(main);
        }

        // :75, frameTimer.seconds: added on every update, the switching one included.
        _timeCount += _time.Seconds;
    }

    /// <summary>Blank (decision: the splash stays blank); the app clears the picture to black.</summary>
    public void Draw(SceneDrawContext ctx) { }

    public void Exit() { }
}
