using EkEkEi.Geometry;

namespace EkEkEi.Game;

/// <summary>
/// One level triangle draw request, mirroring <c>drawLevelTriangleRequest</c>
/// (<c>legacy/altplayground.xyz/js/engine/drawrequest.js:62-74</c>). The vertices are read from the ray cast driver's
/// Float32Arrays, so they are stored as <c>float</c>; depth and colour are the ek_core.js config doubles.
/// </summary>
public struct LevelTriangle
{
    public float V0X;
    public float V0Y;
    public float V1X;
    public float V1Y;
    public float V2X;
    public float V2Y;
    public double Depth;
    public double A;
    public double R;
    public double G;
    public double B;
}

/// <summary>
/// One wall-slab triangle draw request, mirroring <c>drawDebugTriWorldRequest</c>
/// (<c>legacy/altplayground.xyz/js/engine/drawrequest.js:76-96</c>). The vertices and colours come from the ek_core.js
/// <c>filteredWallSeg_*</c> Float32Arrays; positions are stored as <c>float</c>, depth and colours as <c>double</c>.
/// </summary>
public struct WallTri
{
    public float V0X;
    public float V0Y;
    public float V1X;
    public float V1Y;
    public float V2X;
    public float V2Y;
    public double Depth;
    public double R0;
    public double G0;
    public double B0;
    public double A0;
    public double R1;
    public double G1;
    public double B1;
    public double A1;
    public double R2;
    public double G2;
    public double B2;
    public double A2;
}

/// <summary>
/// A frame's draw requests as plain structs and arrays, for the render code to consume. It stands in for the JS
/// <c>graphics.requestDraw_LevelTriangle</c> queue, the echo two-tri buffer (<c>requestDraw_EchoFloorTwoTris</c>) and
/// the wall-slab triangle queue (<c>requestDraw_DebugTriWorld</c>); no Yak2D types are used here.
/// </summary>
public sealed class DrawList
{
    public readonly List<LevelTriangle> LevelTriangles = [];

    // drawrequest.js:62-74 drawLevelTriangleRequest(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col)
    public void AddLevelTriangle(float v0X, float v0Y, float v1X, float v1Y, float v2X, float v2Y,
                                 double depth, double r, double g, double b, double a)
    {
        LevelTriangles.Add(new LevelTriangle
        {
            V0X = v0X,
            V0Y = v0Y,
            V1X = v1X,
            V1Y = v1Y,
            V2X = v2X,
            V2Y = v2Y,
            Depth = depth,
            A = a,
            R = r,
            G = g,
            B = b,
        });
    }

    /// <summary>e_graphics.js:149 <c>max_num_drawRequestsEchoTwoTriangles</c>.</summary>
    public const int MaxEchoTwoTris = 2048;

    /// <summary>e_graphics.js <c>et_vertexSizeInFloats</c>: x, y (offset 0) and intensity (offset 2).</summary>
    public const int EchoVertexSizeInFloats = 3;

    /// <summary>
    /// The echo two-tri buffer (the JS <c>et_viewPosition</c>/<c>et_viewIntensity</c> Float32Array): per request 6
    /// vertices of (x, y, intensity), stored as float.
    /// </summary>
    public readonly float[] EchoTwoTris = new float[MaxEchoTwoTris * 6 * EchoVertexSizeInFloats];

    /// <summary><c>num_drawRequests_EchoTwoTriangles</c>.</summary>
    public int NumEchoTwoTris;

    // e_graphics.js:1763-1807 requestDraw_EchoFloorTwoTris
    public void AddEchoFloorTwoTris(double x0, double y0, double d0, double x1, double y1, double d1,
                                    double x2, double y2, double d2, double x3, double y3, double d3,
                                    double x4, double y4, double d4, double x5, double y5, double d5)
    {
        if (NumEchoTwoTris >= MaxEchoTwoTris)
        {
            Console.WriteLine("WARNING...MAXING OUT NUMBER OF ECHO TRIANGLE DRAW REQUESTS...TRIANGLES SKIPPED");
            return;
        }

        var offset0 = 2 * 3 * NumEchoTwoTris;
        SetEchoVertex(offset0 + 0, x0, y0, d0);
        SetEchoVertex(offset0 + 1, x1, y1, d1);
        SetEchoVertex(offset0 + 2, x2, y2, d2);
        SetEchoVertex(offset0 + 3, x3, y3, d3);
        SetEchoVertex(offset0 + 4, x4, y4, d4);
        SetEchoVertex(offset0 + 5, x5, y5, d5);
        NumEchoTwoTris++;
    }

