namespace EkEkEi.Geometry;

/// <summary>geometry.js:1-8 <c>rayCastResult</c>.</summary>
public sealed class RayCastResult
{
    public Vec2d Point = new(0.0, 0.0);
    public double Distance;
    public double Fraction;
    public int PIndex;
    public int VIndex;
}

/// <summary>
/// geometry.js:10-18 <c>rayCastResult_Echo</c>. Type: 0 = a wall inside the min distance (clipped, nothing in view),
/// 1 = hit within the band, 2 = no hit, unobstructed.
/// </summary>
public sealed class RayCastResultEcho
{
    public int Type;
    public Vec2d Point = new(0.0, 0.0);
    public double Distance;
    public double Fraction;
    public int PIndex;
    public int VIndex;
}

/// <summary>
/// The ray cast and circle-polygon collision maths, ported from legacy/altplayground.xyz/js/engine/geometry.js:1-456.
/// The JS reads the global <c>map.polys</c>; here the poly list is passed to the constructor. The JS quirks are kept
/// as written (see TestCollision_CirclePoly and the Q18 note in SAT_CirclePoly).
/// </summary>
public sealed class Geo
{
    private readonly IReadOnlyList<PolyLevel> _polys;

    /// <summary>geometry.js:22, shared by every RayCast_NearestPolyWithinBand call.</summary>
    public readonly RayCastResult TempResult = new();

    public Geo(IReadOnlyList<PolyLevel> polys)
    {
        _polys = polys;
    }

    // geometry.js:25-39
    public static bool CalcLineIntersect(Vec2d s0, Vec2d e0, Vec2d s1, Vec2d e1, Vec2d outPoint)
    {
        var d = ((s0.X - e0.X) * (s1.Y - e1.Y)) -
                ((s0.Y - e0.Y) * (s1.X - e1.X));

        if (d == 0.0)
            return false; // Do not intercept

        d = 1.0 / d;

        outPoint.X = d * (((s1.X - e1.X) * ((s0.X * e0.Y) - (s0.Y * e0.X))) -
                          ((s0.X - e0.X) * ((s1.X * e1.Y) - (s1.Y * e1.X))));
        outPoint.Y = d * (((s1.Y - e1.Y) * ((s0.X * e0.Y) - (s0.Y * e0.X))) -
                          ((s0.Y - e0.Y) * ((s1.X * e1.Y) - (s1.Y * e1.X))));
        return true;
    }

    // geometry.js:41-57
    public bool RayCast_LineSegment(Vec2d pos, Vec2d unit, Vec2d start, Vec2d end, RayCastResult rayResult)
    {
        var v1 = new Vec2d(pos.X - start.X, pos.Y - start.Y);
        var v2 = new Vec2d(end.X - start.X, end.Y - start.Y);
        var v3 = new Vec2d(-unit.Y, unit.X);
        var t1 = ((v2.X * v1.Y) - (v2.Y * v1.X)) / ((v2.X * v3.X) + (v2.Y * v3.Y));
        var t2 = ((v1.X * v3.X) + (v1.Y * v3.Y)) / ((v2.X * v3.X) + (v2.Y * v3.Y));

        if (t1 >= 0.0 && t2 >= 0.0 && t2 <= 1.0)
        {
            rayResult.Point.X = pos.X + (unit.X * t1);
            rayResult.Point.Y = pos.Y + (unit.Y * t1);
            rayResult.Distance = t1;
            rayResult.Fraction = t2;
            return true;
        }

        return false;
    }

    // geometry.js:59-73: the segment test only runs for edges facing the ray (normal . unit <= 0).
    public bool RayCast_Polygon(Vec2d pos, Vec2d unit, PolyLevel poly, RayCastResult rayResult)
    {
        for (var v = 0; v < poly.Num; v++)
        {
            if (poly.EdgeNormals[v].Dot(unit) <= 0.0)
            {
                var n = v + 1;
                if (n > poly.Num - 1)
                    n -= poly.Num;
                if (RayCast_LineSegment(pos, unit, poly.Verts[v], poly.Verts[n], rayResult))
                {
                    rayResult.VIndex = v;
                    return true;
                }
            }
        }

        return false;
    }

