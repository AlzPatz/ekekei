using System.Text.Json;
using EkEkEi.Geometry;
using static EkEkEi.Tests.GeometryTestData;

namespace EkEkEi.Tests;

/// <summary>
/// Every recorded geo.* call in reference/p0/dumps/geometry.json (536 rows, inputs from mulberry32(20151114)) is
/// replayed in order on one Geo over the loaded test_03 map, and must give the same returned value and result fields.
/// Each call gets a fresh result object, as in the harness; poly inputs are map poly indices.
/// </summary>
public class GeometryReferenceTests
{
    [Fact]
    public void Table_HasTheMeasuredCallCounts()
    {
        using var dump = LoadDump("geometry.json");
        var calls = dump.RootElement.GetProperty("calls");
        Assert.Equal(536, calls.GetArrayLength());

        var counts = calls.EnumerateArray()
            .GroupBy(c => c.GetProperty("call").GetProperty("fn").GetString()!)
            .ToDictionary(g => g.Key, g => g.Count());

        var expected = new Dictionary<string, int>
        {
            ["rayCast_NearestPolyWithinBand"] = 90,
            ["testCollision_CirclePoly"] = 80,
            ["calcLineIntersect"] = 66,
            ["rayCast_LineSegment"] = 60,
            ["rayCast_Polygon"] = 60,
            ["rayCast_NearestPolygonOfSet"] = 50,
            ["rayCast_NearestPolygonOfSet_ClippedDistance"] = 50,
            ["checkCircleOverlapsLine"] = 40,
            ["SAT_CirclePoly"] = 40,
        };
        Assert.Equal(expected.OrderBy(k => k.Key), counts.OrderBy(k => k.Key));

        var overlapsTrue = calls.EnumerateArray().Count(c =>
            c.GetProperty("call").GetProperty("fn").GetString() == "checkCircleOverlapsLine" &&
            c.GetProperty("returned").GetBoolean());
        Assert.Equal(17, overlapsTrue);
    }

