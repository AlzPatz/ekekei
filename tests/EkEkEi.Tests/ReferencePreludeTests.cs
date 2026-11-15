using System.Collections;
using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Scenes;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// The prelude against the P0b reference (<c>reference/p0/manifest.json</c> <c>prelude</c> and the first line of
/// <c>reference/p0/trace.jsonl</c>): with the left release scripted on step <c>tickOfRelease</c>, the splash runs
/// <c>splashUpdates</c> updates with the recorded <c>timeCount</c> after each, main is current after
/// <c>tickAtMainSwitch</c>, and main's first update is the step of the trace's first main frame. Step N = reference
/// tick N (both count completed frames).
/// </summary>
public class ReferencePreludeTests
{
    private sealed record Prelude(int TickOfRelease, int SplashUpdates, int TickAtMainSwitch, double[] SplashTimeCounts);

    private static Prelude ReadPrelude()
    {
        var path = Path.Combine(RepoRoot.Find(), "reference", "p0", "manifest.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var p = doc.RootElement.GetProperty("prelude");
        return new Prelude(
            p.GetProperty("tickOfRelease").GetInt32(),
            p.GetProperty("splashUpdates").GetInt32(),
            p.GetProperty("tickAtMainSwitch").GetInt32(),
            p.GetProperty("splashTimeCounts").EnumerateArray().Select(e => e.GetDouble()).ToArray());
    }

    private static (int F, int Tick) ReadFirstTraceLine()
    {
        var path = Path.Combine(RepoRoot.Find(), "reference", "p0", "trace.jsonl");
        var first = File.ReadLines(path).First();
        using var doc = JsonDocument.Parse(first);
        return (doc.RootElement.GetProperty("f").GetInt32(), doc.RootElement.GetProperty("tick").GetInt32());
    }

    private sealed class Run
    {
        public Dictionary<int, string> SceneAfterTick { get; } = new();
        public List<double> SplashTimeCounts { get; } = new();
        public int FirstMainTick { get; set; } = -1;
        public int SplashUpdates { get; set; }
    }

    private static Run Drive(int tickOfRelease, int steps)
    {
        var list = EkEkEiApp.CreateScenes(StepTime.Fixed);
        var splash = (SplashScene)list[1];
        var main = (MainScene)list[2];
        var scenes = new SceneManager(list);
        scenes.Start();
        var script = InputScriptSettings.Parse(new Hashtable { [InputScriptSettings.Key] = $"{tickOfRelease}:release" });
        var run = new Run();
        var lastSplashUpdates = 0;
        var loop = new GameLoop(scenes, new StepInput([], script.Events), tick =>
        {
            run.SceneAfterTick[tick] = scenes.Current.Name;
            if (splash.Updates > lastSplashUpdates)
            {
                // The timeCount the splash left in this step (after its add, as the reference reads it).
                run.SplashTimeCounts.Add(splash.TimeCount);
                lastSplashUpdates = splash.Updates;
                run.SplashUpdates = splash.Updates;
            }

            if (main.Updates == 1 && run.FirstMainTick < 0)
            {
                run.FirstMainTick = tick;
            }
        });

        for (var i = 0; i < steps; i++)
        {
            Assert.Equal(1, loop.Frame(1f / 60f, default));
        }

        Assert.Equal(steps, loop.Tick);
        return run;
    }

    [Fact]
    public void Prelude_MatchesTheReference()
    {
        var p = ReadPrelude();
        var (f, traceTick) = ReadFirstTraceLine();
        Assert.Equal(0, f);
        // The values the ticket quotes, so a changed reference is noticed here first.
        Assert.Equal(33, p.TickOfRelease);
        Assert.Equal(61, p.SplashUpdates);
        Assert.Equal(94, p.TickAtMainSwitch);
        Assert.Equal(95, traceTick);

        var run = Drive(p.TickOfRelease, traceTick + 10);

        Assert.Equal("clicktoplay", run.SceneAfterTick[p.TickOfRelease - 1]);
        Assert.Equal("splash", run.SceneAfterTick[p.TickOfRelease]);
        Assert.Equal(p.SplashUpdates, run.SplashUpdates);
        Assert.Equal("splash", run.SceneAfterTick[p.TickAtMainSwitch - 1]);
        Assert.Equal("main", run.SceneAfterTick[p.TickAtMainSwitch]);
        Assert.Equal(traceTick, run.FirstMainTick);
        Assert.Equal(p.TickAtMainSwitch + 1, run.FirstMainTick);
    }

    [Fact]
    public void SplashTimeCounts_MatchTheReferenceBitForBit()
    {
        var p = ReadPrelude();
        Assert.Equal(p.SplashUpdates, p.SplashTimeCounts.Length);

        var run = Drive(p.TickOfRelease, 120);

        Assert.Equal(p.SplashTimeCounts.Length, run.SplashTimeCounts.Count);
        for (var i = 0; i < p.SplashTimeCounts.Length; i++)
        {
            Assert.True(
                BitConverter.DoubleToInt64Bits(p.SplashTimeCounts[i]) == BitConverter.DoubleToInt64Bits(run.SplashTimeCounts[i]),
                $"splash update {i + 1}: reference {p.SplashTimeCounts[i]:R}, port {run.SplashTimeCounts[i]:R}");
        }
    }
}
