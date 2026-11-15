using System.Text.Json;
using EkEkEi.Geometry;

namespace EkEkEi.Tests;

/// <summary>
/// Shared helpers for the geometry tests: the P0b reference dumps (reference/p0/dumps, copies of asset
/// a-9fde6f9c7d00f741) and the test_03 level loaded through the app's own level path.
/// </summary>
internal static class GeometryTestData
{
    /// <summary>Absolute tolerance for every reference compare (ticket acceptance: 1e-6).</summary>
    public const double Tolerance = 1e-6;

    public static JsonDocument LoadDump(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot.Find(), "reference", "p0", "dumps", name)));

    public static LevelMap LoadTest03()
    {
        using var level = EkEkEiApp.LoadLevel(AppContext.BaseDirectory);
        return LevelMap.Load(level.RootElement);
    }

    /// <summary>A vec given either as an [x,y] array or as an {x,y} object.</summary>
    public static Vec2d Vec(JsonElement e) => e.ValueKind == JsonValueKind.Array
        ? new Vec2d(Num(e[0]), Num(e[1]))
        : new Vec2d(Num(e.GetProperty("x")), Num(e.GetProperty("y")));

    /// <summary>A JSON number; null (how JSON.stringify writes NaN/Infinity) reads as NaN.</summary>
    public static double Num(JsonElement e) => e.ValueKind == JsonValueKind.Null ? double.NaN : e.GetDouble();

    public static int[] Ints(JsonElement e) => e.EnumerateArray().Select(x => x.GetInt32()).ToArray();

    public static void Near(double expected, double actual, string what)
    {
        if (double.IsNaN(expected))
        {
            Assert.True(double.IsNaN(actual), $"{what}: expected NaN, got {actual:R}");
            return;
        }

        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"{what}: expected {expected:R}, got {actual:R}");
    }

    public static void Near(JsonElement expected, Vec2d actual, string what)
    {
        var e = Vec(expected);
        Near(e.X, actual.X, what + ".x");
        Near(e.Y, actual.Y, what + ".y");
    }
}
