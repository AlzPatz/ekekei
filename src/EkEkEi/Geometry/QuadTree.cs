namespace EkEkEi.Geometry;

/// <summary>A quadtree node, ported from legacy/altplayground.xyz/js/engine/quadTree.js:1-16.</summary>
public sealed class Branch
{
    public readonly Aabb AABB;
    public readonly bool IsLeaf;
    public readonly Branch?[] SubBranches = new Branch?[4];

    /// <summary>Polys held at this node, in insertion order (found-order depends on it).</summary>
    public readonly List<PolyLevel> Polys = [];

    public Branch(int level, int levelOfLeaf, Aabb aabb)
    {
        AABB = aabb;
        IsLeaf = level == levelOfLeaf;
        if (!IsLeaf)
        {
            var nextLevel = level + 1;
            SubBranches[0] = new Branch(nextLevel, levelOfLeaf, AABB.Q1());
            SubBranches[1] = new Branch(nextLevel, levelOfLeaf, AABB.Q2());
            SubBranches[2] = new Branch(nextLevel, levelOfLeaf, AABB.Q3());
            SubBranches[3] = new Branch(nextLevel, levelOfLeaf, AABB.Q4());
        }
    }

    public int NumPolys => Polys.Count;
}

/// <summary>The level's poly lookup tree, ported from quadTree.js:18-171. It grows to fit what is inserted.</summary>
public sealed class QuadTree
{
    public Branch Root = null!;
    public Aabb AABB = null!;
    public int SizeTree;
    public int TreeDepth;
    public double LeafCellDimension;

    /// <summary>Map poly indices found by the last <see cref="LocatePolysInArea"/>, in visit order.</summary>
    public readonly List<int> FoundPolys = [];

    public int NumFoundPolys => FoundPolys.Count;

    // quadTree.js:28-33
    public void LocatePolysInArea(Aabb aabb)
    {
        FoundPolys.Clear();
        if (CheckForOverlap(Root.AABB, aabb))
            CheckBranch(Root, aabb);
    }

    // quadTree.js:35-53: this level's polys first, then children 0-3.
    private void CheckBranch(Branch branch, Aabb aabb)
    {
        for (var p = 0; p < branch.Polys.Count; p++)
        {
            if (CheckForOverlap(branch.Polys[p].AABB, aabb))
                FoundPolys.Add(branch.Polys[p].Index);
        }

        if (!branch.IsLeaf)
        {
            for (var b = 0; b < 4; b++)
            {
                if (CheckForOverlap(branch.SubBranches[b]!.AABB, aabb))
                    CheckBranch(branch.SubBranches[b]!, aabb);
            }
        }
    }

    // quadTree.js:55-86
    public void Init(Vec2d centre, int initCols, int initRows, double leafCellDimension)
    {
        LeafCellDimension = leafCellDimension;
        var largeDimension = initCols;
        if (initRows > initCols)
            largeDimension = initRows;

        TreeDepth = 1;
        SizeTree = 1;
        while (true)
        {
            if (largeDimension <= SizeTree)
                break;
            TreeDepth++;
            SizeTree *= 2;
        }

        // Position what we have roughly in the middle (JS division is floating point, then Math.floor).
        double horiShift = 0;
        if (SizeTree != initCols)
            horiShift = Math.Floor(((double)SizeTree / initCols) / 2);

        double vertShift = 0;
        if (SizeTree != initRows)
            vertShift = Math.Floor(((double)SizeTree / initRows) / 2);

        var min = new Vec2d(centre.X - (horiShift * LeafCellDimension), centre.Y - (vertShift * LeafCellDimension));
        var size = new Vec2d(SizeTree * LeafCellDimension, SizeTree * LeafCellDimension);
        var max = new Vec2d(0.0, 0.0);
        min.Add(size, max);

        AABB = new Aabb().InitLimits(min, max);
        Root = new Branch(1, TreeDepth, AABB);
    }

    // quadTree.js:88-99
    public void Insert(PolyLevel poly)
    {
        while (!AABB.Contains(poly.AABB.Min))
            StepUpTreeSize();
        while (!AABB.Contains(poly.AABB.Max))
            StepUpTreeSize();

        if (!InsertPoly(Root, poly))
            System.Diagnostics.Debug.WriteLine("poly insert failed");
    }

    // quadTree.js:101-141
    private bool InsertPoly(Branch branch, PolyLevel poly)
    {
        if (branch.IsLeaf)
        {
            branch.Polys.Add(poly);
            return true;
        }

        var count = 0;
        var lastIndex = -1;
        for (var c = 0; c < 4; c++)
        {
            if (CheckForOverlap(branch.SubBranches[c]!.AABB, poly.AABB))
            {
                lastIndex = c;
                count++;
            }
        }

        if (count <= 0)
        {
            System.Diagnostics.Debug.WriteLine("Failed due to overlapping with no sub branches");
            return false;
        }

        if (count > 1)
        {
            branch.Polys.Add(poly);
            return true;
        }

        return InsertPoly(branch.SubBranches[lastIndex]!, poly);
    }

    // quadTree.js:143-159
    private void StepUpTreeSize()
    {
        var current = Root;
        TreeDepth++;
        AABB = new Aabb().InitLimits(
            new Vec2d(AABB.Centre.X - (2.0 * AABB.Extents.X), AABB.Centre.Y - (2.0 * AABB.Extents.Y)),
            new Vec2d(AABB.Centre.X + (2.0 * AABB.Extents.X), AABB.Centre.Y + (2.0 * AABB.Extents.Y)));
        Root = new Branch(1, TreeDepth, AABB);
        // Copy back the current tree data, placed in the centre of the new tree.
        Root.SubBranches[0]!.SubBranches[3] = current.SubBranches[0];
        Root.SubBranches[1]!.SubBranches[2] = current.SubBranches[1];
        Root.SubBranches[2]!.SubBranches[1] = current.SubBranches[2];
        Root.SubBranches[3]!.SubBranches[0] = current.SubBranches[3];
        // Re-insert the polys that were at the old root level, in order.
        for (var i = 0; i < current.Polys.Count; i++)
            InsertPoly(Root, current.Polys[i]);
    }

    // quadTree.js:161-171
    public static bool CheckForOverlap(Aabb one, Aabb two)
    {
        var ext = new Vec2d(0.0, 0.0);
        one.Extents.Add(two.Extents, ext);
        var delta = new Vec2d(0.0, 0.0);
        one.Centre.Subtract(two.Centre, delta);
        if (delta.X < 0.0)
            delta.X *= -1.0;
        if (delta.Y < 0.0)
            delta.Y *= -1.0;
        return delta.X <= ext.X && delta.Y <= ext.Y;
    }
}
