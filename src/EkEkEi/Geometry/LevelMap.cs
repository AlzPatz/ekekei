using System.Text.Json;

namespace EkEkEi.Geometry;

/// <summary>
/// The level's collision polys and lookup tree, ported from legacy/altplayground.xyz/js/engine/map.js. The .ekl is the
/// editor's MapFile JSON. Only NumMapPolys, MapPolys[p].numSubPolys_Collision and
/// MapPolys[p].SubPolys_Collision[sp].numVerts / .Verts[{x,y}] are read; MapPolys is padded with null up to
/// ArraySize, so only the first NumMapPolys entries are touched.
/// </summary>
public sealed class LevelMap
{
    // map.js:3, :15, :17-18
    public const double MapScalar = 3000.0;
    public const double WallDepth = 10.0;
    public const int TreeInitSize = 2;
    public const int TreeLeafDimension = 256;

    public readonly List<PolyLevel> Polys = [];
    public readonly QuadTree Tree = new();

    public int NumPolys => Polys.Count;

    private LevelMap()
    {
    }

    public static LevelMap Load(string json)
    {
        using var document = JsonDocument.Parse(json);
        return Load(document.RootElement);
    }

    // map.js:21-48
    public static LevelMap Load(JsonElement root)
    {
        var map = new LevelMap();
        map.Tree.Init(new Vec2d(0.0, 0.0), TreeInitSize, TreeInitSize, TreeLeafDimension);

        var numMapPolys = root.GetProperty("NumMapPolys").GetInt32();
        var mapPolys = root.GetProperty("MapPolys");
        for (var p = 0; p < numMapPolys; p++)
        {
            var mapPoly = mapPolys[p];
            var numSub = mapPoly.GetProperty("numSubPolys_Collision").GetInt32();
            var subPolys = mapPoly.GetProperty("SubPolys_Collision");
            for (var sp = 0; sp < numSub; sp++)
            {
                var sub = subPolys[sp];
                var numVerts = sub.GetProperty("numVerts").GetInt32();
                var vertsJson = sub.GetProperty("Verts");
                var verts = new Vec2d[numVerts];
                for (var i = 0; i < numVerts; i++)
                {
                    var vert = vertsJson[i];
                    verts[i] = new Vec2d(vert.GetProperty("x").GetDouble(), vert.GetProperty("y").GetDouble());
                }

                var poly = new PolyLevel(map.Polys.Count, numVerts, verts, MapScalar, WallDepth, 0);
                map.Polys.Add(poly);
                map.Tree.Insert(poly);
            }
        }

        return map;
    }
}