    private void SetEchoVertex(int vertex, double x, double y, double d)
    {
        var offset1 = vertex * EchoVertexSizeInFloats;
        EchoTwoTris[offset1 + 0] = (float)x;
        EchoTwoTris[offset1 + 1] = (float)y;
        EchoTwoTris[offset1 + 2] = (float)d;
    }

    // e_graphics.js:1758-1761 requestDraw_EchoFloorOneTri
    public void AddEchoFloorOneTri(double x0, double y0, double d0, double x1, double y1, double d1,
                                   double x2, double y2, double d2)
    {
        // Hack, draw it twice over
        AddEchoFloorTwoTris(x0, y0, d0 / 2, x1, y1, d1 / 2, x2, y2, d2 / 2,
                            x0, y0, d0 / 2, x1, y1, d1 / 2, x2, y2, d2 / 2);
    }

    // e_graphics.js:1734-1756 requestDraw_DebugCircleWorld: a fan of num triangles into the echo list.
    public void AddDebugCircleWorld(Vec2d pos, double radius, int num, double density)
    {
        var adelta = Math.PI * (2.0 / (1.0 * num));
        for (var v = 0; v < num; v++)
        {
            var n = v + 1;
            if (n >= num)
                n -= num;
            var angle0 = adelta * v;
            var angle1 = adelta * n;
            var sin0 = Math.Sin(angle0);
            var cos0 = Math.Cos(angle0);
            var sin1 = Math.Sin(angle1);
            var cos1 = Math.Cos(angle1);

            AddEchoFloorOneTri(pos.X, pos.Y, density, pos.X + (sin0 * radius), pos.Y + (cos0 * radius),
                               density, pos.X + (sin1 * radius), pos.Y + (cos1 * radius), density);
        }
    }

    /// <summary>e_graphics.js:145 <c>max_num_drawRequestsDebugTriWorld</c>.</summary>
    public const int MaxWallTris = 2048;

    /// <summary>The wall-slab triangles (<c>drawRequests_DebugTriWorld</c>), in request order.</summary>
    public readonly List<WallTri> WallTris = [];

    // e_graphics.js:1809-1817 requestDraw_DebugTriWorld(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth,
    //     c0_a, c0_r, c0_g, c0_b, c1_a, c1_r, c1_g, c1_b, c2_a, c2_r, c2_g, c2_b): per vertex a, r, g, b.
    public void AddWallTri(float v0X, float v0Y, float v1X, float v1Y, float v2X, float v2Y, double depth,
                           double c0A, double c0R, double c0G, double c0B,
                           double c1A, double c1R, double c1G, double c1B,
                           double c2A, double c2R, double c2G, double c2B)
    {
        if (WallTris.Count >= MaxWallTris)
        {
            Console.WriteLine("WARNING...MAXING OUT NUMBER OF DEBUG WORLD TRIANGLE DRAW REQUESTS...TRIANGLES SKIPPED");
            return;
        }

        WallTris.Add(new WallTri
        {
            V0X = v0X,
            V0Y = v0Y,
            V1X = v1X,
            V1Y = v1Y,
            V2X = v2X,
            V2Y = v2Y,
            Depth = depth,
            A0 = c0A,
            R0 = c0R,
            G0 = c0G,
            B0 = c0B,
            A1 = c1A,
            R1 = c1R,
            G1 = c1G,
            B1 = c1B,
            A2 = c2A,
            R2 = c2R,
            G2 = c2G,
            B2 = c2B,
        });
    }

    public void Clear()
    {
        LevelTriangles.Clear();
        NumEchoTwoTris = 0;
        // e_graphics.js:1295-1296: num_drawRequests_DebugTriWorld = 0, drawRequests_DebugTriWorld = [].
        WallTris.Clear();
    }
}
