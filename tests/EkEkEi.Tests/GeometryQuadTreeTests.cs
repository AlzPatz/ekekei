using EkEkEi.Geometry;
using static EkEkEi.Tests.GeometryTestData;

namespace EkEkEi.Tests;

/// <summary>The quadtree finds the same polys in the same order as the original (reference/p0/dumps/quadtree.json).</summary>
public class GeometryQuadTreeTests
{
    [Fact]
    public void EveryReferenceQuery_FindsSamePolysInSameOrder()
    {
        var map = LoadTest03();
        using var dump = LoadDump("quadtree.json");
        var queries = dump.RootElement.GetProperty("queries");
        Assert.Equal(6, queries.GetArrayLength());

        foreach (var q in queries.EnumerateArray())
        {
            var name = q.GetProperty("name").GetString();
            map.Tree.LocatePolysInArea(new Aabb().InitLimits(Vec(q.GetProperty("min")), Vec(q.GetProperty("max"))));

            Assert.True(q.GetProperty("numFoundPolys").GetInt32() == map.Tree.NumFoundPolys, $"{name}: numFoundPolys");
            Assert.Equal(Ints(q.GetProperty("foundPolys")), map.Tree.FoundPolys.ToArray());
        }
    }

    [Fact]
    public void SpawnScreen_Finds29InOriginalOrder()
    {
        var map = LoadTest03();
        map.Tree.LocatePolysInArea(new Aabb().InitLimits(new Vec2d(-641, -641), new Vec2d(671, 671)));

        Assert.Equal(29, map.Tree.NumFoundPolys);
        Assert.Equal(
            new[] { 8, 10, 14, 16, 18, 20, 25, 41, 42, 43, 34, 0, 1, 3, 4, 5, 11, 17, 2, 7, 6, 9, 22, 24, 39, 15, 23, 12, 13 },
            map.Tree.FoundPolys.ToArray());
    }
}
