using System.Numerics;
using EkEkEi.Game;

namespace EkEkEi.Graphics;

/// <summary>
/// The CPU side of the triangle passes (P8a: BASE, WARP, ECHO, walls), with no Yak2D: the original WebGL fixed state of
/// <c>legacy/altplayground.xyz/js/engine/e_graphics.js</c> written out in plain C#, the vertex packing the
/// <see cref="WorldTriStage"/> programs read, and a small CPU twin of a world-triangle pass for the tests. Ported from
/// <c>spikes/YakFit/CpuReference.cs</c> (the port cannot reference the spike). Images are RGBA floats 0..1 with row 0
/// at the top (index = y · width + x), as a CreateSurfaceCopyDataStage readback hands them over.
/// </summary>
public static class TrianglePassMath
{
    /// <summary>
    /// <c>r_halfwidth</c> = <c>r_halfheight</c> (e_graphics.js:81, :375): half the 1312 render area, the ortho extent of
    /// the world camera at zoom 1 (<c>camera_one_over_zoom</c> 1, :1342-1345).
    /// </summary>
    public const float RenderHalfExtent = 656f;

    /// <summary>debugtriworld.vert:11: z = −depth + 0.1 for the wall triangles (pass 4b).</summary>
    public const float WallZOffset = 0.1f;

    /// <summary>levelGeometry.vert:11: z = −depth for the level triangles (pass 1).</summary>
    public const float BaseZOffset = 0f;

    /// <summary>echo.vert:12: every echo vertex sits at z = −0.5.</summary>
    public const float EchoZ = -0.5f;

    /// <summary>Floats per vertex of the level and wall programs: x, y, depth, r, g, b, a (levelGeometry/debugtriworld).</summary>
    public const int WorldFloatsPerVertex = 7;

    /// <summary>Floats per vertex of the echo program: x, y, intensity (e_graphics.js <c>et_vertexSizeInFloats</c>).</summary>
    public const int EchoFloatsPerVertex = DrawList.EchoVertexSizeInFloats;

    /// <summary>Floats per vertex of the shockwave program: x, y, u, v, intensity (<c>sw_vertexSizeInFloats</c>).</summary>
    public const int ShockFloatsPerVertex = ShockwaveSystem.VertexSizeInFloats;

    /// <summary>
    /// <c>indexBuffer_ShockWave</c> (e_graphics.js:1137-1147, "0,1,2,2,1,3"): the two triangles of each shockwave quad,
    /// as offsets into its 4 vertices (v0 top-left, v1 top-right, v2 bottom-left, v3 bottom-right).
    /// </summary>
    public static readonly int[] ShockQuadIndices = [0, 1, 2, 2, 1, 3];

    /// <summary>
    /// <c>echo_uniformColour</c> (1, 1, 1, 1) set by <c>uniform4f(loc, false, 1, 1, 1, 1)</c> (e_graphics.js:217, :1482):
    /// the extra <c>false</c> shifts the arguments, so uColour = (0, 1, 1, 1) as shipped (Q2, kept).
    /// </summary>
    public static readonly Vector4 EchoUniformColour = new(0f, 1f, 1f, 1f);

    // ---------------------------------------------------------------------------------------------------------------
    // Fixed state (e_graphics.js:457-467).

    /// <summary>
    /// WebGL's <c>blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA)</c> (e_graphics.js:465): the one call sets the factors for
    /// colour and alpha alike (Q-W3), so rgb = src·Sa + dst·(1 − Sa) and a = Sa² + Da·(1 − Sa).
    /// </summary>
    public static Vector4 WebGlBlend(Vector4 src, Vector4 dst)
    {
        var sa = src.W;
        return (src * sa) + (dst * (1f - sa));
    }

    /// <summary>echo.frag: <c>gl_FragColor = uColour * vIntensity</c> with uColour = (0, 1, 1, 1) (Q2): (0, i, i, i).</summary>
    public static Vector4 EchoColour(float intensity) => EchoUniformColour * intensity;

    /// <summary>
    /// A 0..1 window depth as the DEPTH_COMPONENT16 / R16_UNorm buffer stores it: round(clamp(z)·65535). Two depths that
    /// store the same value tie, and a tie fails LESS, so the first fragment drawn stays.
    /// </summary>
    public static ushort QuantizeDepth16(float depth) => (ushort)MathF.Round(Math.Clamp(depth, 0f, 1f) * 65535f);

    /// <summary>
    /// A fragment's window depth in plane form, z0 + b1·(z1 − z0) + b2·(z2 − z0): exact for equal vertex depths, as a
    /// GPU's interpolation of a constant depth is (the sum form b0·z0 + b1·z1 + b2·z2 is not; FIT.md "Case 1 ... cause
    /// and fix").
    /// </summary>
    public static float InterpolateDepth(Vector3 s0, Vector3 s1, Vector3 s2, float b1, float b2) =>
        s0.Z + (b1 * (s1.Z - s0.Z)) + (b2 * (s2.Z - s0.Z));

