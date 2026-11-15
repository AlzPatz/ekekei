using System.Numerics;
using EkEkEi.Engine;
using EkEkEi.Scenes;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>The three screens: clicktoplay → splash on a left release, splash → main after the JS arithmetic's count.</summary>
public class ScreenFlowTests
{
    private static readonly FrameInput NoInput = default;

    private static (SceneManager Scenes, ClickToPlayScene Click, SplashScene Splash, MainScene Main) NewScenes()
    {
        var list = EkEkEiApp.CreateScenes();
        var scenes = new SceneManager(list);
        scenes.Start();
        return (scenes, (ClickToPlayScene)list[0], (SplashScene)list[1], (MainScene)list[2]);
    }

    [Fact]
    public void Scenes_AreExactlyClicktoplaySplashMain_ClicktoplayFirst()
    {
        var (scenes, _, _, _) = NewScenes();

        Assert.Equal(new[] { "clicktoplay", "splash", "main" }, scenes.Scenes.Select(s => s.Name).ToArray());
        Assert.Equal("clicktoplay", scenes.Current.Name);
    }

    [Fact]
    public void LeftReleaseOnClicktoplay_SwitchesToSplash_AfterThatStep()
    {
        var (scenes, click, splash, _) = NewScenes();
        var input = new StepInput();
        var loop = new GameLoop(scenes, input);

        // Nothing pressed: stays.
        loop.Frame(1f / 60f, NoInput);
        Assert.Same(click, scenes.Current);

        // A press alone does not switch (e_game.js:68 reads the release).
        loop.Frame(1f / 60f, new FrameInput(true, false, true, false, false, false, Vector2.Zero));
        Assert.Same(click, scenes.Current);

        // The release step switches; splash is current once that step is done, and has not updated yet.
        loop.Frame(1f / 60f, new FrameInput(false, true, false, false, false, false, Vector2.Zero));
        Assert.Same(splash, scenes.Current);
        Assert.Equal(0, splash.Updates);
        Assert.Equal(0.0, splash.TimeCount);
        Assert.Equal(3, loop.Tick);
    }

    [Fact]
    public void RightRelease_DoesNotStartTheSplash()
    {
        var (scenes, click, _, _) = NewScenes();
        var loop = new GameLoop(scenes, new StepInput());

        loop.Frame(1f / 60f, new FrameInput(false, false, false, false, true, false, Vector2.Zero));

        Assert.Same(click, scenes.Current);
    }

    [Fact]
    public void JsArithmetic_SplashLasts61Updates()
    {
        // splashscreen.js:19-26, 75 with frameTimer.seconds = 1/60 exactly (P0b): the >= 1.0 test comes before the add,
        // the switching update clamps to 1.0 and still adds.
        var t = 0.0;
        var n = 0;
        while (true)
        {
            n++;
            var switches = false;
            if (t >= 1.0)
            {
                t = 1.0;
                switches = true;
            }

            t += 1.0 / 60;
            if (switches)
            {
                break;
            }
        }

        Assert.Equal(61, n);
        // The float sum of 60 steps lands just above 1.0, which is why it is 61 and not 62.
        var sum = 0.0;
        for (var i = 0; i < 60; i++)
        {
            sum += 1.0 / 60;
        }

        Assert.Equal(1.0000000000000013, sum);
    }

    [Fact]
    public void FixedStep_IsExactlyOneSixtiethInDouble()
    {
        Assert.Equal(1.0 / 60.0, StepTime.Fixed.Seconds);
        Assert.True(StepTime.Fixed.IsFixed);
    }

    [Fact]
    public void SplashScene_SwitchesToMain_AfterExactly61Updates()
    {
        var (scenes, _, splash, main) = NewScenes();
        var loop = new GameLoop(scenes, new StepInput([1]));

        loop.Frame(1f / 60f, NoInput);
        Assert.Same(splash, scenes.Current);

        for (var i = 1; i <= 60; i++)
        {
            loop.Frame(1f / 60f, NoInput);
            Assert.Same(splash, scenes.Current);
            Assert.Equal(i, splash.Updates);
        }

        loop.Frame(1f / 60f, NoInput);
        Assert.Equal(61, splash.Updates);
        Assert.Same(main, scenes.Current);
        Assert.Equal(0, main.Updates);
        // Clamped to 1.0 on the switching update, then the step added (splashscreen.js:21, :75).
        Assert.Equal(1.0 + (1.0 / 60.0), splash.TimeCount);

        loop.Frame(1f / 60f, NoInput);
        Assert.Equal(1, main.Updates);
    }

    [Fact]
    public void DebugCycle_WrapsThroughTheThreeScreens()
    {
        var (scenes, click, splash, main) = NewScenes();

        Assert.Same(splash, scenes.Cycle());
        Assert.Same(main, scenes.Cycle());
        Assert.Same(click, scenes.Cycle());
    }

    [Fact]
    public void DebugSwitch_IsEkekeiDebugEqualsOne()
    {
        Assert.Equal("EKEKEI_DEBUG", DebugSettings.Key);
        Assert.True(DebugSettings.Parse(new System.Collections.Hashtable { ["EKEKEI_DEBUG"] = "1" }).Enabled);
        Assert.False(DebugSettings.Parse(new System.Collections.Hashtable { ["EKEKEI_DEBUG"] = "0" }).Enabled);
        Assert.False(DebugSettings.Parse(new System.Collections.Hashtable()).Enabled);
    }
}
