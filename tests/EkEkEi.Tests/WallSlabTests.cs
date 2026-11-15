using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Game;

namespace EkEkEi.Tests;

/// <summary>
/// The P6 wall slab port (EkCore.CreateSkewedWallSegments, the updateDebug full-wall branch, DrawList.WallTris) against
/// the P0b reference (asset a-9fde6f9c7d00f741): <c>reference/p0/trace.jsonl</c> (<c>num_filtered_wall_segments</c>,
/// <c>req_wall_tris</c>), <c>reference/p0/manifest.json</c> <c>inputLog</c> and the
/// <c>reference/p0/dumps/frame_&lt;route&gt;_&lt;NNNN&gt;.json</c> shots (<c>filteredWallSegments</c>,
/// <c>wallTriangleRequests</c>). Each trace line and dump is read after its main frame.
/// </summary>
public class WallSlabTests
{
    /// <summary>Ticket acceptance: the filtered segment arrays within 1e-3.</summary>
    private const double SegmentTolerance = 1e-3;

    /// <summary>Ticket acceptance: the wall triangle list within 1e-4.</summary>
    private const double TriTolerance = 1e-4;

    /// <summary>The P0b dump set: 48 frame shots (spawn 7, W/A/S/D 4 each, wallhug 5, corner 3, long 17).</summary>
    private const int ExpectedDumpCount = 48;

    private sealed record TraceLine(int F, int NumFilteredWallSegments, int ReqWallTris);

    private sealed record InputEvent(int Frame, bool Down, HeldKeys Key);