    [Fact]
    public void EveryRow_ReplaysToTheRecordedResult()
    {
        var map = LoadTest03();
        var geo = new Geo(map.Polys);
        using var dump = LoadDump("geometry.json");
        var calls = dump.RootElement.GetProperty("calls");

        var row = 0;
        foreach (var entry in calls.EnumerateArray())
        {
            var call = entry.GetProperty("call");
            var fn = call.GetProperty("fn").GetString()!;
            var w = $"row {row} {fn}";
            var returned = entry.GetProperty("returned");
            var result = entry.GetProperty("result");

            switch (fn)
            {
                case "calcLineIntersect":
                {
                    var o = new Vec2d(0, 0);
                    var ret = Geo.CalcLineIntersect(Vec(call.GetProperty("s0")), Vec(call.GetProperty("e0")),
                        Vec(call.GetProperty("s1")), Vec(call.GetProperty("e1")), o);
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    Near(result.GetProperty("out_point"), o, $"{w} out_point");
                    break;
                }
                case "rayCast_LineSegment":
                {
                    var r = new RayCastResult();
                    var ret = geo.RayCast_LineSegment(Vec(call.GetProperty("pos")), Vec(call.GetProperty("unit")),
                        Vec(call.GetProperty("start")), Vec(call.GetProperty("end")), r);
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    CheckRay(result, r, w);
                    break;
                }
                case "rayCast_Polygon":
                {
                    var r = new RayCastResult();
                    var ret = geo.RayCast_Polygon(Vec(call.GetProperty("pos")), Vec(call.GetProperty("unit")),
                        map.Polys[call.GetProperty("poly").GetInt32()], r);
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    CheckRay(result, r, w);
                    break;
                }
                case "rayCast_NearestPolygonOfSet":
                {
                    var r = new RayCastResult();
                    var polys = Ints(call.GetProperty("polys"));
                    var ret = geo.RayCast_NearestPolygonOfSet(Vec(call.GetProperty("pos")), Vec(call.GetProperty("unit")),
                        polys.Length, polys, r);
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    CheckRay(result, r, w);
                    break;
                }
                case "rayCast_NearestPolygonOfSet_ClippedDistance":
                {
                    var r = new RayCastResult();
                    var polys = Ints(call.GetProperty("polys"));
                    var ret = geo.RayCast_NearestPolygonOfSet_ClippedDistance(Vec(call.GetProperty("pos")),
                        Vec(call.GetProperty("unit")), polys.Length, polys, r, call.GetProperty("maxDistance").GetDouble());
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    CheckRay(result, r, w);
                    break;
                }
                case "rayCast_NearestPolyWithinBand":
                {
                    var r = new RayCastResultEcho();
                    var polys = Ints(call.GetProperty("polys"));
                    geo.RayCast_NearestPolyWithinBand(Vec(call.GetProperty("pos")), Vec(call.GetProperty("unit")),
                        polys.Length, polys, call.GetProperty("minDistance").GetDouble(),
                        call.GetProperty("maxDistance").GetDouble(), r);
                    Assert.True(result.GetProperty("type").GetInt32() == r.Type, $"{w}: type {r.Type}");
                    Near(result.GetProperty("point"), r.Point, $"{w} point");
                    Near(Num(result.GetProperty("distance")), r.Distance, $"{w} distance");
                    Near(Num(result.GetProperty("fraction")), r.Fraction, $"{w} fraction");
                    Assert.True(result.GetProperty("pIndex").GetInt32() == r.PIndex, $"{w}: pIndex");
                    Assert.True(result.GetProperty("vIndex").GetInt32() == r.VIndex, $"{w}: vIndex");
                    break;
                }
                case "testCollision_CirclePoly":
                {
                    var p = map.Polys[call.GetProperty("poly").GetInt32()];
                    var cp = new List<Vec2d>();
                    var cd = new List<double>();
                    var cn = new List<Vec2d>();
                    var ret = geo.TestCollision_CirclePoly(Vec(call.GetProperty("pos")), call.GetProperty("rad").GetDouble(),
                        p.Verts, p.EdgeNormals, p.Num, p.ContainsParralellEdges, p.NumParralellEdges,
                        p.ParralellEdges_0, p.ParralellEdges_1, cp, cd, cn);
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");

                    var ep = result.GetProperty("contact_points");
                    var ed = result.GetProperty("contact_depths");
                    var en = result.GetProperty("contact_normals");
                    Assert.True(ep.GetArrayLength() == cp.Count, $"{w}: contact_points count");
                    Assert.True(ed.GetArrayLength() == cd.Count, $"{w}: contact_depths count");
                    Assert.True(en.GetArrayLength() == cn.Count, $"{w}: contact_normals count");
                    for (var k = 0; k < cp.Count; k++)
                    {
                        Near(ep[k], cp[k], $"{w} contact_points[{k}]");
                        Near(Num(ed[k]), cd[k], $"{w} contact_depths[{k}]");
                        Near(en[k], cn[k], $"{w} contact_normals[{k}]");
                    }

                    break;
                }
                case "checkCircleOverlapsLine":
                {
                    var ret = geo.CheckCircleOverlapsLine(Vec(call.GetProperty("normal")), Vec(call.GetProperty("start")),
                        Vec(call.GetProperty("end")), Vec(call.GetProperty("pos")), call.GetProperty("rad").GetDouble());
                    Assert.True(returned.GetBoolean() == ret, $"{w}: returned");
                    break;
                }
                case "SAT_CirclePoly":
                {
                    var p = map.Polys[call.GetProperty("poly").GetInt32()];
                    var ret = geo.SAT_CirclePoly(Vec(call.GetProperty("pos")), call.GetProperty("rad").GetDouble(),
                        p.Num, p.Verts, Vec(call.GetProperty("tocheck")));
                    Near(Num(returned), ret, $"{w} returned");
                    break;
                }
                default:
                    Assert.Fail($"{w}: unknown fn");
                    break;
            }

            row++;
        }

        Assert.Equal(536, row);
    }

    private static void CheckRay(JsonElement expected, RayCastResult r, string w)
    {
        Near(expected.GetProperty("point"), r.Point, $"{w} point");
        Near(Num(expected.GetProperty("distance")), r.Distance, $"{w} distance");
        Near(Num(expected.GetProperty("fraction")), r.Fraction, $"{w} fraction");
        Assert.True(expected.GetProperty("pIndex").GetInt32() == r.PIndex, $"{w}: pIndex");
        Assert.True(expected.GetProperty("vIndex").GetInt32() == r.VIndex, $"{w}: vIndex");
    }
}
