using System.Text.Json;
using EkEkEi.Engine;
using EkEkEi.Game;
using EkEkEi.Geometry;

namespace EkEkEi.Tests;

/// <summary>
/// The P3 player + camera port (Player, EkCore) against the P0b reference: <c>reference/p0/trace.jsonl</c> and
/// <c>reference/p0/manifest.json</c> <c>inputLog</c> (repo copies of asset a-9fde6f9c7d00f741). Every trace line is
/// read after its main frame, so it is compared with the core after the matching <see cref="EkCore.Update"/>.
/// </summary>
public class PlayerCameraTests
{
    /// <summary>Ticket acceptance: player position within 1e-4 of the trace (also used for camera and camera_last).</summary>
    private const double Tolerance = 1e-4;

    // Ticket comment (P0b measurement): lines per route in trace.jsonl, 2745 in all.
    private static readonly Dictionary<string, int> ExpectedRouteLines = new()
    {
        ["spawn"] = 151,
        ["W"] = 91,
        ["A"] = 91,
        ["S"] = 91,
        ["D"] = 91,
        ["wallhug"] = 420,
        ["corner"] = 200,
        ["long"] = 1610,
    };

    private sealed record TraceLine(int F, double[] Player, double[] Camera, double[] CameraLast, int Found);

    private sealed record InputEvent(int Frame, bool Down, HeldKeys Key);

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
                Pair(r.GetProperty("player")),
                Pair(r.GetProperty("camera")),
                Pair(r.GetProperty("camera_last")),
                r.GetProperty("found").GetInt32()));
        }

        return routes;
    }

    private static double[] Pair(JsonElement e) => [e[0].GetDouble(), e[1].GetDouble()];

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

    private static void Near(double expected, double actual, string what) =>
        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"{what}: expected {expected:R}, got {actual:R}");

    [Theory]
    [InlineData(HeldKeys.D, 255.0, 15.0)]
    [InlineData(HeldKeys.W, 15.0, 255.0)]
    [InlineData(HeldKeys.A, -225.0, 15.0)]
    [InlineData(HeldKeys.S, 15.0, -225.0)]
    public void HoldingAKeyFor60Steps_EndsWhereTheTraceDoes(HeldKeys key, double x, double y)
    {
        var core = new EkCore(GeometryTestData.LoadTest03());
        Near(15.0, core.Player.Pos.X, "spawn x");
        Near(15.0, core.Player.Pos.Y, "spawn y");

        for (var i = 0; i < 60; i++)
            core.Update(key);

        Near(x, core.Player.Pos.X, $"{key} x60 x");
        Near(y, core.Player.Pos.Y, $"{key} x60 y");
        Near(x, core.CameraX, $"{key} x60 camera x");
        Near(y, core.CameraY, $"{key} x60 camera y");
    }

    [Fact]
    public void PlayerResetValues_MatchPlayerJs()
    {
        var core = new EkCore(GeometryTestData.LoadTest03());
        var p = core.Player;
        Assert.Equal(15.0, p.Pos.X);
        Assert.Equal(15.0, p.Pos.Y);
        Assert.Equal(4.0, p.Speed);
        Assert.Equal(10.0, p.CharRadius);
        Assert.Equal(32, p.NumDivs);
        Assert.Equal((1.0, 0.2, 0.4, 1.0), (p.ColR, p.ColG, p.ColB, p.ColA));
        Assert.Equal(0.5, p.Depth);
        Assert.Equal(656.0, EkCore.ScreenHalfExtent);
    }

    [Fact]
    public void ReplayingTheInputLog_MatchesTheTraceOnEveryRoute()
    {
        var trace = ReadTrace();
        var inputLog = ReadInputLog();

        Assert.Equal(ExpectedRouteLines.Count, trace.Count);
        Assert.Equal(2745, trace.Values.Sum(l => l.Count));

        var maxPasses = 0;
        foreach (var (route, lines) in trace)
        {
            Assert.True(ExpectedRouteLines.TryGetValue(route, out var expectedCount), $"unexpected route {route}");
            Assert.Equal(expectedCount, lines.Count);
            Assert.True(inputLog.ContainsKey(route), $"{route}: no inputLog");

            var core = new EkCore(GeometryTestData.LoadTest03());
            var keys = HeldKeys.None;
            var events = inputLog[route];
            for (var f = 0; f < lines.Count; f++)
            {
                var line = lines[f];
                Assert.Equal(f, line.F);

                // An inputLog event at frame f is dispatched just before main frame f runs.
                foreach (var e in events.Where(e => e.Frame == f))
                    keys = e.Down ? keys | e.Key : keys & ~e.Key;

                core.Update(keys);

                var at = $"{route} f{f}";
                Near(line.Player[0], core.Player.Pos.X, at + " player.x");
                Near(line.Player[1], core.Player.Pos.Y, at + " player.y");
                Near(line.Camera[0], core.CameraX, at + " camera.x");
                Near(line.Camera[1], core.CameraY, at + " camera.y");
                Near(line.CameraLast[0], core.CameraLastX, at + " camera_last.x");
                Near(line.CameraLast[1], core.CameraLastY, at + " camera_last.y");
                Assert.True(line.Found == core.FoundCount, $"{at} found: expected {line.Found}, got {core.FoundCount}");
            }

            maxPasses = Math.Max(maxPasses, core.Player.MaxPassesSeen);
        }

        // The reference routes never reach the push-out cap (the corner route has up to 9 contacts in a frame).
        Assert.True(maxPasses >= 1, "no push-out pass was counted");
        Assert.True(maxPasses < Player.MaxPushOutPasses, $"a route reached {maxPasses} passes (cap {Player.MaxPushOutPasses})");
    }

    [Fact]
    public void ScreenQuery_OverwritesThePlayersFoundPolys()
    {
        // The player's per-pass query and the screen query share the tree's one FoundPolys buffer; after Update it holds
        // the screen AABB's result, the same as a fresh query with that AABB.
        var map = GeometryTestData.LoadTest03();
        var core = new EkCore(map);
        core.Update(HeldKeys.D);
        var afterUpdate = map.Tree.FoundPolys.ToArray();
        Assert.NotNull(core.ScreenAabb);
        map.Tree.LocatePolysInArea(core.ScreenAabb!);
        Assert.Equal(map.Tree.FoundPolys.ToArray(), afterUpdate);
        Assert.Equal(29, core.FoundCount);

        // The player's own query (circle AABB) finds fewer polys than the screen query.
        core.Player.TryMovePos(new Vec2d(0.0, 0.0));
        Assert.True(map.Tree.NumFoundPolys < 29, $"player query found {map.Tree.NumFoundPolys}");
    }

    [Fact]
    public void PushOutCap_StopsAnArtificialTwoContactWedge()
    {
        var pos = new Vec2d(0.0, 0.0);
        var calls = 0;
        // Always two contacts: the second is deeper, so every pass pushes along (0,1) by 2 × 1.1.
        var passes = Player.RunPushOut(pos, (depths, normals) =>
        {
            calls++;
            depths.Add(1.0);
            normals.Add(new Vec2d(1.0, 0.0));
            depths.Add(2.0);
            normals.Add(new Vec2d(0.0, 1.0));
            return 2;
        }, Player.MaxPushOutPasses);

        Assert.Equal(Player.MaxPushOutPasses, passes);
        Assert.Equal(Player.MaxPushOutPasses, calls);
        Assert.Equal(0.0, pos.X);
        Near(Player.MaxPushOutPasses * (2.0 * 1.1), pos.Y, "wedge y");
    }

    [Fact]
    public void PushOut_KeepsTheFirstOfEqualDeepestAndStopsBelowTwoContacts()
    {
        // Equal depths: strict > from index 0 keeps index 0 (player.js:66).
        var pos = new Vec2d(0.0, 0.0);
        var passes = Player.RunPushOut(pos, (depths, normals) =>
        {
            depths.Add(2.0);
            normals.Add(new Vec2d(1.0, 0.0));
            depths.Add(2.0);
            normals.Add(new Vec2d(0.0, 1.0));
            return 2;
        }, 1);
        Assert.Equal(1, passes);
        Assert.Equal(2.0 * 1.1, pos.X);
        Assert.Equal(0.0, pos.Y);

        // One contact: one push, then stop. No contact: one pass, no move.
        var one = new Vec2d(0.0, 0.0);
        Assert.Equal(1, Player.RunPushOut(one, (depths, normals) =>
        {
            depths.Add(3.0);
            normals.Add(new Vec2d(0.0, -1.0));
            return 1;
        }, Player.MaxPushOutPasses));
        Assert.Equal(0.0, one.X);
        Assert.Equal(-(3.0 * 1.1), one.Y);

        var none = new Vec2d(5.0, 6.0);
        Assert.Equal(1, Player.RunPushOut(none, (_, _) => 0, Player.MaxPushOutPasses));
        Assert.Equal(5.0, none.X);
        Assert.Equal(6.0, none.Y);
    }
}
