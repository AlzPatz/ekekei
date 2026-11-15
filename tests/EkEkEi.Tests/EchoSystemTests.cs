using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Game;

namespace EkEkEi.Tests;

/// <summary>
/// The P5 echo system port (EchoSystem, the DrawList echo two-tri buffer, the EkCore echo/player-circle/ttimer wiring)
/// against the P0b reference (asset a-9fde6f9c7d00f741): <c>reference/p0/trace.jsonl</c>, <c>reference/p0/manifest.json</c>
/// <c>inputLog</c> and the <c>reference/p0/dumps/frame_&lt;route&gt;_&lt;NNNN&gt;.json</c> shots. Each trace line and dump is
/// read after its main frame, so it is compared with the core after the matching <see cref="EkCore.Update"/>.
/// </summary>
public class EchoSystemTests
{
    /// <summary>Ticket acceptance: echo pos/cur/str and the dumped echo floats within 1e-4.</summary>
    private const double Tolerance = 1e-4;

    /// <summary>Ticket acceptance: ttimer within 1e-9.</summary>
    private const double TTimerTolerance = 1e-9;

    /// <summary>The P0b dump set: 48 frame shots (spawn 7, W/A/S/D 4 each, wallhug 5, corner 3, long 17).</summary>
    private const int ExpectedDumpCount = 48;

    private sealed record TraceEcho(int I, double X, double Y, double Cur, double Str);

    private sealed record TraceLine(int F, int NumActiveEchos, List<TraceEcho> Echoes, int NumWallSegments,
                                    int ReqEchoTwoTris, double TTimer);

    private sealed record InputEvent(int Frame, bool Down, HeldKeys Key);

    // Copied from RayCastDriverTests (private there), reading the echo fields instead.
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

            var echoes = new List<TraceEcho>();
            foreach (var e in r.GetProperty("echoes").EnumerateArray())
            {
                var pos = e.GetProperty("pos");
                echoes.Add(new TraceEcho(
                    e.GetProperty("i").GetInt32(),
                    GeometryTestData.Num(pos[0]),
                    GeometryTestData.Num(pos[1]),
                    GeometryTestData.Num(e.GetProperty("cur")),
                    GeometryTestData.Num(e.GetProperty("str"))));
            }

