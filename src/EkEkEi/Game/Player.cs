using EkEkEi.Geometry;

namespace EkEkEi.Game;

/// <summary>
/// The player circle, ported from <c>legacy/altplayground.xyz/js/game/player.js:1-80</c> (<c>playerObject</c>). The JS
/// reads the globals <c>map</c> and <c>geo</c>; here they are passed in. There is no draw code: in the shipped look the
/// player is not visible (decision), and <c>submitRenderRequests</c> (player.js:81-84) only draws a debug circle.
/// </summary>
public sealed class Player
{
    /// <summary>
    /// The push-out iteration cap (decision: "the collision push-out loop gets an iteration cap"). The JS loop
    /// (player.js:19-78) has none and could spin while two or more contacts persist. 32 is the ticket's value; the
    /// reference-route replay (PlayerCameraTests) asserts no route ever reaches it.
    /// </summary>
    public const int MaxPushOutPasses = 32;

    /// <summary>A pass's contact query: fills <paramref name="depths"/>/<paramref name="normals"/> and returns the hit count.</summary>
    internal delegate int ContactQuery(List<double> depths, List<Vec2d> normals);

    private readonly LevelMap _map;
    private readonly Geo _geo;

    // player.js:5-12 reset()
    public Vec2d Pos = new(15.0, 15.0);
    public double Speed = 4.0;
    public double CharRadius = 10.0;
    public int NumDivs = 32;
    public double ColR = 1.0;
    public double ColG = 0.2;
    public double ColB = 0.4;
    public double ColA = 1.0;
    public double Depth = 0.5;

    /// <summary>Push-out passes run by the latest <see cref="TryMovePos"/>.</summary>
    public int LastPasses { get; private set; }

    /// <summary>The largest <see cref="LastPasses"/> seen since construction.</summary>
    public int MaxPassesSeen { get; private set; }

    public Player(LevelMap map, Geo geo)
    {
        _map = map;
        _geo = geo;
    }

    // player.js:14-79
    public void TryMovePos(Vec2d v)
    {
        v.ScaleSelf(Speed);
        Pos.AddSelf(v);

        LastPasses = RunPushOut(Pos, QueryContacts, MaxPushOutPasses);
        if (LastPasses > MaxPassesSeen)
            MaxPassesSeen = LastPasses;
    }

    // player.js:22-49: one pass's quadtree query and circle tests. The query overwrites map.tree.foundPolys (kept: the
    // JS shares that one result buffer with ekCore.checkForPolysInArea).
    private int QueryContacts(List<double> depths, List<Vec2d> normals)
    {
        var aabb = new Aabb().InitLimits(new Vec2d(Pos.X - CharRadius, Pos.Y - CharRadius),
                                         new Vec2d(Pos.X + CharRadius, Pos.Y + CharRadius));
        _map.Tree.LocatePolysInArea(aabb);

        var points = new List<Vec2d>();
        var numContacts = 0;
        var found = _map.Tree.FoundPolys;
        for (var p = 0; p < _map.Tree.NumFoundPolys; p++)
        {
            var poly = _map.Polys[found[p]];
            if (_geo.TestCollision_CirclePoly(Pos, CharRadius, poly.Verts, poly.EdgeNormals, poly.Num,
                                              poly.ContainsParralellEdges, poly.NumParralellEdges,
                                              poly.ParralellEdges_0, poly.ParralellEdges_1,
                                              points, depths, normals))
            {
                numContacts++;
            }
        }

        return numContacts;
    }

    /// <summary>
    /// The push-out loop of player.js:19-78 with the cap: each pass gets fresh contact lists from
    /// <paramref name="query"/>; with any contact, <paramref name="pos"/> moves along the deepest one (strict &gt; from
    /// index 0, player.js:63-70; the JS comment says "smallest" but the compare keeps the deepest, Q8) by depth × 1.1.
    /// It stops after a pass with fewer than 2 contacts, or after <paramref name="maxPasses"/> passes. Returns the passes run.
    /// </summary>
    internal static int RunPushOut(Vec2d pos, ContactQuery query, int maxPasses)
    {
        var passes = 0;
        while (true)
        {
            passes++;
            var depths = new List<double>();
            var normals = new List<Vec2d>();
            var numContacts = query(depths, normals);

            if (numContacts > 0)
            {
                var deepest = 0;
                for (var v = 1; v < numContacts; v++)
                {
                    if (depths[v] > depths[deepest])
                        deepest = v;
                }

                pos.AddSelf(new Vec2d(normals[deepest].X * (depths[deepest] * 1.1), normals[deepest].Y * (depths[deepest] * 1.1)));
            }

            if (numContacts < 2 || passes >= maxPasses)
                return passes;
        }
    }
}