    // geometry.js:75-92
    public bool RayCast_NearestPolygonOfSet(Vec2d pos, Vec2d unit, int num, IReadOnlyList<int> polys, RayCastResult rayResult)
    {
        var set = false;
        for (var p = 0; p < num; p++)
        {
            var rResult = new RayCastResult();
            if (RayCast_Polygon(pos, unit, _polys[polys[p]], rResult))
            {
                if (!set || rResult.Distance < rayResult.Distance)
                {
                    rayResult.Point.X = rResult.Point.X;
                    rayResult.Point.Y = rResult.Point.Y;
                    rayResult.Distance = rResult.Distance;
                    rayResult.Fraction = rResult.Fraction;
                    rayResult.VIndex = rResult.VIndex;
                    rayResult.PIndex = polys[p];
                    set = true;
                }
            }
        }

        return set;
    }

    // geometry.js:94-111
    public bool RayCast_NearestPolygonOfSet_ClippedDistance(Vec2d pos, Vec2d unit, int num, IReadOnlyList<int> polys,
                                                            RayCastResult rayResult, double maxDistance)
    {
        var set = false;
        for (var p = 0; p < num; p++)
        {
            var rResult = new RayCastResult();
            if (RayCast_Polygon(pos, unit, _polys[polys[p]], rResult))
            {
                if ((!set || rResult.Distance < rayResult.Distance) && rResult.Distance <= maxDistance)
                {
                    rayResult.Point.X = rResult.Point.X;
                    rayResult.Point.Y = rResult.Point.Y;
                    rayResult.Distance = rResult.Distance;
                    rayResult.Fraction = rResult.Fraction;
                    rayResult.VIndex = rResult.VIndex;
                    rayResult.PIndex = polys[p];
                    set = true;
                }
            }
        }

        return set;
    }

    // geometry.js:113-146: the echo band cast.
    public void RayCast_NearestPolyWithinBand(Vec2d pos, Vec2d unit, int num, IReadOnlyList<int> polys,
                                              double minDistance, double maxDistance, RayCastResultEcho rayResult)
    {
        var valid = true;
        rayResult.Distance = maxDistance;
        var clippedWithWall = false;
        for (var p = 0; p < num; p++)
        {
            if (RayCast_Polygon(pos, unit, _polys[polys[p]], TempResult))
            {
                if (TempResult.Distance < minDistance)
                {
                    valid = false;
                    break;
                }

                if (TempResult.Distance > rayResult.Distance)
                    continue;

                clippedWithWall = true;
                rayResult.Point.X = TempResult.Point.X;
                rayResult.Point.Y = TempResult.Point.Y;
                rayResult.Distance = TempResult.Distance;
                rayResult.Fraction = TempResult.Fraction;
                rayResult.VIndex = TempResult.VIndex;
                rayResult.PIndex = polys[p];
            }
        }

        if (valid)
            rayResult.Type = clippedWithWall ? 1 : 2;
        else
            rayResult.Type = 0;
    }

