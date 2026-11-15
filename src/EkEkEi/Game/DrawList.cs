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
/// A frame's draw requests as plain structs, for the render code to consume. It stands in for the JS
/// <c>graphics.requestDraw_LevelTriangle</c> queue; no Yak2D types are used here.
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

    public void Clear()
    {
        LevelTriangles.Clear();
    }
}
