using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Game;

namespace EkEkEi.Tests;

/// <summary>
/// The P4 line-of-sight port (RayCastDriver, DrawList, the EkCore wiring) against the P0b reference:
/// <c>reference/p0/trace.jsonl</c>, <c>reference/p0/manifest.json</c> <c>inputLog</c> and the
/// <c>reference/p0/dumps/frame_&lt;route&gt;_&lt;NNNN&gt;.json</c> shots. Each trace line and dump is read after its main frame,
/// so it is compared with the core after the matching <see cref="EkCore.Update"/>.
/// </summary>
public class RayCastDriverTests
{
    /// <summary>Ticket acceptance: dumped line-of-sight and edgePolys floats within 1e-3.</summary>
    private const double DumpTolerance = 1e-3;

    /// <summary>
    /// The P0b dump set: 48 frame shots, counted from reference/p0/dumps: spawn 7, W/A/S/D 4 each, wallhug 5,
    /// corner 3, long 17. (The plan said 49; the directory holds 48 frame_*.json files.)
    /// </summary>
    private const int ExpectedDumpCount = 48;

    private sealed record TraceLine(int F, int NumLineOfSightTriangles, int NumEdgePolys, int ReqLevelTris);

    private sealed record InputEvent(int Frame, bool Down, HeldKeys Key);

    // Copied from PlayerCameraTests (private there), reading the line-of-sight fields instead.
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

