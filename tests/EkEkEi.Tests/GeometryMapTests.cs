using System.Text.Json;
using EkEkEi.Geometry;
using static EkEkEi.Tests.GeometryTestData;

namespace EkEkEi.Tests;

/// <summary>test_03 loads into the same wall polys as the original's map.polys (reference/p0/dumps/map.json).</summary>
public class GeometryMapTests
{
    [Fact]
    public void Test03_LoadsTo58Polys()
    {
        var map = LoadTest03();
        using var dump = LoadDump("map.json");

        Assert.Equal(58, map.NumPolys);
        Assert.Equal(dump.RootElement.GetProperty("numPolys").GetInt32(), map.NumPolys);
        Assert.Equal(LevelMap.MapScalar, dump.RootElement.GetProperty("mapScalar").GetDouble());
    }

    [Fact]
    public void EveryPoly_MatchesReference()
    {
        var map = LoadTest03();
        using var dump = LoadDump("map.json");
        var polys = dump.RootElement.GetProperty("polys");
        Assert.Equal(polys.GetArrayLength(), map.NumPolys);

        for (var i = 0; i < map.NumPolys; i++)
        {
            var e = polys[i];
            var a = map.Polys[i];
            var w = $"poly {i}";

            Assert.Equal(e.GetProperty("index").GetInt32(), a.Index);
            Assert.Equal(e.GetProperty("type").GetInt32(), a.Type);
            Assert.Equal(e.GetProperty("num").GetInt32(), a.Num);

            var verts = e.GetProperty("verts");
            Assert.Equal(verts.GetArrayLength(), a.Verts.Count);
            for (var v = 0; v < a.Verts.Count; v++)
                Near(verts[v], a.Verts[v], $"{w} verts[{v}]");

            var normals = e.GetProperty("edge_normals");
            Assert.Equal(normals.GetArrayLength(), a.EdgeNormals.Count);
            for (var v = 0; v < a.EdgeNormals.Count; v++)
                Near(normals[v], a.EdgeNormals[v], $"{w} edge_normals[{v}]");

            var edges = e.GetProperty("edges");
            Assert.Equal(edges.GetArrayLength(), a.Edges.Count);
            for (var ed = 0; ed < a.Edges.Count; ed++)
            {
                var drawVerts = edges[ed].GetProperty("drawVerts");
                var weights = edges[ed].GetProperty("drawVertsWeight");
                Assert.Equal(6, drawVerts.GetArrayLength());
                Assert.Equal(6, weights.GetArrayLength());
                Assert.Equal(6, a.Edges[ed].DrawVerts.Length);
                Assert.Equal(6, a.Edges[ed].DrawVertsWeight.Length);
                for (var k = 0; k < 6; k++)
                {
                    Near(drawVerts[k], a.Edges[ed].DrawVerts[k], $"{w} edges[{ed}].drawVerts[{k}]");
                    Near(weights[k].GetDouble(), a.Edges[ed].DrawVertsWeight[k], $"{w} edges[{ed}].drawVertsWeight[{k}]");
                }
            }

            var aabb = e.GetProperty("AABB");
            Near(aabb.GetProperty("min"), a.AABB.Min, $"{w} AABB.min");
            Near(aabb.GetProperty("max"), a.AABB.Max, $"{w} AABB.max");
            Near(aabb.GetProperty("centre"), a.AABB.Centre, $"{w} AABB.centre");
            Near(aabb.GetProperty("extents"), a.AABB.Extents, $"{w} AABB.extents");

            Assert.Equal(e.GetProperty("containsParralellEdges").GetBoolean(), a.ContainsParralellEdges);
            Assert.Equal(e.GetProperty("numParralellEdges").GetInt32(), a.NumParralellEdges);
            Assert.Equal(Ints(e.GetProperty("parralellEdges_0")), a.ParralellEdges_0.ToArray());
            Assert.Equal(Ints(e.GetProperty("parralellEdges_1")), a.ParralellEdges_1.ToArray());
        }
    }

    [Fact]
    public void Load_ReadsOnlyTheFirstNumMapPolysEntries()
    {
        // MapPolys is padded with null up to ArraySize; a null past NumMapPolys must never be read.
        const string json = """
            {"NumMapPolys":1,"MapPolys":[{"numSubPolys_Collision":1,"SubPolys_Collision":[
              {"numVerts":4,"Verts":[{"x":0,"y":0},{"x":0,"y":0.1},{"x":0.1,"y":0.1},{"x":0.1,"y":0}]}]},null,null]}
            """;
        var map = LevelMap.Load(json);

        Assert.Equal(1, map.NumPolys);
        Assert.Equal(4, map.Polys[0].Num);
        Assert.Equal(0, map.Polys[0].Index);
    }

    [Fact]
    public void GeometryFolder_HasNoGraphicsLibraryReference()
    {
        var folder = Path.Combine(RepoRoot.Find(), "src", "EkEkEi", "Geometry");
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);

        foreach (var name in new[] { "Vec2d.cs", "Aabb.cs", "PolyLevel.cs", "QuadTree.cs", "Geo.cs", "LevelMap.cs" })
            Assert.Contains(files, f => Path.GetFileName(f) == name);

        foreach (var file in files)
            Assert.DoesNotContain("Yak2D", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
    }
}