    /// <summary>The window depth of a level triangle at <paramref name="depth"/>: levelGeometry.vert:11 z = −depth → depth.</summary>
    public static double BaseWindowDepth(double depth) => depth;

    /// <summary>The window depth of a wall triangle at <paramref name="depth"/>: debugtriworld.vert:11 z = −depth + 0.1 → depth − 0.1.</summary>
    public static double WallWindowDepth(double depth) => depth - 0.1;

    /// <summary>The window depth of every echo vertex: echo.vert:12 z = −0.5 → 0.5.</summary>
    public const double EchoWindowDepth = 0.5;

    // ---------------------------------------------------------------------------------------------------------------
    // Camera (e_graphics.js:1335-1355).

    /// <summary>
    /// <c>calc_CameraMatrices</c> as gl-matrix builds it: <c>ortho(−half, half, −half, half, 0, 1) · rotateZ(0) ·
    /// translate(−cam)</c>, column major (element [col·4 + row]) as <c>uniformMatrix4fv</c> uploads it. gl-matrix stores
    /// every element in a Float32Array and the translation in a <c>vec3.create</c> Float32Array, with the arithmetic in
    /// JS doubles, so each element is computed in double from float inputs and stored as float. With near 0 / far 1,
    /// clip z = −2z − 1.
    /// </summary>
    public static float[] OrthoCameraMatrix(float half, double cameraX, double cameraY)
    {
        double left = -half, right = half, bottom = -half, top = half, near = 0.0, far = 1.0;
        var rl = right - left;
        var tb = top - bottom;
        var fn = far - near;

        var m = new float[16];
        m[0] = (float)(2.0 / rl);
        m[5] = (float)(2.0 / tb);
        m[10] = (float)(-2.0 / fn);
        m[12] = (float)(-(left + right) / rl);
        m[13] = (float)(-(top + bottom) / tb);
        m[14] = (float)(-(far + near) / fn);
        m[15] = 1f;

        // mat4.rotateZ by camera_rotation 0 (:1348-1349) is the identity.
        // mat4.translate(m, vec3(−cam.x, −cam.y, 0)) (:1351-1354): column 3 = m0·x + m4·y + m8·z + m12, per row.
        double tx = (float)-cameraX;
        double ty = (float)-cameraY;
        const double tz = 0.0;
        m[12] = (float)((m[0] * tx) + (m[4] * ty) + (m[8] * tz) + m[12]);
        m[13] = (float)((m[1] * tx) + (m[5] * ty) + (m[9] * tz) + m[13]);
        m[14] = (float)((m[2] * tx) + (m[6] * ty) + (m[10] * tz) + m[14]);
        m[15] = (float)((m[3] * tx) + (m[7] * ty) + (m[11] * tz) + m[15]);
        return m;
    }

    /// <summary>m · p for a column-major 4x4.</summary>
    public static Vector4 Transform(float[] m, Vector4 p) => new(
        (m[0] * p.X) + (m[4] * p.Y) + (m[8] * p.Z) + (m[12] * p.W),
        (m[1] * p.X) + (m[5] * p.Y) + (m[9] * p.Z) + (m[13] * p.W),
        (m[2] * p.X) + (m[6] * p.Y) + (m[10] * p.Z) + (m[14] * p.W),
        (m[3] * p.X) + (m[7] * p.Y) + (m[11] * p.Z) + (m[15] * p.W));

