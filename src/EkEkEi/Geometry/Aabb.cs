namespace EkEkEi.Geometry;

/// <summary>Axis-aligned box, ported from legacy/altplayground.xyz/js/engine/aabb.js:1-63.</summary>
public sealed class Aabb
{
    /// <summary>legacy core.js:52 <c>var epsilon = 0.0000001192092896;</c></summary>
    public const double Epsilon = 0.0000001192092896;

    public Vec2d Min = new();
    public Vec2d Max = new();
    public Vec2d Centre = new();
    public Vec2d Extents = new();

    // aabb.js:9-29
    public Aabb InitVerts(IReadOnlyList<Vec2d> verts, int num)
    {
        Min = new Vec2d(verts[0].X, verts[0].Y);
        Max = new Vec2d(verts[0].X, verts[0].Y);
        for (var n = 1; n < num; n++)
        {
            if (verts[n].X < Min.X)
                Min.X = verts[n].X;
            if (verts[n].Y < Min.Y)
                Min.Y = verts[n].Y;
            if (verts[n].X > Max.X)
                Max.X = verts[n].X;
            if (verts[n].Y > Max.Y)
                Max.Y = verts[n].Y;
        }

        FinishLimits();
        return this;
    }

    // aabb.js:31-41
    public Aabb InitLimits(Vec2d min, Vec2d max)
    {
        Min = new Vec2d(min.X, min.Y);
        Max = new Vec2d(max.X, max.Y);
        FinishLimits();
        return this;
    }

    private void FinishLimits()
    {
        Centre = new Vec2d(0.0, 0.0);
        Min.Add(Max, Centre);
        Centre.ScaleSelf(0.5);
        Extents = new Vec2d(0.0, 0.0);
        Max.Subtract(Min, Extents);
        Extents.ScaleSelf(0.5);
    }

    // aabb.js:43-54
    public Aabb Q1() => new Aabb().InitLimits(Min, Centre);

    public Aabb Q2() => new Aabb().InitLimits(new Vec2d(Centre.X, Min.Y), new Vec2d(Max.X, Centre.Y));

    public Aabb Q3() => new Aabb().InitLimits(new Vec2d(Min.X, Centre.Y), new Vec2d(Centre.X, Max.Y));

    public Aabb Q4() => new Aabb().InitLimits(Centre, Max);

    // aabb.js:56-64: strict comparisons against the limits pulled in by epsilon.
    public bool Contains(Vec2d point)
    {
        return point.X > (Min.X + Epsilon) && point.X < (Max.X - Epsilon) &&
               point.Y > (Min.Y + Epsilon) && point.Y < (Max.Y - Epsilon);
    }
}
