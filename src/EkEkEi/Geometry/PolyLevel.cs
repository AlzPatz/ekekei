namespace EkEkEi.Geometry;

/// <summary>
/// One level wall polygon, ported from the live code in legacy/altplayground.xyz/js/engine/polyLevel.js:1-151 (the
/// commented-out copy at :153-321 is ignored). The JS field spellings are kept (ParralellEdges).
/// </summary>
public sealed class PolyLevel
{
    public readonly int Index;
    public readonly int Type;
    public readonly int Num;
    public readonly List<Vec2d> Verts = [];
    public readonly List<Vec2d> EdgeNormals = [];
    public readonly List<PolyEdge> Edges = [];

    public bool ContainsParralellEdges;
    public int NumParralellEdges;
    public readonly List<int> ParralellEdges_0 = [];
    public readonly List<int> ParralellEdges_1 = [];

    public readonly Aabb AABB;

    public PolyLevel(int index, int num, IReadOnlyList<Vec2d> inputVerts, double scaler, double innerSize, int type)
    {
        Index = index;
        Type = type;
        Num = num;

        // The JS reverses the caller's array in place; work on a local copy instead.
        var verts = new Vec2d[num];
        for (var i = 0; i < num; i++)
            verts[i] = inputVerts[i];

        // polyLevel.js:16-29. Q9: this is NOT the shoelace formula. The original sums dx*dy per edge and uses its
        // sign as the winding test; kept as written because it decides the vertex order (and so edge fractions).
        double sum = 0;
        double sumx = 0;
        double sumy = 0;

        for (var v = 0; v < num; v++)
        {
            var n = v + 1;
            if (n > num - 1)
                n -= num;
            sum += (verts[n].X - verts[v].X) * (verts[n].Y - verts[v].Y);
            sumx += verts[v].X;
            sumy += verts[v].Y;
        }

        // polyLevel.js:31-41: switch the order
        var vertStore = new Vec2d[num];
        if (sum >= 0.0)
        {
            for (var v = 0; v < num; v++)
                vertStore[v] = verts[num - v - 1];
            for (var v = 0; v < num; v++)
                verts[v] = vertStore[v];
        }

        // polyLevel.js:43-45: the centre
        var centrex = sumx / num;
        var centrey = sumy / num;

        // polyLevel.js:47-54
        var vertInnerUnits = new Vec2d[num];
        for (var v = 0; v < num; v++)
        {
            vertStore[v] = new Vec2d(0.9 * (verts[v].X - centrex), 0.9 * (verts[v].Y - centrey));
            vertInnerUnits[v] = new Vec2d(vertStore[v].X - (verts[v].X - centrex), vertStore[v].Y - (verts[v].Y - centrey));
            vertInnerUnits[v].Normalize();
        }

        // polyLevel.js:56-104
        var vertInnerPoints = new Vec2d[num];
        for (var v = 0; v < num; v++)
        {
            var l = v - 1;
            var n = v + 1;
            if (l < 0)
                l += num;
            if (n >= num)
                n -= num;

            var thisUnitEdge = new Vec2d(verts[n].X - verts[v].X, verts[n].Y - verts[v].Y);
            thisUnitEdge.Normalize();

            var lastUnitEdge = new Vec2d(verts[v].X - verts[l].X, verts[v].Y - verts[l].Y);
            lastUnitEdge.Normalize();

            var dot = vertInnerUnits[v].Dot(thisUnitEdge);
            var thisUnitFace = new Vec2d(0.0, 0.0);
            thisUnitFace.X = vertInnerUnits[v].X - (thisUnitEdge.X * dot);
            thisUnitFace.Y = vertInnerUnits[v].Y - (thisUnitEdge.Y * dot);
            thisUnitFace.Normalize();

            EdgeNormals.Add(new Vec2d(-thisUnitFace.X, -thisUnitFace.Y));

            dot = vertInnerUnits[l].Dot(lastUnitEdge);
            var lastUnitFace = new Vec2d(0.0, 0.0);
            lastUnitFace.X = vertInnerUnits[l].X - (lastUnitEdge.X * dot);
            lastUnitFace.Y = vertInnerUnits[l].Y - (lastUnitEdge.Y * dot);
            lastUnitFace.Normalize();

            var scaledInnerSize = innerSize / scaler;

            var s0 = new Vec2d(verts[l].X + (scaledInnerSize * lastUnitFace.X), verts[l].Y + (scaledInnerSize * lastUnitFace.Y));
            var e0 = new Vec2d(verts[v].X + (scaledInnerSize * lastUnitFace.X), verts[v].Y + (scaledInnerSize * lastUnitFace.Y));
            var s1 = new Vec2d(verts[v].X + (scaledInnerSize * thisUnitFace.X), verts[v].Y + (scaledInnerSize * thisUnitFace.Y));
            var e1 = new Vec2d(verts[n].X + (scaledInnerSize * thisUnitFace.X), verts[n].Y + (scaledInnerSize * thisUnitFace.Y));

            vertInnerPoints[v] = new Vec2d(0.0, 0.0);
            if (!Geo.CalcLineIntersect(s0, e0, s1, e1, vertInnerPoints[v]))
            {
                System.Diagnostics.Debug.WriteLine("Intersect Failed - Shouldn't happen");
            }
        }

        // polyLevel.js:106-116
        for (var v = 0; v < num; v++)
        {
            var n = v + 1;
            if (n >= num)
                n -= num;
            Verts.Add(new Vec2d(scaler * verts[v].X, scaler * verts[v].Y));
            Edges.Add(new PolyEdge(new Vec2d(scaler * verts[v].X, scaler * verts[v].Y),
                                   new Vec2d(scaler * vertInnerPoints[v].X, scaler * vertInnerPoints[v].Y),
                                   new Vec2d(scaler * verts[n].X, scaler * verts[n].Y),
                                   new Vec2d(scaler * vertInnerPoints[n].X, scaler * vertInnerPoints[n].Y)));
        }

        AABB = new Aabb().InitVerts(Verts, Num);

        // polyLevel.js:118-129: exactly as written, so v0 == v1 self-pairs are included.
        for (var v0 = 0; v0 < num - 1; v0++)
        {
            for (var v1 = 1; v1 < num; v1++)
            {
                if (Math.Abs(EdgeNormals[v0].X) == Math.Abs(EdgeNormals[v1].X) &&
                    Math.Abs(EdgeNormals[v0].Y) == Math.Abs(EdgeNormals[v1].Y))
                {
                    ContainsParralellEdges = true;
                    ParralellEdges_0.Add(v0);
                    ParralellEdges_1.Add(v1);
                    NumParralellEdges++;
                }
            }
        }
    }
}

/// <summary>An edge's two draw triangles (polyLevel.js:133-151): weight 1 = outer vertex, 0 = inset vertex.</summary>
public sealed class PolyEdge
{
    public readonly Vec2d[] DrawVerts;
    public readonly double[] DrawVertsWeight;

    public PolyEdge(Vec2d o0, Vec2d i0, Vec2d o1, Vec2d i1)
    {
        DrawVerts = [o0, o1, i1, o0, i1, i0];
        DrawVertsWeight = [1.0, 1.0, 0.0, 1.0, 0.0, 0.0];
    }
}