    // geometry.js:148-348. Ported as written, including its known faults:
    // - :252 builds the closest-vertex axis from verts[closest].y for the x component too;
    // - :262 records smallestVertex = v after the loop has finished (v == num_verts);
    // - the per-vertex vertNormal is normalised and then never used (the vertex test is commented out in the JS).
    public bool TestCollision_CirclePoly(Vec2d posC, double radC, IReadOnlyList<Vec2d> polyVerts, IReadOnlyList<Vec2d> polyEdgeNormals,
                                         int numVerts, bool containsParralell, int numParralell,
                                         IReadOnlyList<int> pEdges0, IReadOnlyList<int> pEdges1,
                                         List<Vec2d> contactPoints, List<double> contactDepths, List<Vec2d> contactNormals)
    {
        var failed = false; // any SAT axis showing a gap drops out of the rest
        var hit = false; // only set by the (commented-out) vertex test in the JS

        var delta = new Vec2d(0.0, 0.0);
        double lenSq;

        int p;
        var vertNormal = new Vec2d(0.0, 0.0);

        double smallestDepth = -1.0;
        var smallestVertex = -1;
        var smallestNormal = new Vec2d(0.0, 0.0);
        double result;
        Vec2d unit;
        var smallestIsEdge = false;

        var closestVert = -1;
        double closestDis = 0.0;
        var closeDelta = new Vec2d(0.0, 0.0);

        // Declared outside the loop: :262 reads it after the loop ends.
        int v;
        for (v = 0; v < numVerts; v++)
        {
            p = v - 1;
            if (p < 0)
                p = numVerts - 1;

            vertNormal.X = polyEdgeNormals[v].X + polyEdgeNormals[p].X;
            vertNormal.Y = polyEdgeNormals[v].Y + polyEdgeNormals[p].Y;
            vertNormal.Normalize();

            polyVerts[v].Subtract(posC, delta);
            lenSq = delta.LengthSquared();
            _ = lenSq;

            // Test collision using SAT
            result = SAT_CirclePoly(posC, radC, numVerts, polyVerts, polyEdgeNormals[v]);
            if (result <= 0.0)
            {
                failed = true;
            }
            else
            {
                if (smallestVertex == -1 || result < smallestDepth)
                {
                    smallestIsEdge = true;
                    smallestDepth = result;
                    smallestVertex = v;
                    smallestNormal.X = polyEdgeNormals[v].X;
                    smallestNormal.Y = polyEdgeNormals[v].Y;
                }
            }

            if (closestVert == -1)
            {
                closestVert = v;
                closeDelta.X = posC.X - polyVerts[v].X;
                closeDelta.Y = posC.Y - polyVerts[v].Y;
                closestDis = closeDelta.LengthSquared();
            }
            else
            {
                closeDelta.X = posC.X - polyVerts[v].X;
                closeDelta.Y = posC.Y - polyVerts[v].Y;
                if (closeDelta.LengthSquared() < closestDis)
                {
                    closestVert = v;
                    closestDis = closeDelta.LengthSquared();
                }
            }

            if (failed)
                break;
        }

        if (!failed)
        {
            // geometry.js:252 as written: the x component subtracts the vertex's y.
            unit = new Vec2d(posC.X - polyVerts[closestVert].Y, posC.Y - polyVerts[closestVert].Y);
            unit.Normalize();
            result = SAT_CirclePoly(posC, radC, numVerts, polyVerts, unit);
            if (result <= 0.0)
            {
                failed = true;
            }
            else
            {
                if (smallestVertex == -1 || result < smallestDepth)
                {
                    smallestIsEdge = false;
                    smallestDepth = result;
                    smallestVertex = v; // geometry.js:262 as written: the post-loop v
                    smallestNormal.X = unit.X;
                    smallestNormal.Y = unit.Y;
                }
            }
        }

        if (!failed && smallestVertex != -1 && smallestDepth > 0.0)
        {
            // SAT hit
            if (containsParralell && smallestIsEdge)
            {
                int opp;
                int nOrr;
                int nOpp;
                var midOrr = new Vec2d(0.0, 0.0);
                var midOpp = new Vec2d(0.0, 0.0);
                var dOrr = new Vec2d(0.0, 0.0);
                var dOpp = new Vec2d(0.0, 0.0);
                for (var e = 0; e < numParralell; e++)
                {
                    if (smallestVertex == pEdges0[e] || smallestVertex == pEdges1[e])
                    {
                        if (smallestVertex == pEdges0[e])
                            opp = pEdges1[e];
                        else
                            opp = pEdges0[e];

                        nOrr = smallestVertex + 1;
                        if (nOrr >= numVerts)
                            nOrr -= numVerts;

                        nOpp = opp + 1;
                        if (nOpp >= numVerts)
                            nOpp -= numVerts;

                        midOrr.X = polyVerts[smallestVertex].X;
                        midOrr.Y = polyVerts[smallestVertex].Y;

                        midOrr.X += 0.5 * (polyVerts[nOrr].X - polyVerts[smallestVertex].X);
                        midOrr.Y += 0.5 * (polyVerts[nOrr].Y - polyVerts[smallestVertex].Y);

                        midOpp.X = polyVerts[opp].X;
                        midOpp.Y = polyVerts[opp].Y;

                        midOpp.X += 0.5 * (polyVerts[nOpp].X - polyVerts[opp].X);
                        midOpp.Y += 0.5 * (polyVerts[nOpp].Y - polyVerts[opp].Y);

                        dOrr.X = posC.X - midOrr.X;
                        dOrr.Y = posC.Y - midOrr.Y;

                        dOpp.X = posC.X - midOpp.X;
                        dOpp.Y = posC.Y - midOpp.Y;

                        if (dOrr.LengthSquared() > dOpp.LengthSquared())
                        {
                            smallestVertex = opp;
                            smallestNormal.X = polyEdgeNormals[smallestVertex].X;
                            smallestNormal.Y = polyEdgeNormals[smallestVertex].Y;
                        }
                    }
                }
            }

            if (smallestIsEdge)
            {
                var next = smallestVertex + 1;
                if (next > numVerts - 1)
                    next -= numVerts;

                if (!CheckCircleOverlapsLine(smallestNormal, polyVerts[smallestVertex], polyVerts[next], posC, radC))
                {
                    var mid = new Vec2d(0.5 * (polyVerts[smallestVertex].X + polyVerts[next].X),
                                        0.5 * (polyVerts[smallestVertex].Y + polyVerts[next].Y));
                    var del = new Vec2d(0.0, 0.0);
                    posC.Subtract(mid, del);
                    del.Normalize();
                    if (del.Dot(smallestNormal) < 0.0)
                    {
                        smallestNormal.X = -smallestNormal.X;
                        smallestNormal.Y = -smallestNormal.Y;
                    }
                }
            }

            // Create the contact from the SAT
            contactNormals.Add(smallestNormal);
            contactDepths.Add(smallestDepth);
            contactPoints.Add(new Vec2d(posC.X - (smallestNormal.X * (radC - smallestDepth)),
                                        posC.Y - (smallestNormal.Y * (radC - smallestDepth))));
        }

        return (!failed) && (hit || (smallestVertex != -1));
    }

