using System.Collections;
using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Game;
using EkEkEi.Graphics;
using EkEkEi.Scenes;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// The P7 shockwave system and graphics.update clock (<see cref="ShockwaveSystem"/>, <see cref="GraphicsState"/>, the
/// EkCore trigger and the GameLoop wiring) against the P0b reference: <c>reference/p0/trace.jsonl</c> (sw_num_active,
/// shockwaves, pp_time), <c>reference/p0/manifest.json</c> (<c>inputLog</c>, <c>prelude</c>) and the
/// <c>shockwaveQuads</c> of <c>reference/p0/dumps/frame_&lt;route&gt;_&lt;NNNN&gt;.json</c>. Each trace line and dump is
/// read after its whole programLoop frame, i.e. after <see cref="EkCore.Update"/> and then <see cref="GraphicsState.Update"/>.
/// The JS's graphics.update runs on every frame of the prelude too (core.js:412-420), so the replay runs it
/// (first trace tick − 1) times before main's first frame.
/// </summary>
public class ShockwaveSystemTests
{
    /// <summary>Ticket acceptance: wave pos/size/intensity within 1e-4.</summary>
    private const double WaveTolerance = 1e-4;

    /// <summary>Ticket acceptance: pp_time within 1e-6.</summary>
    private const double PpTimeTolerance = 1e-6;

    /// <summary>Ticket acceptance: the dumped shockwave quad floats within 1e-3.</summary>
    private const double QuadTolerance = 1e-3;

    /// <summary>The P0b dump set: 48 frame shots (spawn 7, W/A/S/D 4 each, wallhug 5, corner 3, long 17).</summary>
    private const int ExpectedDumpCount = 48;

    /// <summary>The trace's line count over its 8 routes.</summary>
    private const int ExpectedTraceSteps = 2745;

    private static readonly double Dt = StepTime.Fixed.Seconds;

    private sealed record TraceWave(int I, double X, double Y, double Size, double Intensity, double Age);

    private sealed record TraceLine(int F, int Tick, int SwNumActive, List<TraceWave> Waves, double PpTime, double TTimer);

    private sealed record InputEvent(int Frame, bool Down, HeldKeys Key);

    private sealed record Run(int Slot, int Start, int Length, bool Complete);

    // Copied from EchoSystemTests (private there), reading the shockwave fields instead.
    private static Dictionary<string, List<TraceLine>> ReadTrace()
    {
        var path = Path.Combine(RepoRoot.Find(), "reference", "p0", "trace.jsonl");
        var routes = new Dictionary<string, List<TraceLine>>();
        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            var route = r.GetProperty("route").GetString()!;
            if (!routes.TryGetValue(route, out var list))
            {
                list = [];
                routes[route] = list;
            }

            var waves = new List<TraceWave>();
            foreach (var w in r.GetProperty("shockwaves").EnumerateArray())
            {
                var pos = w.GetProperty("pos");
                waves.Add(new TraceWave(
                    w.GetProperty("i").GetInt32(),
                    GeometryTestData.Num(pos[0]),
                    GeometryTestData.Num(pos[1]),
                    GeometryTestData.Num(w.GetProperty("size")),
                    GeometryTestData.Num(w.GetProperty("intensity")),
                    GeometryTestData.Num(w.GetProperty("age"))));
            }

            list.Add(new TraceLine(
                r.GetProperty("f").GetInt32(),
                r.GetProperty("tick").GetInt32(),
                r.GetProperty("sw_num_active").GetInt32(),
                waves,
                GeometryTestData.Num(r.GetProperty("pp_time")),
                GeometryTestData.Num(r.GetProperty("ttimer"))));
        }