            list.Add(new TraceLine(
                r.GetProperty("f").GetInt32(),
                r.GetProperty("numActiveEchos").GetInt32(),
                echoes,
                r.GetProperty("num_wall_segments").GetInt32(),
                r.GetProperty("req_echo_two_tris").GetInt32(),
                GeometryTestData.Num(r.GetProperty("ttimer"))));
        }

        return routes;
    }

    // Copied from RayCastDriverTests (private there).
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

    // Copied from RayCastDriverTests (private there).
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

    // Copied from RayCastDriverTests (private there).
    private static void ReplayAllRoutes(Action<string, int, TraceLine, EkCore> check)
    {
        var trace = ReadTrace();
        var inputLog = ReadInputLog();
        Assert.Equal(inputLog.Keys.OrderBy(k => k), trace.Keys.OrderBy(k => k));

        foreach (var (route, lines) in trace)
        {
            var core = new EkCore(GeometryTestData.LoadTest03());
            var keys = HeldKeys.None;
            var events = inputLog[route];
            for (var f = 0; f < lines.Count; f++)
            {
                var line = lines[f];
                Assert.Equal(f, line.F);

                foreach (var e in events.Where(e => e.Frame == f))
                    keys = e.Down ? keys | e.Key : keys & ~e.Key;

                core.Update(keys);
                check(route, f, line, core);
            }
        }
    }

    private static List<int> LiveSlots(EchoSystem echo)
    {
        var slots = new List<int>();
        for (var e = 0; e < EchoSystem.MaxNumEchos; e++)
        {
            if (echo.Echo_Active[e] == 1)
                slots.Add(e);
        }

        return slots;
    }

    [Fact]
    public void Constants_MatchEchoSystemJsAndEGraphicsJs()
    {
        // echoSystem.js:8, :12, :31, :52, :73; e_graphics.js:149.
        Assert.Equal(700.0, EchoSystem.SpeedOfSound);
        Assert.Equal(20, EchoSystem.MaxNumEchos);
        Assert.Equal(360, EchoSystem.NumDivisions);
        Assert.Equal(4, EchoSystem.NumRefineSteps);
        Assert.Equal(1024, EchoSystem.MaxNumWallSegments);
        Assert.Equal((2.0 * Math.PI) / 360, EchoSystem.ADelta);
        Assert.Equal(2048, DrawList.MaxEchoTwoTris);
        Assert.Equal(3, DrawList.EchoVertexSizeInFloats);
        Assert.Equal(2048 * 6 * 3, new DrawList().EchoTwoTris.Length);
    }

    [Fact]
    public void EchoTwoTris_CapsAt2048Requests()
    {
        var list = new DrawList();
        for (var i = 0; i < DrawList.MaxEchoTwoTris + 1; i++)
        {
            double v = i;
            list.AddEchoFloorTwoTris(v, v, 1, v, v, 1, v, v, 1, v, v, 1, v, v, 1, v, v, 1);
        }

        // The 2049th request is skipped (with the console warning), not written past the buffer.
        Assert.Equal(2048, list.NumEchoTwoTris);
        var last = (2048 * 6 - 1) * 3;
        Assert.Equal(2047f, list.EchoTwoTris[last]);

        list.Clear();
        Assert.Equal(0, list.NumEchoTwoTris);
    }

    [Fact]
    public void FreshEchoSystem_HasEverySlotFree()
    {
        var map = GeometryTestData.LoadTest03();
        var core = new EkCore(map);
        Assert.All(core.EchoSystem.Echo_Active, a => Assert.Equal(-1, a));
        Assert.Equal(0, core.EchoSystem.NumActiveEchos);
        Assert.Equal(0.0, core.TTimer);
    }

    [Fact]
    public void Spawn_FirstEchoAtF41ThenEvery42Frames_AndTheF0AndF150Counts()
    {
        var core = new EkCore(GeometryTestData.LoadTest03());
        var echo = core.EchoSystem;
        for (var f = 0; f <= 150; f++)
        {
            core.Update(HeldKeys.None);
            var at = $"spawn f{f}";

            if (f == 0)
            {
                // trace.jsonl f0: ttimer 1/60, req_echo_two_tris 32, all from the player circle.
                Assert.Equal(1.0 / 60.0, core.TTimer);
                Assert.Equal(32, core.DrawList.NumEchoTwoTris);
                var b = core.DrawList.EchoTwoTris;
                for (var r = 0; r < 32; r++)
                {
                    var o = r * 18;
                    for (var v = 0; v < 6; v++)
                        Assert.True(b[o + (v * 3) + 2] == 0.5f, $"{at} request {r} vertex {v} intensity {b[o + (v * 3) + 2]}");
                    for (var k = 0; k < 9; k++)
                        Assert.True(b[o + k] == b[o + 9 + k], $"{at} request {r}: the two triangles differ at float {k}");
                    // Every fan triangle starts at the player centre (15, 15).
                    Assert.True(b[o] == 15f && b[o + 1] == 15f, $"{at} request {r} centre ({b[o]}, {b[o + 1]})");
                }
            }

            if (f <= 40)
            {
                Assert.True(echo.NumActiveEchos == 0, $"{at}: {echo.NumActiveEchos} echoes before f41");
            }

            if (f == 41)
            {
                Assert.Equal(0.0, core.TTimer);
                Assert.Equal(1, echo.NumActiveEchos);
                Assert.Equal(new[] { 0 }, LiveSlots(echo));
                Assert.Equal(0f, echo.Echo_CurrentDistance[0]);
                Assert.Equal(1f, echo.Echo_CurrentStrength[0]);
                Assert.Equal(15f, echo.Echo_Pos_x[0]);
                Assert.Equal(15f, echo.Echo_Pos_y[0]);
            }

            if (f is > 41 and < 83)
                Assert.True(echo.NumActiveEchos == 1, $"{at}: {echo.NumActiveEchos} echoes");

            if (f == 83)
            {
                Assert.Equal(0.0, core.TTimer);
                Assert.Equal(2, echo.NumActiveEchos);
                Assert.Equal(new[] { 0, 1 }, LiveSlots(echo));
                Assert.Equal(0f, echo.Echo_CurrentDistance[1]);
            }

            if (f == 125)
            {
                Assert.Equal(0.0, core.TTimer);
                Assert.Equal(3, echo.NumActiveEchos);
                Assert.Equal(new[] { 0, 1, 2 }, LiveSlots(echo));
                Assert.Equal(0f, echo.Echo_CurrentDistance[2]);
            }
        }

        // Ticket comment (P0b measured): spawn f150 has 3 echoes, 68 wall segments, 218 requests (186 floor + 32 player).
        Assert.Equal(3, echo.NumActiveEchos);
        Assert.Equal(68, echo.NumWallSegments);
        Assert.Equal(218, core.DrawList.NumEchoTwoTris);
    }

    [Fact]
    public void ReplayingEveryRoute_EchoesCountsAndTTimerMatchTheTraceAtEveryStep()
    {
        var steps = 0;
        ReplayAllRoutes((route, f, line, core) =>
        {
            var at = $"{route} f{f}";
            var echo = core.EchoSystem;
            Assert.True(line.NumActiveEchos == echo.NumActiveEchos,
                $"{at} numActiveEchos: expected {line.NumActiveEchos}, got {echo.NumActiveEchos}");
            Assert.True(line.NumWallSegments == echo.NumWallSegments,
                $"{at} num_wall_segments: expected {line.NumWallSegments}, got {echo.NumWallSegments}");
            Assert.True(line.ReqEchoTwoTris == core.DrawList.NumEchoTwoTris,
                $"{at} req_echo_two_tris: expected {line.ReqEchoTwoTris}, got {core.DrawList.NumEchoTwoTris}");
            Assert.True(Math.Abs(line.TTimer - core.TTimer) <= TTimerTolerance,
                $"{at} ttimer: expected {line.TTimer:R}, got {core.TTimer:R}");

            var expectedSlots = line.Echoes.Select(e => e.I).OrderBy(i => i).ToList();
            var slots = LiveSlots(echo);
            Assert.True(expectedSlots.SequenceEqual(slots),
                $"{at} live slots: expected [{string.Join(",", expectedSlots)}], got [{string.Join(",", slots)}]");

            foreach (var e in line.Echoes)
            {
                Near(e.X, echo.Echo_Pos_x[e.I], $"{at} echo {e.I} pos.x");
                Near(e.Y, echo.Echo_Pos_y[e.I], $"{at} echo {e.I} pos.y");
                Near(e.Cur, echo.Echo_CurrentDistance[e.I], $"{at} echo {e.I} cur");
                Near(e.Str, echo.Echo_CurrentStrength[e.I], $"{at} echo {e.I} str");
            }

            steps++;
        });

        Assert.Equal(2745, steps);
    }

    [Fact]
    public void ReplayingEveryRoute_MatchesEveryDumpedEchoWallSegmentAndTwoTri()
    {
        var dumps = FindDumps();
        Assert.Equal(ExpectedDumpCount, dumps.Values.Sum(d => d.Count));

        var compared = 0;
        ReplayAllRoutes((route, f, _, core) =>
        {
            if (!dumps.TryGetValue(route, out var frames) || !frames.TryGetValue(f, out var path))
                return;

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            var at = Path.GetFileName(path);
            Assert.True(root.GetProperty("f").GetInt32() == f, $"{at}: \"f\" is {root.GetProperty("f").GetInt32()}, not {f}");

            var echo = core.EchoSystem;
            var segs = root.GetProperty("echoWallSegments");
            var num = segs.GetProperty("num").GetInt32();
            Assert.True(num == echo.NumWallSegments, $"{at} echoWallSegments.num: expected {num}, got {echo.NumWallSegments}");
            Shorts(segs, "pIndex", echo.Seg_pIndex, num, at + " echoWallSegments");
            Shorts(segs, "vIndex", echo.Seg_vIndex, num, at + " echoWallSegments");
            Floats(segs, "sFrac", echo.Seg_sFrac, num, at + " echoWallSegments");
            Floats(segs, "eFrac", echo.Seg_eFrac, num, at + " echoWallSegments");
            Floats(segs, "sStrength", echo.Seg_sStrength, num, at + " echoWallSegments");
            Floats(segs, "eStrength", echo.Seg_eStrength, num, at + " echoWallSegments");

            var tris = root.GetProperty("echoTwoTris");
            var requests = tris.GetProperty("requests").GetInt32();
            Assert.True(requests == core.DrawList.NumEchoTwoTris,
                $"{at} echoTwoTris.requests: expected {requests}, got {core.DrawList.NumEchoTwoTris}");
            Assert.Equal(3, tris.GetProperty("vertexSizeInFloats").GetInt32());
            Assert.Equal(0, tris.GetProperty("offset_Position").GetInt32());
            Assert.Equal(2, tris.GetProperty("offset_Intensity").GetInt32());
            Floats(tris, "floats", core.DrawList.EchoTwoTris, requests * 6 * 3, at + " echoTwoTris");

            compared++;
        });

        Assert.Equal(ExpectedDumpCount, compared);
    }

    private static void Near(double expected, double actual, string what)
    {
        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"{what}: expected {expected:R}, got {actual:R}");
    }

    private static void Floats(JsonElement parent, string name, float[] actual, int num, string at)
    {
        var expected = parent.GetProperty(name);
        Assert.True(expected.GetArrayLength() == num, $"{at}.{name}: dump length {expected.GetArrayLength()}, num {num}");
        for (var i = 0; i < num; i++)
        {
            var e = GeometryTestData.Num(expected[i]);
            double a = actual[i];
            Assert.True(Math.Abs(e - a) <= Tolerance, $"{at}.{name}[{i}]: expected {e:R}, got {a:R}");
        }
    }

    private static void Shorts(JsonElement parent, string name, short[] actual, int num, string at)
    {
        var expected = parent.GetProperty(name);
        Assert.True(expected.GetArrayLength() == num, $"{at}.{name}: dump length {expected.GetArrayLength()}, num {num}");
        for (var i = 0; i < num; i++)
        {
            var e = expected[i].GetInt32();
            Assert.True(e == actual[i], $"{at}.{name}[{i}]: expected {e}, got {actual[i]}");
        }
    }
}