    // Copied from EchoSystemTests (private there), reading the wall slab fields instead.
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
                r.GetProperty("num_filtered_wall_segments").GetInt32(),
                r.GetProperty("req_wall_tris").GetInt32()));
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

    // Copied from EchoSystemTests (private there).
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
    public void Constants_MatchEkCoreJsAndEGraphicsJs()
    {
        // ek_core.js:16, :10, :334/:353; e_graphics.js:145.
        Assert.Equal(1024, EkCore.MaxNumFilteredWallSegments);
        Assert.Equal(1000.0, EkCore.WallRenderHeight);
        Assert.Equal(2048, DrawList.MaxWallTris);
        Assert.Equal(0.8, EkCore.DepthWallTri);

        var core = new EkCore(GeometryTestData.LoadTest03());
        Assert.Equal(1024, core.FilteredWallSeg_s0_x.Length);
        Assert.Equal(1024, core.FilteredWallSeg_e_f.Length);
    }

    [Fact]
    public void Spawn_F150_Has68FilteredSegmentsAnd136WallTris()
    {
        var core = new EkCore(GeometryTestData.LoadTest03());
        for (var f = 0; f <= 150; f++)
            core.Update(HeldKeys.None);

        // Ticket comment (P0b measured, overrides the body's 33): 68 filtered segments, 136 wall triangles.
        Assert.Equal(68, core.NumFilteredWallSegments);
        Assert.Equal(136, core.DrawList.WallTris.Count);
    }

    [Fact]
    public void ReplayingEveryRoute_FilteredSegmentsAndWallTrisMatchTheTraceAtEveryStep()
    {
        var steps = 0;
        var maxFiltered = 0;
        var maxTris = 0;
        ReplayAllRoutes((route, f, line, core) =>
        {
            var at = $"{route} f{f}";
            var filtered = core.NumFilteredWallSegments;
            var tris = core.DrawList.WallTris.Count;
            Assert.True(line.NumFilteredWallSegments == filtered,
                $"{at} num_filtered_wall_segments: expected {line.NumFilteredWallSegments}, got {filtered}");
            Assert.True(line.ReqWallTris == tris, $"{at} req_wall_tris: expected {line.ReqWallTris}, got {tris}");
            Assert.True(tris == 2 * filtered, $"{at}: {tris} wall tris for {filtered} filtered segments");

            maxFiltered = Math.Max(maxFiltered, filtered);
            maxTris = Math.Max(maxTris, tris);
            steps++;
        });

        Assert.Equal(2745, steps);
        // Ticket comment: maxima over all routes are filtered 316 and wall tris 632 (no cap hit).
        Assert.Equal(316, maxFiltered);
        Assert.Equal(632, maxTris);
    }

    [Fact]
    public void ReplayingEveryRoute_MatchesEveryDumpedFilteredSegmentAndWallTri()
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

            var segs = root.GetProperty("filteredWallSegments");
            var num = segs.GetProperty("num").GetInt32();
            Assert.True(num == core.NumFilteredWallSegments,
                $"{at} filteredWallSegments.num: expected {num}, got {core.NumFilteredWallSegments}");
            var seg = at + " filteredWallSegments";
            Floats(segs, "s0_x", core.FilteredWallSeg_s0_x, num, seg);
            Floats(segs, "s0_y", core.FilteredWallSeg_s0_y, num, seg);
            Floats(segs, "s1_x", core.FilteredWallSeg_s1_x, num, seg);
            Floats(segs, "s1_y", core.FilteredWallSeg_s1_y, num, seg);
            Floats(segs, "e0_x", core.FilteredWallSeg_e0_x, num, seg);
            Floats(segs, "e0_y", core.FilteredWallSeg_e0_y, num, seg);
            Floats(segs, "e1_x", core.FilteredWallSeg_e1_x, num, seg);
            Floats(segs, "e1_y", core.FilteredWallSeg_e1_y, num, seg);
            Floats(segs, "s_f", core.FilteredWallSeg_s_f, num, seg);
            Floats(segs, "e_f", core.FilteredWallSeg_e_f, num, seg);

            var expected = root.GetProperty("wallTriangleRequests");
            var tris = core.DrawList.WallTris;
            Assert.True(expected.GetArrayLength() == tris.Count,
                $"{at} wallTriangleRequests: dump length {expected.GetArrayLength()}, got {tris.Count}");
            for (var i = 0; i < tris.Count; i++)
            {
                var e = expected[i];
                var t = tris[i];
                var w = $"{at} wallTriangleRequests[{i}]";
                Near(e, "v0_x", t.V0X, w);
                Near(e, "v0_y", t.V0Y, w);
                Near(e, "v1_x", t.V1X, w);
                Near(e, "v1_y", t.V1Y, w);
                Near(e, "v2_x", t.V2X, w);
                Near(e, "v2_y", t.V2Y, w);
                Near(e, "depth", t.Depth, w);
                Near(e, "r0", t.R0, w);
                Near(e, "g0", t.G0, w);
                Near(e, "b0", t.B0, w);
                Near(e, "a0", t.A0, w);
                Near(e, "r1", t.R1, w);
                Near(e, "g1", t.G1, w);
                Near(e, "b1", t.B1, w);
                Near(e, "a1", t.A1, w);
                Near(e, "r2", t.R2, w);
                Near(e, "g2", t.G2, w);
                Near(e, "b2", t.B2, w);
                Near(e, "a2", t.A2, w);
            }

            compared++;
        });

        Assert.Equal(ExpectedDumpCount, compared);
    }

    [Fact]
    public void WallTris_CapAt2048_AndClearEmptiesThem()
    {
        var list = new DrawList();
        for (var i = 0; i < DrawList.MaxWallTris + 1; i++)
        {
            float v = i;
            list.AddWallTri(v, v, v, v, v, v, 0.8, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        }

        // The 2049th request is skipped (with the console warning).
        Assert.Equal(2048, list.WallTris.Count);
        Assert.Equal(2047f, list.WallTris[^1].V0X);

        list.Clear();
        Assert.Empty(list.WallTris);
    }

    [Fact]
    public void AddWallTri_MapsTheJsPerVertexARGBOrder()
    {
        // requestDraw_DebugTriWorld takes per vertex (a, r, g, b) (e_graphics.js:1809, drawrequest.js:84-95).
        var list = new DrawList();
        list.AddWallTri(1, 2, 3, 4, 5, 6, 0.8, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0, 1.1, 1.2);
        var t = list.WallTris[0];
        Assert.Equal((1f, 2f, 3f, 4f, 5f, 6f), (t.V0X, t.V0Y, t.V1X, t.V1Y, t.V2X, t.V2Y));
        Assert.Equal(0.8, t.Depth);
        Assert.Equal((0.1, 0.2, 0.3, 0.4), (t.A0, t.R0, t.G0, t.B0));
        Assert.Equal((0.5, 0.6, 0.7, 0.8), (t.A1, t.R1, t.G1, t.B1));
        Assert.Equal((0.9, 1.0, 1.1, 1.2), (t.A2, t.R2, t.G2, t.B2));
    }

    private static void Near(JsonElement parent, string name, double actual, string at)
    {
        var e = GeometryTestData.Num(parent.GetProperty(name));
        Assert.True(Math.Abs(e - actual) <= TriTolerance, $"{at}.{name}: expected {e:R}, got {actual:R}");
    }

    private static void Floats(JsonElement parent, string name, float[] actual, int num, string at)
    {
        var expected = parent.GetProperty(name);
        Assert.True(expected.GetArrayLength() == num, $"{at}.{name}: dump length {expected.GetArrayLength()}, num {num}");
        for (var i = 0; i < num; i++)
        {
            var e = GeometryTestData.Num(expected[i]);
            double a = actual[i];
            Assert.True(Math.Abs(e - a) <= SegmentTolerance, $"{at}.{name}[{i}]: expected {e:R}, got {a:R}");
        }
    }
}