        return routes;
    }

    // Copied from EchoSystemTests (private there).
    private static Dictionary<string, List<InputEvent>> ReadInputLog()
    {
        var path = Path.Combine(RepoRoot.Find(), "reference", "p0", "manifest.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var result = new Dictionary<string, List<InputEvent>>();
        foreach (var route in doc.RootElement.GetProperty("inputLog").EnumerateObject())
        {
            var events = new List<InputEvent>();
            foreach (var e in route.Value.EnumerateArray())
            {
                var type = e.GetProperty("type").GetString();
                Assert.True(type is "keydown" or "keyup", $"{route.Name}: unexpected event type {type}");
                events.Add(new InputEvent(e.GetProperty("frame").GetInt32(), type == "keydown", KeyOf(e.GetProperty("key").GetString()!)));
            }

            result[route.Name] = events;
        }

        return result;
    }

    private static HeldKeys KeyOf(string key) => key switch
    {
        "W" => HeldKeys.W,
        "A" => HeldKeys.A,
        "S" => HeldKeys.S,
        "D" => HeldKeys.D,
        _ => throw new InvalidOperationException($"unexpected key {key}"),
    };

    // Copied from EchoSystemTests (private there).
    private static Dictionary<string, Dictionary<int, string>> FindDumps()
    {
        var dir = Path.Combine(RepoRoot.Find(), "reference", "p0", "dumps");
        var dumps = new Dictionary<string, Dictionary<int, string>>();
        foreach (var path in Directory.EnumerateFiles(dir, "frame_*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var split = name.LastIndexOf('_');
            var route = name["frame_".Length..split];
            var frame = int.Parse(name[(split + 1)..]);
            if (!dumps.TryGetValue(route, out var frames))
            {
                frames = [];
                dumps[route] = frames;
            }

            frames[frame] = path;
        }

        return dumps;
    }

    private static int ReadTickOfRelease()
    {
        var path = Path.Combine(RepoRoot.Find(), "reference", "p0", "manifest.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("prelude").GetProperty("tickOfRelease").GetInt32();
    }

    /// <summary>
    /// Replays every route: (first tick − 1) graphics updates standing in for the prelude, then per main frame f the
    /// inputLog events of f, <see cref="EkCore.Update"/>, <see cref="GraphicsState.Update"/>, and the check.
    /// </summary>
    private static void ReplayAllRoutes(Action<string, int, TraceLine, EkCore, GraphicsState> check, Action<string, List<TraceLine>>? routeDone = null)
    {
        var trace = ReadTrace();
        var inputLog = ReadInputLog();
        Assert.Equal(inputLog.Keys.OrderBy(k => k), trace.Keys.OrderBy(k => k));

        foreach (var (route, lines) in trace)
        {
            var g = new GraphicsState();
            var firstTick = lines[0].Tick;
            for (var t = 0; t < firstTick - 1; t++)
                g.Update(Dt);

            var core = new EkCore(GeometryTestData.LoadTest03(), g.Shockwaves);
            var keys = HeldKeys.None;
            var events = inputLog[route];
            for (var f = 0; f < lines.Count; f++)
            {
                var line = lines[f];
                Assert.Equal(f, line.F);
                Assert.Equal(firstTick + f, line.Tick);

                foreach (var e in events.Where(e => e.Frame == f))
                    keys = e.Down ? keys | e.Key : keys & ~e.Key;

                core.Update(keys);
                g.Update(Dt);
                check(route, f, line, core, g);
            }

            routeDone?.Invoke(route, lines);
        }
    }

    private static List<int> LiveSlots(ShockwaveSystem sw)
    {
        var slots = new List<int>();
        for (var s = 0; s < ShockwaveSystem.MaxNumber; s++)
        {
            if (sw.Active[s] == 1)
                slots.Add(s);
        }

        return slots;
    }

    [Fact]
    public void Constants_MatchEGraphicsJs()
    {
        // e_graphics.js:229-230, :236; the 5-float vertex of updateShockWaveBuffer.
        Assert.Equal(100.0, GraphicsState.PpTimeMax);
        Assert.Equal(0.1, GraphicsState.PpTimeSpeedScalar);
        Assert.Equal(100, ShockwaveSystem.MaxNumber);
        Assert.Equal(5, ShockwaveSystem.VertexSizeInFloats);

        var g = new GraphicsState();
        Assert.Equal(0.0, g.PpTime);
        Assert.Equal(0, g.Shockwaves.NumActive);
        Assert.All(g.Shockwaves.Active, a => Assert.Equal(-1, a));
        Assert.Equal(100, g.Shockwaves.Count.Length);
    }

    [Fact]
    public void PpTime_WrapsBySubtractingMaxWhenOver100()
    {
        var g = new GraphicsState { PpTime = 99.999 };
        g.Update(Dt);
        // 99.999 + 1/600 = 100.00066… > 100, so 100 is subtracted.
        Assert.Equal((99.999 + (Dt * 0.1)) - 100.0, g.PpTime);

        // Exactly 100 is not over (strict >).
        var h = new GraphicsState { PpTime = 100.0 };
        h.Update(0.0);
        Assert.Equal(100.0, h.PpTime);
    }

    [Fact]
    public void LiveWaves_MatchTrace()
    {
        var steps = 0;
        ReplayAllRoutes((route, f, line, _, g) =>
        {
            var at = $"{route} f{f}";
            var sw = g.Shockwaves;
            Assert.True(line.SwNumActive == sw.NumActive,
                $"{at} sw_num_active: expected {line.SwNumActive}, got {sw.NumActive}");

            var expectedSlots = line.Waves.Select(w => w.I).ToList();
            var slots = LiveSlots(sw);
            Assert.True(expectedSlots.SequenceEqual(slots),
                $"{at} live slots: expected [{string.Join(",", expectedSlots)}], got [{string.Join(",", slots)}]");

            foreach (var w in line.Waves)
            {
                Near(w.X, sw.X[w.I], WaveTolerance, $"{at} wave {w.I} pos.x");
                Near(w.Y, sw.Y[w.I], WaveTolerance, $"{at} wave {w.I} pos.y");
                Near(w.Size, sw.S[w.I], WaveTolerance, $"{at} wave {w.I} size");
                Near(w.Intensity, sw.I[w.I], WaveTolerance, $"{at} wave {w.I} intensity");
                Near(w.Age, sw.Count[w.I], WaveTolerance, $"{at} wave {w.I} age");
            }

            steps++;
        });

        Assert.Equal(ExpectedTraceSteps, steps);
    }

    [Fact]
    public void PpTime_MatchesTrace()
    {
        var steps = 0;
        ReplayAllRoutes((route, f, line, _, g) =>
        {
            Near(line.PpTime, g.PpTime, PpTimeTolerance, $"{route} f{f} pp_time");
            steps++;
        });

        Assert.Equal(ExpectedTraceSteps, steps);
    }

    /// <summary>
    /// Splits per-slot presence into runs: a run continues while the slot stays live and its age grows; it breaks when
    /// the slot is not live or its age does not grow (a re-trigger).
    /// </summary>
    private static List<Run> Runs(List<(int Slot, double Age)[]> perStep)
    {
        var runs = new List<Run>();
        var open = new Dictionary<int, (int Start, double Age)>();
        for (var f = 0; f < perStep.Count; f++)
        {
            var now = perStep[f].ToDictionary(w => w.Slot, w => w.Age);
            foreach (var (slot, o) in open.ToList())
            {
                if (!now.TryGetValue(slot, out var age) || age <= o.Age)
                {
                    runs.Add(new Run(slot, o.Start, f - o.Start, true));
                    open.Remove(slot);
                }
            }

            foreach (var (slot, age) in now)
            {
                if (open.TryGetValue(slot, out var o))
                    open[slot] = (o.Start, age);
                else
                    open[slot] = (f, age);
            }
        }

        foreach (var (slot, o) in open)
            runs.Add(new Run(slot, o.Start, perStep.Count - o.Start, false));

        return runs.OrderBy(r => r.Start).ThenBy(r => r.Slot).ToList();
    }

    [Fact]
    public void OneWavePerPulse()
    {
        var portSteps = new List<(int, double)[]>();
        var pulses = new List<int>();
        var checkedRoutes = 0;
        var spawnCompleteRuns = 0;
        ReplayAllRoutes((_, f, line, core, g) =>
        {
            var sw = g.Shockwaves;
            portSteps.Add(LiveSlots(sw).Select(s => (s, (double)sw.Count[s])).ToArray());
            // doTestStuff resets ttimer to exactly 0 on the frame it fires (ek_core.js:373-376).
            if (line.TTimer == 0.0)
            {
                Assert.Equal(0.0, core.TTimer);
                pulses.Add(f);
            }
        }, (route, lines) =>
        {
            var traceRuns = Runs(lines.Select(l => l.Waves.Select(w => (w.I, w.Age)).ToArray()).ToList());
            var portRuns = Runs(portSteps);

            // One wave per pulse: each pulse frame starts exactly one wave, and no wave starts elsewhere.
            Assert.True(pulses.SequenceEqual(traceRuns.Select(r => r.Start)),
                $"{route}: trace wave starts [{string.Join(",", traceRuns.Select(r => r.Start))}] vs pulses [{string.Join(",", pulses)}]");
            Assert.True(pulses.SequenceEqual(portRuns.Select(r => r.Start)),
                $"{route}: port wave starts [{string.Join(",", portRuns.Select(r => r.Start))}] vs pulses [{string.Join(",", pulses)}]");

            // Each wave lives as long as the trace lists it (slot, start and length), not a hard-coded count.
            Assert.True(traceRuns.SequenceEqual(portRuns),
                $"{route}: runs differ\n trace [{string.Join("; ", traceRuns)}]\n port  [{string.Join("; ", portRuns)}]");

            // Every complete wave in the trace lives the same number of steps (the 0.7 s law with the strict >).
            var complete = traceRuns.Where(r => r.Complete).Select(r => r.Length).Distinct().ToList();
            Assert.True(complete.Count <= 1, $"{route}: complete wave lifetimes differ: [{string.Join(",", complete)}]");

            if (route == "spawn")
            {
                // The spawn route's first pulses are f41, f83 (EchoSystemTests).
                Assert.Equal(41, pulses[0]);
                Assert.Equal(83, pulses[1]);
                spawnCompleteRuns = traceRuns.Count(r => r.Complete);
            }

            portSteps.Clear();
            pulses.Clear();
            checkedRoutes++;
        });

        Assert.Equal(8, checkedRoutes);
        Assert.True(spawnCompleteRuns >= 1, "spawn: no wave completes its life within the trace");
    }

    [Fact]
    public void Quads_MatchDumps()
    {
        var dumps = FindDumps();
        Assert.Equal(ExpectedDumpCount, dumps.Values.Sum(d => d.Count));

        var compared = 0;
        var withWaves = 0;
        ReplayAllRoutes((route, f, _, _, g) =>
        {
            if (!dumps.TryGetValue(route, out var frames) || !frames.TryGetValue(f, out var path))
                return;

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            var at = Path.GetFileName(path);
            Assert.True(root.GetProperty("f").GetInt32() == f, $"{at}: \"f\" is {root.GetProperty("f").GetInt32()}, not {f}");

            var sw = g.Shockwaves;
            sw.BuildQuads();
            var quads = root.GetProperty("shockwaveQuads");
            var num = quads.GetProperty("num").GetInt32();
            var size = quads.GetProperty("vertexSizeInFloats").GetInt32();
            Assert.Equal(5, size);
            Assert.True(num == sw.NumActive, $"{at} shockwaveQuads.num: expected {num}, got {sw.NumActive}");
            Assert.True(sw.Quads.Count == 4 * num, $"{at}: {sw.Quads.Count} vertices for {num} waves");

            var floats = quads.GetProperty("floats");
            Assert.True(floats.GetArrayLength() == 4 * num * size, $"{at}: {floats.GetArrayLength()} floats for {num} waves");
            for (var v = 0; v < sw.Quads.Count; v++)
            {
                var q = sw.Quads[v];
                var o = v * size;
                Near(GeometryTestData.Num(floats[o + 0]), q.X, QuadTolerance, $"{at} vertex {v} x");
                Near(GeometryTestData.Num(floats[o + 1]), q.Y, QuadTolerance, $"{at} vertex {v} y");
                Near(GeometryTestData.Num(floats[o + 2]), q.U, QuadTolerance, $"{at} vertex {v} u");
                Near(GeometryTestData.Num(floats[o + 3]), q.V, QuadTolerance, $"{at} vertex {v} v");
                Near(GeometryTestData.Num(floats[o + 4]), q.Intensity, QuadTolerance, $"{at} vertex {v} intensity");
            }

            if (num > 0)
                withWaves++;
            compared++;
        });

        Assert.Equal(ExpectedDumpCount, compared);
        Assert.True(withWaves > 0, "no dump has a live wave");
    }

    [Fact]
    public void BuildQuads_LayoutMatchesUpdateShockWaveBuffer()
    {
        var sw = new ShockwaveSystem();
        sw.BuildQuads();
        Assert.Empty(sw.Quads);

        sw.Trigger(10.0, 20.0, 1.0, 2000.0, 0.7, 1.0);
        sw.Update(Dt);
        sw.BuildQuads();
        Assert.Equal(4, sw.Quads.Count);
        double h = 0.5 * (double)sw.S[0];
        var i = sw.I[0];
        // e_graphics.js:1222-1262: v0 (x−h, y+h, 0, 0), v1 (x+h, y+h, 1, 0), v2 (x−h, y−h, 0, 1), v3 (x+h, y−h, 1, 1).
        Assert.Equal(new ShockwaveVertex((float)(10.0 - h), (float)(20.0 + h), 0f, 0f, i), sw.Quads[0]);
        Assert.Equal(new ShockwaveVertex((float)(10.0 + h), (float)(20.0 + h), 1f, 0f, i), sw.Quads[1]);
        Assert.Equal(new ShockwaveVertex((float)(10.0 - h), (float)(20.0 - h), 0f, 1f, i), sw.Quads[2]);
        Assert.Equal(new ShockwaveVertex((float)(10.0 + h), (float)(20.0 - h), 1f, 1f, i), sw.Quads[3]);
    }

    private sealed record Snapshot(int NumActive, sbyte[] Active, float[][] Values);

    private static Snapshot Snap(ShockwaveSystem sw) => new(
        sw.NumActive,
        (sbyte[])sw.Active.Clone(),
        [
            (float[])sw.X.Clone(), (float[])sw.Y.Clone(), (float[])sw.S.Clone(), (float[])sw.I.Clone(),
            (float[])sw.Count.Clone(), (float[])sw.Min.Clone(), (float[])sw.Max.Clone(),
            (float[])sw.Duration.Clone(), (float[])sw.Intensity.Clone(),
        ]);

    private static void AssertUnchanged(Snapshot before, ShockwaveSystem sw)
    {
        var after = Snap(sw);
        Assert.Equal(before.NumActive, after.NumActive);
        Assert.Equal(before.Active, after.Active);
        for (var k = 0; k < before.Values.Length; k++)
            Assert.Equal(before.Values[k], after.Values[k]);
    }

    [Fact]
    public void HundredFirstTrigger_IsNoOp()
    {
        var sw = new ShockwaveSystem();
        for (var n = 0; n < ShockwaveSystem.MaxNumber; n++)
        {
            // Slot 50 gets a duration shorter than one step, so the first update frees it.
            var duration = n == 50 ? 0.01 : 0.7;
            sw.Trigger(n, -n, 1.0, 2000.0, duration, 1.0);
        }

        Assert.Equal(100, sw.NumActive);
        Assert.All(sw.Active, a => Assert.Equal(1, a));
        Assert.Equal(99f, sw.X[99]);

        var before = Snap(sw);
        sw.Trigger(999.0, 999.0, 5.0, 5.0, 5.0, 5.0);
        AssertUnchanged(before, sw);

        // Free-slot reuse: the update frees slot 50 (count 1/60 > 0.01) and the next trigger takes the lowest −1 slot.
        sw.Update(Dt);
        Assert.Equal(99, sw.NumActive);
        Assert.Equal(-1, sw.Active[50]);
        Assert.Equal(1, sw.Active[99]);
        // The early drop-out still reaches slot 99, the 99th live wave.
        Assert.Equal((float)Dt, sw.Count[99]);

        sw.Trigger(123.0, 456.0, 1.0, 2000.0, 0.7, 1.0);
        Assert.Equal(100, sw.NumActive);
        Assert.Equal(1, sw.Active[50]);
        Assert.Equal(123f, sw.X[50]);
        Assert.Equal(456f, sw.Y[50]);
        Assert.Equal(0f, sw.Count[50]);

        // Full again: the next trigger is a no-op too.
        before = Snap(sw);
        sw.Trigger(999.0, 999.0, 5.0, 5.0, 5.0, 5.0);
        AssertUnchanged(before, sw);
    }

    [Fact]
    public void GameLoop_UpdatesGraphicsEveryStep_AndTheCoreTriggersIntoIt()
    {
        var trace = ReadTrace();
        var spawn = trace["spawn"];
        var first = spawn[0];
        var pulse = spawn[41];
        Assert.Equal(0.0, pulse.TTimer);
        var tickOfRelease = ReadTickOfRelease();

        var g = new GraphicsState();
        var list = EkEkEiApp.CreateScenes(StepTime.Fixed, () => new EkCore(GeometryTestData.LoadTest03(), g.Shockwaves));
        var main = (MainScene)list[2];
        var scenes = new SceneManager(list);
        scenes.Start();
        var script = InputScriptSettings.Parse(new Hashtable { [InputScriptSettings.Key] = $"{tickOfRelease}:release" });
        var loop = new GameLoop(scenes, new StepInput([], script.Events), null, null, StepTime.Fixed, g);

        while (loop.Tick < first.Tick)
            Assert.Equal(1, loop.Frame(1f / 60f, default));

        // Main's first frame (spawn f0) is the trace's first line; pp_time has counted the prelude's steps too.
        Assert.Equal(1, main.Updates);
        Near(first.PpTime, g.PpTime, PpTimeTolerance, $"tick {first.Tick} pp_time");
        Assert.Equal(0, g.Shockwaves.NumActive);

        while (loop.Tick < first.Tick + 40)
            Assert.Equal(1, loop.Frame(1f / 60f, default));
        Assert.Equal(0, g.Shockwaves.NumActive);

        Assert.Equal(1, loop.Frame(1f / 60f, default));
        Assert.Equal(pulse.Tick, loop.Tick);
        Assert.Equal(1, g.Shockwaves.NumActive);
        var w = Assert.Single(pulse.Waves);
        Assert.Equal(0, w.I);
        Near(w.Size, g.Shockwaves.S[0], WaveTolerance, "f41 size");
        Near(w.Intensity, g.Shockwaves.I[0], WaveTolerance, "f41 intensity");
        Near(pulse.PpTime, g.PpTime, PpTimeTolerance, $"tick {pulse.Tick} pp_time");
    }

    private static void Near(double expected, double actual, double tolerance, string what)
    {
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"{what}: expected {expected:R}, got {actual:R}");
    }
}