    // geometry.js:350-378
    public bool CheckCircleOverlapsLine(Vec2d normal, Vec2d start, Vec2d end, Vec2d pos, double rad)
    {
        var l0 = start.Dot(normal);
        var l1 = end.Dot(normal);

        var p0 = new Vec2d(pos.X + (normal.X * rad), pos.Y + (normal.Y * rad));
        var p1 = new Vec2d(pos.X - (normal.X * rad), pos.Y - (normal.Y * rad));

        var s0 = p0.Dot(normal);
        var s1 = p1.Dot(normal);

        var lmin = l0;
        var lmax = l1;
        if (lmin > lmax)
        {
            lmin = l1;
            lmax = l0;
        }

        var smin = s0;
        var smax = s1;
        if (smin > smax)
        {
            smin = s1;
            smax = s0;
        }

        return (lmin >= smin && lmin <= smax) ||
               (lmax >= smin && lmax <= smax) ||
               (smin >= lmin && smin <= lmax) ||
               (smax >= lmin && smax <= lmax);
    }

    // geometry.js:380-456. Returns the 1d overlap on the axis, or -1 if there is a gap.
    public double SAT_CirclePoly(Vec2d posC, double radC, int numVerts, IReadOnlyList<Vec2d> polyVerts, Vec2d tocheck)
    {
        var first = true;
        var overlap = -1.0;

        double dis;
        double aMax = 0.0;
        double aMin = 0.0;
        double bMax;
        double bMin;

        for (var v = 0; v < numVerts; v++)
        {
            dis = polyVerts[v].Dot(tocheck);
            if (first)
            {
                aMin = dis;
                aMax = dis;
                first = false;
            }
            else
            {
                if (dis < aMin)
                    aMin = dis;
                if (dis > aMax)
                    aMax = dis;
            }
        }

        bMax = posC.Dot(tocheck);
        bMax += radC;
        bMin = bMax - (2.0 * radC);

        // Check 1d collision
        if (bMax < aMax && bMax > aMin)
        {
            if (bMin > aMin)
                overlap = bMax - bMin;
            else
                overlap = bMax - aMin;
        }
        else if (bMin > aMin && bMin < aMax)
        {
            if (bMax > aMax)
                overlap = aMax - bMin;
            else
                overlap = bMax - bMin;
        }
        else if (aMax < bMax && aMax > bMin)
        {
            if (aMin > bMin)
            {
                overlap = aMax - aMin;
            }
            else
            {
                // Q18: JS assigns implicit global f_overlap (geometry.js:440); overlap stays -1
            }
        }
        else if (aMin > bMin && aMin < bMax)
        {
            if (aMax > bMax)
                overlap = bMax - aMin;
            else
                overlap = aMax - aMin;
        }

        return overlap; // -1 if there is a space
    }
}