            list.Add(new TraceLine(
                r.GetProperty("f").GetInt32(),
                r.GetProperty("num_lineOfSightTriangles").GetInt32(),
                r.GetProperty("num_edgePolys").GetInt32(),
                r.GetProperty("req_level_tris").GetInt32()));
        }

        return routes;
    }

    // Copied from PlayerCameraTests (private there).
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

    /// <summary>The dumped frame files by route, then frame, parsed from <c>frame_&lt;route&gt;_&lt;NNNN&gt;.json</c>.</summary>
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

    /// <summary>
    /// Replays every manifest route through <see cref="EkCore.Update"/>, applying the inputLog events whose frame is f
    /// just before main frame f, and calls <paramref name="check"/> after each frame.
    /// </summary>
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

    [Fact]
    public void SpawnStep0_Has99LineOfSightTrianglesAnd13EdgePolys()
    {
        var core = new EkCore(GeometryTestData.LoadTest03());
        core.Update(HeldKeys.None);

        // trace.jsonl line 1 and dumps/frame_spawn_0000.json: num_lineOfSightTriangles 99, num_edgePolys 13.
        Assert.Equal(99, core.RayCastDriver.NumLineOfSightTriangles);
        Assert.Equal(13, core.RayCastDriver.NumEdgePolys);
        // trace.jsonl line 1: num_stitchPoints 36, req_level_tris 99.
        Assert.Equal(36, core.RayCastDriver.NumStitchPoints);
        Assert.Equal(99, core.DrawList.LevelTriangles.Count);
    }

    [Fact]
    public void DriverConstants_MatchRayCastDriverJs()
    {
        Assert.Equal(4, RayCastDriver.NumRefineSteps);
        Assert.Equal(0.99, RayCastDriver.EdgeRefineFactor);
        Assert.Equal(360, RayCastDriver.MaxDivisions);
        Assert.Equal(24, RayCastDriver.ABuffer);
        Assert.Equal(384, RayCastDriver.ASize);
        Assert.Equal(4.0, RayCastDriver.MaxDelta);
        Assert.Equal(16.0, RayCastDriver.MaxDeltaSq);
        Assert.Equal(375.0, EkCore.LineOfSightDistance);
        Assert.Equal(360, EkCore.LineOfSightNumSegments);
        Assert.Equal(0.9, EkCore.DepthFloor);
        Assert.True(EkCore.DrawFloor);
    }

    [Fact]
    public void ScanDelta_UsesTheUnclampedDivisionCount()
    {
        var map = GeometryTestData.LoadTest03();
        var core = new EkCore(map);
        core.Update(HeldKeys.None);

        // rayCastDriver.js:77-80: numDivs is clamped to 360, but scanDelta is 2π/num_divisions as passed. 361 keeps the
        // scan within the 384-entry arrays at spawn (99 triangles at 360 divisions).
        var driver = new RayCastDriver(map, core.Geo);
        driver.ScanArea(core.Player.Pos, EkCore.LineOfSightDistance, 361, true);
        Assert.Equal(360, driver.NumDivs);
        Assert.Equal(RayCastDriver.TwoPi * (1.0 / 361), driver.ScanDelta);
    }

    [Fact]
    public void ReplayingEveryRoute_CountsAndDrawListMatchTheTraceAtEveryStep()
    {
        var steps = 0;
        ReplayAllRoutes((route, f, line, core) =>
        {
            var at = $"{route} f{f}";
            var driver = core.RayCastDriver;
            Assert.True(line.NumLineOfSightTriangles == driver.NumLineOfSightTriangles,
                $"{at} num_lineOfSightTriangles: expected {line.NumLineOfSightTriangles}, got {driver.NumLineOfSightTriangles}");
            Assert.True(line.NumEdgePolys == driver.NumEdgePolys,
                $"{at} num_edgePolys: expected {line.NumEdgePolys}, got {driver.NumEdgePolys}");

            var tris = core.DrawList.LevelTriangles;
            Assert.True(tris.Count == driver.NumLineOfSightTriangles,
                $"{at} draw list: {tris.Count} level triangles for {driver.NumLineOfSightTriangles} line-of-sight triangles");
            Assert.True(tris.Count == line.ReqLevelTris, $"{at} req_level_tris: expected {line.ReqLevelTris}, got {tris.Count}");
            for (var t = 0; t < tris.Count; t++)
            {
                var tri = tris[t];
                Assert.True(tri.Depth == 0.9, $"{at} level triangle {t} depth {tri.Depth:R}");
                Assert.True((tri.R, tri.G, tri.B, tri.A) == (1.0, 1.0, 1.0, 1.0), $"{at} level triangle {t} colour");
                Assert.True(tri.V0X == driver.LineOfSightTriangles_v0_x[t] && tri.V0Y == driver.LineOfSightTriangles_v0_y[t] &&
                            tri.V1X == driver.LineOfSightTriangles_v1_x[t] && tri.V1Y == driver.LineOfSightTriangles_v1_y[t] &&
                            tri.V2X == driver.LineOfSightTriangles_v2_x[t] && tri.V2Y == driver.LineOfSightTriangles_v2_y[t],
                    $"{at} level triangle {t} vertices differ from line-of-sight triangle {t}");
            }

            steps++;
        });

        Assert.Equal(2745, steps);
    }

    [Fact]
    public void ReplayingEveryRoute_MatchesEveryDumpedFrame()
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
            var at = $"{Path.GetFileName(path)}";
            Assert.True(root.GetProperty("f").GetInt32() == f, $"{at}: \"f\" is {root.GetProperty("f").GetInt32()}, not {f}");

            var driver = core.RayCastDriver;

            var los = root.GetProperty("lineOfSight");
            var numLos = los.GetProperty("num").GetInt32();
            Assert.True(numLos == driver.NumLineOfSightTriangles, $"{at} lineOfSight.num: expected {numLos}, got {driver.NumLineOfSightTriangles}");
            Floats(los, "v0_x", driver.LineOfSightTriangles_v0_x, numLos, at + " lineOfSight");
            Floats(los, "v0_y", driver.LineOfSightTriangles_v0_y, numLos, at + " lineOfSight");
            Floats(los, "v1_x", driver.LineOfSightTriangles_v1_x, numLos, at + " lineOfSight");
            Floats(los, "v1_y", driver.LineOfSightTriangles_v1_y, numLos, at + " lineOfSight");
            Floats(los, "v2_x", driver.LineOfSightTriangles_v2_x, numLos, at + " lineOfSight");
            Floats(los, "v2_y", driver.LineOfSightTriangles_v2_y, numLos, at + " lineOfSight");

            var edges = root.GetProperty("edgePolys");
            var numEdges = edges.GetProperty("num").GetInt32();
            Assert.True(numEdges == driver.NumEdgePolys, $"{at} edgePolys.num: expected {numEdges}, got {driver.NumEdgePolys}");
            Floats(edges, "p0_x", driver.EdgePolys_p0_x, numEdges, at + " edgePolys");
            Floats(edges, "p0_y", driver.EdgePolys_p0_y, numEdges, at + " edgePolys");
            Floats(edges, "p1_x", driver.EdgePolys_p1_x, numEdges, at + " edgePolys");
            Floats(edges, "p1_y", driver.EdgePolys_p1_y, numEdges, at + " edgePolys");
            Floats(edges, "n0_x", driver.EdgePolys_n0_x, numEdges, at + " edgePolys");
            Floats(edges, "n0_y", driver.EdgePolys_n0_y, numEdges, at + " edgePolys");
            Floats(edges, "n1_x", driver.EdgePolys_n1_x, numEdges, at + " edgePolys");
            Floats(edges, "n1_y", driver.EdgePolys_n1_y, numEdges, at + " edgePolys");
            Floats(edges, "f_x", driver.EdgePolys_f_x, numEdges, at + " edgePolys");
            Floats(edges, "f_y", driver.EdgePolys_f_y, numEdges, at + " edgePolys");
            Floats(edges, "f0", driver.EdgePolys_f0, numEdges, at + " edgePolys");
            Floats(edges, "f1", driver.EdgePolys_f1, numEdges, at + " edgePolys");
            Ints(edges, "pIndex", driver.EdgePolys_pIndex, numEdges, at + " edgePolys");
            Ints(edges, "vIndex", driver.EdgePolys_vIndex, numEdges, at + " edgePolys");

            compared++;
        });

        Assert.Equal(ExpectedDumpCount, compared);
    }

    private static void Floats(JsonElement parent, string name, float[] actual, int num, string at)
    {
        var expected = parent.GetProperty(name);
        Assert.True(expected.GetArrayLength() == num, $"{at}.{name}: dump length {expected.GetArrayLength()}, num {num}");
        for (var i = 0; i < num; i++)
        {
            var e = GeometryTestData.Num(expected[i]);
            double a = actual[i];
            Assert.True(Math.Abs(e - a) <= DumpTolerance, $"{at}.{name}[{i}]: expected {e:R}, got {a:R}");
        }
    }

    private static void Ints(JsonElement parent, string name, int[] actual, int num, string at)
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