    /// <summary>
    /// A vertex through the GL pipeline: clip = m · (x, y, z, 1), then window x/y in top-down pixels (NDC +y is row 0
    /// of a readback) and window depth (ndc.z + 1) / 2 with glDepthRange(0, 1).
    /// </summary>
    public static Vector3 ToWindow(float[] m, float x, float y, float z, int width, int height)
    {
        var clip = Transform(m, new Vector4(x, y, z, 1f));
        var ndc = new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
        return new Vector3((ndc.X + 1f) * 0.5f * width, (1f - ndc.Y) * 0.5f * height, (ndc.Z + 1f) * 0.5f);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Request order.

    /// <summary>
    /// The request sort of <c>render_LevelGeometry</c> and <c>render_Debug</c> (e_graphics.js:1362, :1633):
    /// <c>a.depth &lt; b.depth ? 1 : a.depth &gt; b.depth ? -1 : 0</c>, i.e. descending depth, far first. Firefox's
    /// Array.prototype.sort is stable, so equal depths keep their request order; OrderByDescending is stable too.
    /// </summary>
    public static List<T> SortFarFirst<T>(IEnumerable<T> requests, Func<T, double> depth) =>
        requests.OrderByDescending(depth).ToList();

    // ---------------------------------------------------------------------------------------------------------------
    // Vertex packing (the Float32Array fills of e_graphics.js; every store is a float).

    /// <summary>
    /// <c>render_LevelGeometry</c>'s fill (e_graphics.js:1365-1388) of already sorted triangles into
    /// <paramref name="dest"/>, grown as needed: per vertex x, y, depth, r, g, b, a. Returns the vertex count.
    /// </summary>
    public static int PackLevelTriangles(IReadOnlyList<LevelTriangle> sorted, ref float[] dest)
    {
        var count = sorted.Count * 3;
        EnsureCapacity(ref dest, count * WorldFloatsPerVertex);
        var o = 0;
        foreach (var t in sorted)
        {
            o = PutWorldVertex(dest, o, t.V0X, t.V0Y, t.Depth, t.R, t.G, t.B, t.A);
            o = PutWorldVertex(dest, o, t.V1X, t.V1Y, t.Depth, t.R, t.G, t.B, t.A);
            o = PutWorldVertex(dest, o, t.V2X, t.V2Y, t.Depth, t.R, t.G, t.B, t.A);
        }

        return count;
    }

    /// <summary>
    /// <c>render_Debug</c>'s fill (e_graphics.js:1636-1667) of already sorted wall triangles into <paramref name="dest"/>,
    /// grown as needed: per vertex x, y, depth and that vertex's r, g, b, a. Returns the vertex count.
    /// </summary>
    public static int PackWallTris(IReadOnlyList<WallTri> sorted, ref float[] dest)
    {
        var count = sorted.Count * 3;
        EnsureCapacity(ref dest, count * WorldFloatsPerVertex);
        var o = 0;
        foreach (var t in sorted)
        {
            o = PutWorldVertex(dest, o, t.V0X, t.V0Y, t.Depth, t.R0, t.G0, t.B0, t.A0);
            o = PutWorldVertex(dest, o, t.V1X, t.V1Y, t.Depth, t.R1, t.G1, t.B1, t.A1);
            o = PutWorldVertex(dest, o, t.V2X, t.V2Y, t.Depth, t.R2, t.G2, t.B2, t.A2);
        }

        return count;
    }

    /// <summary>
    /// The shockwave quads (<see cref="ShockwaveSystem.Quads"/>, 4 vertices per wave) expanded through
    /// <see cref="ShockQuadIndices"/> into <paramref name="dest"/>, grown as needed: 6 vertices per wave, each x, y, u, v,
    /// intensity. Returns the vertex count (<c>sw_num_active * 6</c>, e_graphics.js:1456).
    /// </summary>
    public static int PackShockQuads(IReadOnlyList<ShockwaveVertex> quads, ref float[] dest)
    {
        var waves = quads.Count / 4;
        var count = waves * ShockQuadIndices.Length;
        EnsureCapacity(ref dest, count * ShockFloatsPerVertex);
        var o = 0;
        for (var w = 0; w < waves; w++)
        {
            foreach (var i in ShockQuadIndices)
            {
                var v = quads[(w * 4) + i];
                dest[o++] = v.X;
                dest[o++] = v.Y;
                dest[o++] = v.U;
                dest[o++] = v.V;
                dest[o++] = v.Intensity;
            }
        }

        return count;
    }

    /// <summary>
    /// rgb·a on straight-alpha pixels, in place: what <c>UNPACK_PREMULTIPLY_ALPHA_WEBGL</c> (e_graphics.js:461) does to
    /// every uploaded image (FIT.md item 6). A no-op where a = 1.
    /// </summary>
    public static void Premultiply(Vector4[] pixels)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            pixels[i] = new Vector4(p.X * p.W, p.Y * p.W, p.Z * p.W, p.W);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // CPU twin (tests only).

    /// <summary>
    /// A world-triangle pass of the <see cref="WorldTriStage"/> level/wall programs on a target cleared to
    /// <paramref name="clear"/> (colour and depth): <paramref name="vertices"/> as packed by
    /// <see cref="PackLevelTriangles"/> / <see cref="PackWallTris"/>, each vertex through z = −depth +
    /// <paramref name="zOffset"/> and <paramref name="m"/>; pixel centres inside a triangle take the interpolated
    /// colour; depth is interpolated in plane form (<see cref="InterpolateDepth"/>) and stored as
    /// <see cref="QuantizeDepth16"/> before the LESS test with depth writes; the fragment is clamped, blended with
    /// <see cref="WebGlBlend"/> and stored as 8 bits, in draw order. Coverage uses an inclusive edge test at pixel
    /// centres (no top-left rule), so tests should judge pixels away from edges.
    /// </summary>
    public static Vector4[] RasterWorldTriangles(int width, int height, float[] m, float[] vertices, int vertexCount,
                                                 float zOffset, Vector4 clear)
    {
        var image = new Vector4[width * height];
        Array.Fill(image, clear);
        var depth = new ushort[width * height];
        Array.Fill(depth, ushort.MaxValue); // clear(DEPTH_BUFFER_BIT) to 1.0

        for (var t = 0; t + 2 < vertexCount; t += 3)
        {
            var o = t * WorldFloatsPerVertex;
            var s0 = WorldVertexToWindow(m, vertices, o, zOffset, width, height);
            var s1 = WorldVertexToWindow(m, vertices, o + WorldFloatsPerVertex, zOffset, width, height);
            var s2 = WorldVertexToWindow(m, vertices, o + (2 * WorldFloatsPerVertex), zOffset, width, height);
            var c0 = WorldVertexColour(vertices, o);
            var c1 = WorldVertexColour(vertices, o + WorldFloatsPerVertex);
            var c2 = WorldVertexColour(vertices, o + (2 * WorldFloatsPerVertex));

            RasterTriangle(s0, s1, s2, width, height, (index, b0, b1, b2) =>
            {
                var z = QuantizeDepth16(InterpolateDepth(s0, s1, s2, b1, b2));
                if (z >= depth[index])
                {
                    return; // LESS on the stored 16-bit values: a tie or further fails, the first drawn stays
                }

                depth[index] = z;
                var src = Saturate((b0 * c0) + (b1 * c1) + (b2 * c2));
                image[index] = Quantize(WebGlBlend(src, image[index]));
            });
        }

        return image;
    }

    /// <summary>Each channel clamped to [0, 1], as a fixed-point colour buffer clamps a fragment before blending.</summary>
    public static Vector4 Saturate(Vector4 v) => Vector4.Clamp(v, Vector4.Zero, Vector4.One);

    /// <summary>A 0..1 colour as an RGBA8 target stores it (round to nearest).</summary>
    public static Vector4 Quantize(Vector4 v)
    {
        var c = Saturate(v);
        return new Vector4(MathF.Round(c.X * 255f), MathF.Round(c.Y * 255f), MathF.Round(c.Z * 255f), MathF.Round(c.W * 255f)) / 255f;
    }

    private static void EnsureCapacity(ref float[] dest, int floats)
    {
        if (dest.Length < floats)
        {
            Array.Resize(ref dest, Math.Max(floats, dest.Length * 2));
        }
    }

    private static int PutWorldVertex(float[] dest, int o, float x, float y, double depth, double r, double g, double b, double a)
    {
        dest[o] = x;
        dest[o + 1] = y;
        dest[o + 2] = (float)depth;
        dest[o + 3] = (float)r;
        dest[o + 4] = (float)g;
        dest[o + 5] = (float)b;
        dest[o + 6] = (float)a;
        return o + WorldFloatsPerVertex;
    }

    private static Vector3 WorldVertexToWindow(float[] m, float[] v, int o, float zOffset, int width, int height) =>
        ToWindow(m, v[o], v[o + 1], -v[o + 2] + zOffset, width, height);

    private static Vector4 WorldVertexColour(float[] v, int o) => new(v[o + 3], v[o + 4], v[o + 5], v[o + 6]);

    // Twice the signed area of (a, b, p), in double: at 1312 px float would lose sub-pixel distances.
    private static double Edge(Vector2 a, Vector2 b, Vector2 p) =>
        (((double)b.X - a.X) * ((double)p.Y - a.Y)) - (((double)b.Y - a.Y) * ((double)p.X - a.X));

    // Pixel-centre coverage of one triangle, either winding (no culling, e_graphics.js:466). shade gets the pixel index
    // and the barycentric weights of a, b and c.
    private static void RasterTriangle(Vector3 a3, Vector3 b3, Vector3 c3, int width, int height,
                                       Action<int, float, float, float> shade)
    {
        Vector2 a = new(a3.X, a3.Y), b = new(b3.X, b3.Y), c = new(c3.X, c3.Y);
        var area = Edge(a, b, c);
        if (Math.Abs(area) < 1e-9)
        {
            return;
        }

        var minX = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))) - 1);
        var maxX = Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))) + 1);
        var minY = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))) - 1);
        var maxY = Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))) + 1);

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                var w0 = Edge(b, c, p) / area;
                var w1 = Edge(c, a, p) / area;
                var w2 = Edge(a, b, p) / area;
                if (w0 >= 0 && w1 >= 0 && w2 >= 0)
                {
                    shade((y * width) + x, (float)w0, (float)w1, (float)w2);
                }
            }
        }
    }
}
