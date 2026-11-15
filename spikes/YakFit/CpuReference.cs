using System.Numerics;

namespace YakFit;

// The CPU side of the fit spike: the original WebGL state of legacy/altplayground.xyz/js/engine/e_graphics.js written
// out in plain C#. Nothing here touches Yak2D, NeoVeldrid or a GPU, so YakFit.Tests runs it under `dotnet test` with no
// display. Every image is RGBA floats 0..1 with row 0 at the top (index = y * Width + x), which is how
// CreateSurfaceCopyDataStage hands a readback over on both OpenGL and Vulkan (SurfaceCopyStageModel flips rows on GL).

/// <summary>An RGBA float image, row 0 = top, index = y * Width + x.</summary>
public sealed class RgbaImage
{
    public RgbaImage(int width, int height)
        : this(width, height, new Vector4[width * height])
    {
    }

    public RgbaImage(int width, int height, Vector4[] pixels)
    {
        if (width <= 0 || height <= 0 || pixels.Length != width * height)
        {
            throw new ArgumentException($"{pixels.Length} pixels do not make a {width}x{height} image");
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public Vector4[] Pixels { get; }

    public Vector2 Size => new(Width, Height);

    public Vector4 this[int x, int y]
    {
        get => Pixels[(y * Width) + x];
        set => Pixels[(y * Width) + x] = value;
    }

    public static RgbaImage Filled(int width, int height, Vector4 colour)
    {
        var image = new RgbaImage(width, height);
        Array.Fill(image.Pixels, colour);
        return image;
    }

    /// <summary>RGBA bytes (row 0 = top) as 0..1 floats: exactly what an RGBA8 texture made from them holds.</summary>
    public static RgbaImage FromRgbaBytes(int width, int height, byte[] rgba)
    {
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException($"{rgba.Length} bytes do not make a {width}x{height} RGBA image");
        }

        var pixels = new Vector4[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Vector4(rgba[(i * 4) + 0], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) / 255f;
        }

        return new RgbaImage(width, height, pixels);
    }
}

/// <summary>A world-space vertex with a per-vertex colour (levelGeometry.vert / debugtriworld.vert attributes).</summary>
public readonly record struct WorldVertex(float X, float Y, Vector4 Colour);

/// <summary>A world triangle at one depth (the original's drawRequests_LevelTriangle / _DebugTriWorld entries).</summary>
public readonly record struct WorldTriangle(WorldVertex V0, WorldVertex V1, WorldVertex V2, float Depth);

/// <summary>A shockwave quad vertex (shockwave.vert: aPosition, aTexCoord, aIntensity). V is GL bottom-up.</summary>
public readonly record struct ShockVertex(float X, float Y, float U, float V, float Intensity);

/// <summary>
/// A shockwave quad. It is drawn as the triangles (TopLeft, TopRight, BottomRight) and (TopLeft, BottomRight,
/// BottomLeft), on the GPU and in <see cref="CpuReference.RenderShockQuads"/> alike.
/// </summary>
public readonly record struct ShockQuad(ShockVertex TopLeft, ShockVertex TopRight, ShockVertex BottomRight, ShockVertex BottomLeft)
{
    public ShockVertex[] TriangleVertices() => new[] { TopLeft, TopRight, BottomRight, TopLeft, BottomRight, BottomLeft };
}

/// <summary>A readback compared with its reference.</summary>
/// <param name="Pass">Every compared channel is within <see cref="CpuReference.Tolerance"/>.</param>
/// <param name="MaxError">The largest per-channel absolute difference over the compared pixels.</param>
/// <param name="WorstIndex">The pixel holding <paramref name="MaxError"/> (-1 when nothing was compared).</param>
/// <param name="Compared">Pixels compared.</param>
/// <param name="Skipped">Pixels left out because the reference marks them ambiguous (an edge or texel boundary).</param>
/// <param name="Mismatched">
/// Compared pixels with any channel beyond <see cref="CpuReference.WithinTolerance"/>; skipped pixels never count.
/// </param>
public readonly record struct CompareResult(bool Pass, float MaxError, int WorstIndex, int Compared, int Skipped, int Mismatched);

/// <summary>A rasterised reference and the pixels it is sure of.</summary>
public sealed record RasterResult(RgbaImage Image, bool[] Care);

/// <summary>
/// Case 1's reference plus its first-wins probe: a pixel covered by triangles 0 and 1 (equal depth) and by no other,
/// and the colour it would have if the later triangle won there instead.
/// </summary>
public sealed record WorldTriangleResult(RgbaImage Image, bool[] Care, int ProbeIndex, Vector4 LaterWinsAtProbe);

public static class CpuReference
{
    /// <summary>The ticket's acceptance tolerance: ±1/255 per channel.</summary>
    public const float Tolerance = 1f / 255f;

    // Float slack on top of Tolerance: a difference of exactly one 8-bit step (k/255 against (k+1)/255) computes as up
    // to a few ulps over 1/255 in float. 1e-5 is far below the next step (2/255 = 0.0078).
    private const float CompareSlack = 1e-5f;

    // Pixel centres closer than this to a triangle edge (in pixels) may go either way on a GPU (vertex positions are
    // snapped to 1/256 px or finer before the coverage test), so the reference does not judge them. Provisional: set
    // from the GPU's snapping grid, not from a measured run.
    public const double EdgeAmbiguityPx = 1.0 / 64.0;

    // NEAREST lookups whose texel coordinate lands this close to a texel boundary may go either way on a GPU
    // (attribute interpolation is not exact). Provisional, as above.
    public const double TexelAmbiguity = 1.0 / 1024.0;

    // ---------------------------------------------------------------------------------------------------------------
    // Blend state (e_graphics.js:463-465: BLEND on, blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA), so the same factors on
    // all four channels).

    /// <summary>WebGL's blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA): rgb = src·Sa + dst·(1−Sa), a = Sa² + Da·(1−Sa).</summary>
    public static Vector4 WebGlBlend(Vector4 src, Vector4 dst)
    {
        var sa = src.W;
        return (src * sa) + (dst * (1f - sa));
    }

    /// <summary>
    /// Yak2D's BlendState.Alpha (yak2d src/Yak2D.Api/Enums/BlendState.cs:14-20): rgb as WebGL, but a = Sa + Da·(1−Sa).
    /// Kept only to show where it differs from <see cref="WebGlBlend"/>.
    /// </summary>
    public static Vector4 Yak2DAlphaBlend(Vector4 src, Vector4 dst)
    {
        var sa = src.W;
        var rgb = (new Vector3(src.X, src.Y, src.Z) * sa) + (new Vector3(dst.X, dst.Y, dst.Z) * (1f - sa));
        return new Vector4(rgb, sa + (dst.W * (1f - sa)));
    }

    /// <summary>
    /// <see cref="WebGlBlend"/> of <paramref name="src"/> over the known clear (0, 0, 0, 1), folded into one expression
    /// so a BlendState.Override shader can write it: (rgb·a, a² + 1 − a).
    /// </summary>
    public static Vector4 FoldOverOpaqueBlack(Vector4 src)
    {
        var a = src.W;
        return new Vector4(src.X * a, src.Y * a, src.Z * a, (a * a) + 1f - a);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Samplers (targets: LINEAR + CLAMP_TO_EDGE, e_graphics.js:876-879 and the same for every target to :992; noise:
    // MAG NEAREST / MIN LINEAR / MIRRORED_REPEAT, :790-795; shock: MAG NEAREST / MIN LINEAR / CLAMP_TO_EDGE, :800-805).
    // Every uv here is top-down (v = 0 at row 0).

    /// <summary>CLAMP_TO_EDGE as a uv clamp: keeps the sample point inside the outer texel centres.</summary>
    public static Vector2 ClampToEdge(Vector2 uv, Vector2 size) =>
        Vector2.Clamp(uv, new Vector2(0.5f) / size, Vector2.One - (new Vector2(0.5f) / size));

    /// <summary>GL MIRRORED_REPEAT on a normalised coordinate: mirror(f) = 1 − |2·fract(f/2) − 1| (period 2).</summary>
    public static float MirroredRepeat(float f) => 1f - MathF.Abs((2f * Fract(f * 0.5f)) - 1f);

    /// <summary>
    /// GL MIRRORED_REPEAT on a texel index (the NEAREST path): over a period of 2n texels, i for the first n and
    /// 2n − 1 − i for the second.
    /// </summary>
    public static int MirroredTexel(int i, int n)
    {
        var period = 2 * n;
        var m = ((i % period) + period) % period;
        return m < n ? m : period - 1 - m;
    }

    /// <summary>NEAREST with CLAMP_TO_EDGE: the texel holding the top-down uv, indices clamped to the image.</summary>
    public static Vector4 SampleNearestClamp(RgbaImage image, Vector2 uv)
    {
        var x = Math.Clamp((int)MathF.Floor(uv.X * image.Width), 0, image.Width - 1);
        var y = Math.Clamp((int)MathF.Floor(uv.Y * image.Height), 0, image.Height - 1);
        return image[x, y];
    }

    /// <summary>LINEAR with CLAMP_TO_EDGE: bilinear between the four nearest texel centres, indices clamped.</summary>
    public static Vector4 SampleBilinearClamp(RgbaImage image, Vector2 uv)
    {
        var x = (uv.X * image.Width) - 0.5f;
        var y = (uv.Y * image.Height) - 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        int Cx(int i) => Math.Clamp(i, 0, image.Width - 1);
        int Cy(int i) => Math.Clamp(i, 0, image.Height - 1);

        var top = Vector4.Lerp(image[Cx(x0), Cy(y0)], image[Cx(x0 + 1), Cy(y0)], fx);
        var bottom = Vector4.Lerp(image[Cx(x0), Cy(y0 + 1)], image[Cx(x0 + 1), Cy(y0 + 1)], fx);
        return Vector4.Lerp(top, bottom, fy);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Fragment programs.

    /// <summary>fx/shockwave.frag: g and b become (tex − 0.5)·intensity + 0.5; r and a pass through.</summary>
    public static Vector4 ShockwaveTexel(Vector4 tex, float intensity) =>
        new(tex.X, ((tex.Y - 0.5f) * intensity) + 0.5f, ((tex.Z - 0.5f) * intensity) + 0.5f, tex.W);

    /// <summary>fx/levelBlend.frag:16 — the shifted coordinate (GL bottom-up uv) falls outside [0, 1].</summary>
    public static bool IsOffEdge(Vector2 coord) => coord.X < 0f || coord.X > 1f || coord.Y < 0f || coord.Y > 1f;

    /// <summary>fx/levelBlend.frag:16-19 for one fragment: 0.8·new, plus 0.93·old(coord) when coord is on the image.</summary>
    public static Vector4 LevelBlend(Vector4 newColour, Vector4? oldAtCoord) =>
        oldAtCoord is { } old ? (0.8f * newColour) + (0.93f * old) : 0.8f * newColour;

    /// <summary>
    /// e_graphics.js:1534-1535: the ALT pass's uniform shift, (camera − last camera)·zoom / target size, in GL
    /// bottom-up uv.
    /// </summary>
    public static Vector2 AltShift(Vector2 cameraDelta, float zoom, Vector2 targetSize) => cameraDelta * zoom / targetSize;

    /// <summary>
    /// Where <see cref="PingPongStep"/> moves content, in top-down pixels per step. A pixel reads old(uv + shift), so
    /// content moves by −shift: −x in columns; GL +y is up, so −y up is +rows down.
    /// </summary>
    public static Vector2 ExpectedDisplacementTopDown(Vector2 shiftGl, Vector2 targetSize) =>
        new(-shiftGl.X * targetSize.X, shiftGl.Y * targetSize.Y);

    /// <summary>
    /// One ALT pass (render_BlendLastLevelFrameWithNew, e_graphics.js:1522-1554, fx/levelBlend.frag) over a whole
    /// image: per pixel, coord = vTexCoord + shift in GL uv; off the image → 0.8·new, else 0.8·new + 0.93·old(coord)
    /// sampled LINEAR + CLAMP_TO_EDGE. The fragment is clamped to [0, 1] (UNORM target) and blended with WebGL's
    /// factors over the pass's clear (0, 0, 0, 1) (:1530 clears with the last clear colour, set at :1470), i.e.
    /// <see cref="FoldOverOpaqueBlack"/>, then stored as 8 bits.
    /// </summary>
    public static RgbaImage PingPongStep(RgbaImage newImage, RgbaImage oldImage, Vector2 shiftGl)
    {
        if (newImage.Width != oldImage.Width || newImage.Height != oldImage.Height)
        {
            throw new ArgumentException("new and old must be the same size (render_BlendLastLevelFrameWithNew)");
        }

        var w = newImage.Width;
        var h = newImage.Height;
        var result = new RgbaImage(w, h);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var t = new Vector2((x + 0.5f) / w, (y + 0.5f) / h);
                var newColour = SampleBilinearClamp(newImage, ClampToEdge(t, newImage.Size));

                var coordGl = new Vector2(t.X, 1f - t.Y) + shiftGl;
                Vector4? old = null;
                if (!IsOffEdge(coordGl))
                {
                    var coordTopDown = new Vector2(coordGl.X, 1f - coordGl.Y);
                    old = SampleBilinearClamp(oldImage, ClampToEdge(coordTopDown, oldImage.Size));
                }

                var fragment = Saturate(LevelBlend(newColour, old));
                result[x, y] = Quantize(FoldOverOpaqueBlack(fragment));
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Camera (e_graphics.js:1335-1355) and rasterisation.

    /// <summary>
    /// calc_CameraMatrices as gl-matrix builds it: ortho(−hw, hw, −hh, hh, 0, 1) · rotateZ(0) · translate(−cam), column
    /// major (element [col·4 + row]) as uploaded by uniformMatrix4fv. With near 0 / far 1, clip z = −2z − 1.
    /// </summary>
    public static float[] OrthoCameraMatrix(float halfWidth, float halfHeight, Vector2 camera)
    {
        const float near = 0f;
        const float far = 1f;
        float left = -halfWidth, right = halfWidth, bottom = -halfHeight, top = halfHeight;
        var rl = right - left;
        var tb = top - bottom;
        var fn = far - near;

        var m = new float[16];
        m[0] = 2f / rl;
        m[5] = 2f / tb;
        m[10] = -2f / fn;
        m[12] = -(left + right) / rl;
        m[13] = -(top + bottom) / tb;
        m[14] = -(far + near) / fn;
        m[15] = 1f;

        // mat4.rotateZ by camera_rotation 0 (:1348-1349) is the identity.
        // mat4.translate(m, (−cam.x, −cam.y, 0)) (:1351-1354): column 3 += m · t.
        var tx = -camera.X;
        var ty = -camera.Y;
        m[12] += (m[0] * tx) + (m[4] * ty);
        m[13] += (m[1] * tx) + (m[5] * ty);
        m[14] += (m[2] * tx) + (m[6] * ty);
        m[15] += (m[3] * tx) + (m[7] * ty);
        return m;
    }

    /// <summary>m · p for a column-major 4x4.</summary>
    public static Vector4 Transform(float[] m, Vector4 p) => new(
        (m[0] * p.X) + (m[4] * p.Y) + (m[8] * p.Z) + (m[12] * p.W),
        (m[1] * p.X) + (m[5] * p.Y) + (m[9] * p.Z) + (m[13] * p.W),
        (m[2] * p.X) + (m[6] * p.Y) + (m[10] * p.Z) + (m[14] * p.W),
        (m[3] * p.X) + (m[7] * p.Y) + (m[11] * p.Z) + (m[15] * p.W));

    /// <summary>
    /// A vertex through the GL pipeline: clip = m · (x, y, z, 1), then window x/y in top-down pixels (NDC +y is the
    /// top row of a readback) and window depth (ndc.z + 1) / 2 with glDepthRange(0, 1). Vulkan reaches the same window
    /// depth through the vertex shader's clip z remap (z + w)·0.5 (WorldTriVeldridStage.cs:49).
    /// </summary>
    public static Vector3 ToWindow(float[] m, float x, float y, float z, int width, int height)
    {
        var clip = Transform(m, new Vector4(x, y, z, 1f));
        var ndc = new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
        return new Vector3((ndc.X + 1f) * 0.5f * width, (1f - ndc.Y) * 0.5f * height, (ndc.Z + 1f) * 0.5f);
    }

    /// <summary>
    /// A 0..1 window depth as the DEPTH_COMPONENT16 / R16_UNorm buffer stores it: round(z·65535) (UNorm16). Two depths
    /// that store the same 16-bit value tie, and a tie fails LESS, so the first fragment drawn stays even when the later
    /// one is nearer in float.
    /// </summary>
    public static ushort QuantizeDepth16(float depth) => (ushort)MathF.Round(Math.Clamp(depth, 0f, 1f) * 65535f);

    /// <summary>
    /// A fragment's window depth in plane form, z = s0.z + b1·(s1.z − s0.z) + b2·(s2.z − s0.z), from the window
    /// positions of the triangle's vertices and the barycentric weights of s1 and s2. When the three vertex depths are
    /// equal both differences are exactly 0, so every fragment gets exactly s0.z, as a GPU's interpolation of a constant
    /// depth does. The sum form b0·z0 + b1·z1 + b2·z2 with float weights does not: its rounding error moves z by an ulp,
    /// and at z = 0.5 (32767.5 in 16-bit steps, a rounding midpoint) that alone flips the stored value between 32767
    /// and 32768 from pixel to pixel.
    /// </summary>
    public static float InterpolateDepth(Vector3 s0, Vector3 s1, Vector3 s2, float b1, float b2) =>
        s0.Z + (b1 * (s1.Z - s0.Z)) + (b2 * (s2.Z - s0.Z));

    /// <summary>
    /// render_LevelGeometry / render_EchoMap / render_Debug state on a cleared target: each triangle's vertices go
    /// through levelGeometry.vert:11 (z = −depth) and <paramref name="m"/>, pixel centres inside the triangle take the
    /// interpolated colour, depth test LESS (the WebGL default, never changed) with depth writes, WebGL blending
    /// (<see cref="WebGlBlend"/>) and 8-bit storage, in draw order.
    /// <para>
    /// Depth is modelled as the GPU stores it. The target's depth attachment is R16_UNorm, like the original's
    /// DEPTH_COMPONENT16 (e_graphics.js:870-1005). The window depth is (clip z / w + 1) / 2 on GL with
    /// glDepthRange(0, 1); on Vulkan (zero-to-one clip depth) WorldTriVeldridStage's vertex shader remaps clip z to
    /// (z + w)·0.5 (WorldTriVeldridStage.cs:49), which gives the same value. Each fragment's depth is interpolated in
    /// plane form (<see cref="InterpolateDepth"/>, exact for equal vertex depths) and stored as
    /// <see cref="QuantizeDepth16"/> = round(z·65535) before the LESS test. So a later triangle at the same depth, or
    /// one nearer by less than a 16-bit step, fails LESS and the first one drawn keeps the overlap.
    /// </para>
    /// <para>
    /// Rasterisation: coverage is sampled at pixel centres (x + 0.5, y + 0.5) (<see cref="RasterTriangle"/>). Its edge
    /// test is inclusive rather than the GPU's top-left rule, but every centre within <see cref="EdgeAmbiguityPx"/> of
    /// an edge is don't-care, so the fill rule cannot decide a compared pixel.
    /// </para>
    /// </summary>
    public static WorldTriangleResult RenderWorldTriangles(
        IReadOnlyList<WorldTriangle> triangles, int width, int height, float[] m, Vector4 clear)
    {
        var image = RgbaImage.Filled(width, height, clear);
        var care = new bool[width * height];
        Array.Fill(care, true);
        var depth = new ushort[width * height];
        Array.Fill(depth, ushort.MaxValue); // clear(DEPTH_BUFFER_BIT) to 1.0
        var coverage = new bool[triangles.Count][];

        for (var i = 0; i < triangles.Count; i++)
        {
            var tri = triangles[i];
            var s0 = ToWindow(m, tri.V0.X, tri.V0.Y, -tri.Depth, width, height);
            var s1 = ToWindow(m, tri.V1.X, tri.V1.Y, -tri.Depth, width, height);
            var s2 = ToWindow(m, tri.V2.X, tri.V2.Y, -tri.Depth, width, height);
            var covered = new bool[width * height];
            coverage[i] = covered;

            RasterTriangle(s0, s1, s2, width, height, care, (index, b0, b1, b2) =>
            {
                covered[index] = true;
                var z = QuantizeDepth16(InterpolateDepth(s0, s1, s2, b1, b2));
                if (z >= depth[index])
                {
                    return; // depthFunc LESS on the stored 16-bit values: equal (a tie) or further fails
                }

                depth[index] = z;
                var src = Saturate((b0 * tri.V0.Colour) + (b1 * tri.V1.Colour) + (b2 * tri.V2.Colour));
                image.Pixels[index] = Quantize(WebGlBlend(src, image.Pixels[index]));
            });
        }

        var probe = -1;
        for (var index = 0; index < width * height && triangles.Count >= 2; index++)
        {
            if (!care[index] || !coverage[0][index] || !coverage[1][index])
            {
                continue;
            }

            var onlyFirstTwo = true;
            for (var i = 2; i < triangles.Count; i++)
            {
                onlyFirstTwo &= !coverage[i][index];
            }

            if (onlyFirstTwo)
            {
                probe = index;
                break;
            }
        }

        var laterWins = Vector4.Zero;
        if (probe >= 0)
        {
            var second = InterpolateColour(triangles[1], m, width, height, probe % width, probe / width);
            laterWins = Quantize(WebGlBlend(second, image.Pixels[probe]));
        }

        return new WorldTriangleResult(image, care, probe, laterWins);
    }

    /// <summary>
    /// render_WarpMap (e_graphics.js:1425-1462) on a target cleared to <paramref name="clear"/>: depth test off
    /// (:1302), each quad's triangles through shockwave.vert (z = 0) and <paramref name="m"/>, the shock texture
    /// sampled NEAREST (magnified) + CLAMP_TO_EDGE at the interpolated uv (GL v = 1 is the image's top row, as
    /// UNPACK_FLIP_Y uploads it, :459), <see cref="ShockwaveTexel"/> with the interpolated intensity, WebGL blending
    /// and 8-bit storage, in draw order.
    /// </summary>
    public static RasterResult RenderShockQuads(
        IReadOnlyList<ShockQuad> quads, RgbaImage shock, int width, int height, float[] m, Vector4 clear)
    {
        var image = RgbaImage.Filled(width, height, clear);
        var care = new bool[width * height];
        Array.Fill(care, true);

        foreach (var quad in quads)
        {
            var v = quad.TriangleVertices();
            for (var t = 0; t < v.Length; t += 3)
            {
                var a = v[t];
                var b = v[t + 1];
                var c = v[t + 2];
                var sa = ToWindow(m, a.X, a.Y, 0f, width, height);
                var sb = ToWindow(m, b.X, b.Y, 0f, width, height);
                var sc = ToWindow(m, c.X, c.Y, 0f, width, height);

                RasterTriangle(sa, sb, sc, width, height, care, (index, b0, b1, b2) =>
                {
                    var u = (b0 * a.U) + (b1 * b.U) + (b2 * c.U);
                    var vGl = (b0 * a.V) + (b1 * b.V) + (b2 * c.V);
                    var intensity = (b0 * a.Intensity) + (b1 * b.Intensity) + (b2 * c.Intensity);
                    var uvTopDown = new Vector2(u, 1f - vGl);

                    if (NearTexelBoundary(uvTopDown.X * shock.Width) || NearTexelBoundary(uvTopDown.Y * shock.Height))
                    {
                        care[index] = false;
                    }

                    var tex = SampleNearestClamp(shock, uvTopDown);
                    var src = Saturate(ShockwaveTexel(tex, intensity));
                    image.Pixels[index] = Quantize(WebGlBlend(src, image.Pixels[index]));
                });
            }
        }

        return new RasterResult(image, care);
    }

    /// <summary>
    /// Case 2: the 2-input full-screen shader (Shaders/fold2.glsl), per pixel at top-down t: the level texture at
    /// t·<see cref="FitScenes.FoldLevelScale"/> − <see cref="FitScenes.FoldLevelOffset"/> through CLAMP_TO_EDGE
    /// (LINEAR), the noise texture's red at t·<see cref="FitScenes.FoldNoiseScale"/> − <see cref="FitScenes.FoldNoiseOffset"/>
    /// through MIRRORED_REPEAT (NEAREST), src = (level.rgb, noise), written as <see cref="FoldOverOpaqueBlack"/>.
    /// </summary>
    public static RgbaImage RenderFold2(RgbaImage level, RgbaImage noise, int width, int height)
    {
        var result = new RgbaImage(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var t = new Vector2((x + 0.5f) / width, (y + 0.5f) / height);
                var uvLevel = (t * FitScenes.FoldLevelScale) - new Vector2(FitScenes.FoldLevelOffset);
                var lv = SampleBilinearClamp(level, ClampToEdge(uvLevel, level.Size));

                var uvNoise = (t * FitScenes.FoldNoiseScale) - new Vector2(FitScenes.FoldNoiseOffset);
                var nx = MirroredTexel((int)MathF.Floor(uvNoise.X * noise.Width), noise.Width);
                var ny = MirroredTexel((int)MathF.Floor(uvNoise.Y * noise.Height), noise.Height);
                var n = noise[nx, ny].X;

                result[x, y] = Quantize(FoldOverOpaqueBlack(new Vector4(lv.X, lv.Y, lv.Z, n)));
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Procedural textures (RGBA bytes, row 0 = top). No png is read or written.

    /// <summary>A smooth gradient: r across, g down, b along the diagonal, opaque.</summary>
    public static byte[] GradientTexture(int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                bytes[i + 0] = ToByte((float)x / (width - 1));
                bytes[i + 1] = ToByte((float)y / (height - 1));
                bytes[i + 2] = ToByte((float)(x + y) / (width + height - 2));
                bytes[i + 3] = 255;
            }
        }

        return bytes;
    }

    /// <summary>The noise texture's stand-in: xorshift32 bytes in r, g, b, opaque. Same seed, same bytes.</summary>
    public static byte[] NoiseTexture(int width, int height, uint seed)
    {
        var state = seed == 0 ? 0x9E3779B9u : seed;
        var bytes = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                bytes[(i * 4) + c] = (byte)(state >> 24);
            }

            bytes[(i * 4) + 3] = 255;
        }

        return bytes;
    }

    /// <summary>
    /// The shock.png stand-in (n×n): a disc whose r falls off from the centre, g follows x (left 0.25 → right 0.75)
    /// and b follows y (top 0.75 → bottom 0.25), so a mirrored or flipped upload shows. Opaque inside 0.8 of the
    /// radius, alpha 0.5 out to the radius, transparent outside. Stored premultiplied, as the original's
    /// UNPACK_PREMULTIPLY_ALPHA_WEBGL upload holds it (e_graphics.js:461).
    /// </summary>
    public static byte[] ShockStandIn(int n)
    {
        var bytes = new byte[n * n * 4];
        var centre = n * 0.5f;
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var dx = (x + 0.5f - centre) / centre;
                var dy = (y + 0.5f - centre) / centre;
                var r = MathF.Sqrt((dx * dx) + (dy * dy));
                var alpha = r <= 0.8f ? 1f : r <= 1f ? 0.5f : 0f;
                var colour = new Vector3(1f - Math.Min(r, 1f), 0.5f + (0.25f * dx), 0.5f - (0.25f * dy)) * alpha;
                var i = ((y * n) + x) * 4;
                bytes[i + 0] = ToByte(colour.X);
                bytes[i + 1] = ToByte(colour.Y);
                bytes[i + 2] = ToByte(colour.Z);
                bytes[i + 3] = ToByte(alpha);
            }
        }

        return bytes;
    }

    /// <summary>A solid background with one solid block (inclusive-exclusive pixel rectangle).</summary>
    public static byte[] BlockTexture(int width, int height, int blockX, int blockY, int blockWidth, int blockHeight,
                                      Vector4 block, Vector4 background)
    {
        var bytes = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var inside = x >= blockX && x < blockX + blockWidth && y >= blockY && y < blockY + blockHeight;
                var c = inside ? block : background;
                var i = ((y * width) + x) * 4;
                bytes[i + 0] = ToByte(c.X);
                bytes[i + 1] = ToByte(c.Y);
                bytes[i + 2] = ToByte(c.Z);
                bytes[i + 3] = ToByte(c.W);
            }
        }

        return bytes;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Comparison and measurement.

    /// <summary>
    /// Compares a readback with its reference over the pixels <paramref name="care"/> marks (all when null), all four
    /// channels. Pass means every channel is within <see cref="Tolerance"/>. <see cref="CompareResult.Mismatched"/>
    /// counts the compared pixels that are not (the same rule as <see cref="MismatchMask"/>).
    /// </summary>
    public static CompareResult Compare(RgbaImage expected, RgbaImage actual, bool[]? care = null)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return new CompareResult(false, 1f, -1, 0, 0, 0);
        }

        var max = 0f;
        var worst = -1;
        var compared = 0;
        var skipped = 0;
        var mismatched = 0;
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            if (care is not null && !care[i])
            {
                skipped++;
                continue;
            }

            compared++;
            var e = PixelError(expected.Pixels[i], actual.Pixels[i]);
            if (!WithinTolerance(e))
            {
                mismatched++;
            }

            if (worst < 0 || e > max)
            {
                max = e;
                worst = i;
            }
        }

        return new CompareResult(compared > 0 && WithinTolerance(max), max, worst, compared, skipped, mismatched);
    }

    /// <summary>
    /// Per pixel: true where the pixel is compared (<paramref name="care"/> null or true) and some channel is beyond
    /// <see cref="WithinTolerance"/>; false elsewhere, including every don't-care pixel. The same rule as
    /// <see cref="CompareResult.Mismatched"/>.
    /// </summary>
    public static bool[] MismatchMask(RgbaImage expected, RgbaImage actual, bool[]? care)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            throw new ArgumentException($"{actual.Width}x{actual.Height} cannot be compared with {expected.Width}x{expected.Height}");
        }

        var mask = new bool[expected.Pixels.Length];
        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = (care is null || care[i]) && !WithinTolerance(PixelError(expected.Pixels[i], actual.Pixels[i]));
        }

        return mask;
    }

    // The largest per-channel absolute difference of two pixels; NaN counts as the largest possible error.
    private static float PixelError(Vector4 expected, Vector4 actual)
    {
        var d = Vector4.Abs(expected - actual);
        var e = MathF.Max(MathF.Max(d.X, d.Y), MathF.Max(d.Z, d.W));
        return float.IsNaN(e) ? 1f : e;
    }

    /// <summary>A per-channel error the acceptance tolerance (±1/255) allows.</summary>
    public static bool WithinTolerance(float error) => error <= Tolerance + CompareSlack;

    /// <summary>The mean position (x = column, y = row) of the pixels matching <paramref name="select"/>, or null.</summary>
    public static Vector2? Centroid(RgbaImage image, Func<Vector4, bool> select)
    {
        double sx = 0, sy = 0;
        var count = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (select(image[x, y]))
                {
                    sx += x;
                    sy += y;
                    count++;
                }
            }
        }

        return count == 0 ? null : new Vector2((float)(sx / count), (float)(sy / count));
    }

    /// <summary>Each channel clamped to [0, 1], as a fixed-point colour buffer clamps a fragment before blending.</summary>
    public static Vector4 Saturate(Vector4 v) => Vector4.Clamp(v, Vector4.Zero, Vector4.One);

    /// <summary>A 0..1 colour as an RGBA8 target stores it and reads back (round to nearest).</summary>
    public static Vector4 Quantize(Vector4 v)
    {
        var c = Saturate(v);
        return new Vector4(MathF.Round(c.X * 255f), MathF.Round(c.Y * 255f), MathF.Round(c.Z * 255f), MathF.Round(c.W * 255f)) / 255f;
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static byte ToByte(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    private static float Fract(float x) => x - MathF.Floor(x);

    private static bool NearTexelBoundary(float texelCoordinate)
    {
        var f = texelCoordinate - MathF.Floor(texelCoordinate);
        return f < TexelAmbiguity || f > 1.0 - TexelAmbiguity;
    }

    private static Vector4 InterpolateColour(WorldTriangle tri, float[] m, int width, int height, int x, int y)
    {
        var s0 = ToWindow(m, tri.V0.X, tri.V0.Y, -tri.Depth, width, height);
        var s1 = ToWindow(m, tri.V1.X, tri.V1.Y, -tri.Depth, width, height);
        var s2 = ToWindow(m, tri.V2.X, tri.V2.Y, -tri.Depth, width, height);
        var p = new Vector2(x + 0.5f, y + 0.5f);
        var area = Edge(Xy(s0), Xy(s1), Xy(s2));
        var b0 = (float)(Edge(Xy(s1), Xy(s2), p) / area);
        var b1 = (float)(Edge(Xy(s2), Xy(s0), p) / area);
        var b2 = (float)(Edge(Xy(s0), Xy(s1), p) / area);
        return Saturate((b0 * tri.V0.Colour) + (b1 * tri.V1.Colour) + (b2 * tri.V2.Colour));
    }

    private static Vector2 Xy(Vector3 v) => new(v.X, v.Y);

    // Twice the signed area of (a, b, p), in double: at 1312 px the products reach ~1e6 and float would lose the
    // sub-pixel distances EdgeAmbiguityPx is about.
    private static double Edge(Vector2 a, Vector2 b, Vector2 p) =>
        (((double)b.X - a.X) * ((double)p.Y - a.Y)) - (((double)b.Y - a.Y) * ((double)p.X - a.X));

    private static double SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        double abx = b.X - a.X, aby = b.Y - a.Y;
        double apx = p.X - a.X, apy = p.Y - a.Y;
        var lengthSquared = (abx * abx) + (aby * aby);
        var t = lengthSquared <= 0 ? 0 : Math.Clamp(((apx * abx) + (apy * aby)) / lengthSquared, 0, 1);
        double dx = apx - (t * abx), dy = apy - (t * aby);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// Pixel-centre coverage of one triangle (either winding: no culling, e_graphics.js:466). <paramref name="shade"/>
    /// gets the pixel index and the barycentric weights of a, b and c. A centre within <see cref="EdgeAmbiguityPx"/> of
    /// an edge is marked don't-care, covered or not.
    /// </summary>
    private static void RasterTriangle(Vector3 a3, Vector3 b3, Vector3 c3, int width, int height, bool[] care,
                                       Action<int, float, float, float> shade)
    {
        Vector2 a = Xy(a3), b = Xy(b3), c = Xy(c3);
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
                var e0 = Edge(b, c, p);
                var e1 = Edge(c, a, p);
                var e2 = Edge(a, b, p);
                var index = (y * width) + x;

                var w0 = e0 / area;
                var w1 = e1 / area;
                var w2 = e2 / area;
                var inside = w0 >= 0 && w1 >= 0 && w2 >= 0;

                // Distance to the triangle's boundary (its three segments), covered or not.
                var distance = Math.Min(SegmentDistance(p, b, c), Math.Min(SegmentDistance(p, c, a), SegmentDistance(p, a, b)));
                if (distance < EdgeAmbiguityPx)
                {
                    care[index] = false;
                }

                if (inside)
                {
                    shade(index, (float)w0, (float)w1, (float)w2);
                }
            }
        }
    }
}

/// <summary>
/// The four cases' fixed content, shared by FitApp (what it draws) and CpuReference (what it expects). Pure data.
/// </summary>
public static class FitScenes
{
    // ---- Case 1: world triangles (render_LevelGeometry / render_EchoMap / render_Debug state).

    /// <summary>The BASE/LEVEL target size: 2 · r_halfwidth, with ortho ±656 at zoom 1 (e_graphics.js:1342-1345).</summary>
    public const int WorldSize = 1312;

    public const float WorldHalf = 656f;

    /// <summary>A non-zero camera so T(−cam) (e_graphics.js:1351-1354) is exercised.</summary>
    public static readonly Vector2 Camera = new(100f, -50f);

    /// <summary>clearColour (0, 0, 0, 1) of BASE and ECHO (e_graphics.js:1400, :1470).</summary>
    public static readonly Vector4 WorldClear = new(0f, 0f, 0f, 1f);

    /// <summary>
    /// Drawn in this order. 0 and 1 share depth 0.5 and overlap: under LESS the later one (1) is dropped there. 2 is
    /// behind 0 (depth 0.7) and drawn after it, so it is dropped where 0 is. 3 is in front (depth 0.3) and blends over
    /// all of them with alpha below 1, so WebGL's alpha = Sa² + Da(1 − Sa) shows. Vertex coordinates have odd
    /// fractions so few pixel centres sit on an edge.
    /// </summary>
    public static readonly WorldTriangle[] WorldTriangles =
    {
        new(new WorldVertex(-300.3f, -200.7f, new Vector4(1f, 0f, 0f, 0.8f)),
            new WorldVertex(300.1f, -150.2f, new Vector4(1f, 0.5f, 0f, 0.6f)),
            new WorldVertex(-50.6f, 350.9f, new Vector4(0.8f, 0f, 0.4f, 0.7f)),
            0.5f),
        new(new WorldVertex(-100.2f, -300.4f, new Vector4(0f, 1f, 0f, 0.7f)),
            new WorldVertex(420.7f, 50.3f, new Vector4(0f, 0.8f, 0.5f, 0.9f)),
            new WorldVertex(60.9f, 420.1f, new Vector4(0.2f, 1f, 0.2f, 0.5f)),
            0.5f),
        new(new WorldVertex(-450.5f, 0.3f, new Vector4(0.3f, 0.3f, 1f, 1f)),
            new WorldVertex(-150.4f, -400.6f, new Vector4(0.3f, 1f, 0.3f, 1f)),
            new WorldVertex(0.2f, 100.8f, new Vector4(1f, 1f, 0.3f, 1f)),
            0.7f),
        new(new WorldVertex(-200.1f, 100.4f, new Vector4(0f, 0f, 1f, 0.5f)),
            new WorldVertex(250.6f, 200.2f, new Vector4(0f, 1f, 1f, 0.5f)),
            new WorldVertex(0.7f, -350.5f, new Vector4(1f, 1f, 1f, 0.25f)),
            0.3f),
    };

    // ---- Case 2: the 2-input full-screen shader (Shaders/fold2.glsl uses the same constants as literals).

    public const int FoldSize = 256;

    public const int LevelTextureSize = 64;

    public const int NoiseTextureSize = 32;

    public const uint NoiseSeed = 20151114;

    /// <summary>uvLevel = t·1.5 − 0.25 runs a quarter past every edge, so CLAMP_TO_EDGE decides the border.</summary>
    public const float FoldLevelScale = 1.5f;

    public const float FoldLevelOffset = 0.25f;

    /// <summary>uvNoise = t·3 − 1 spans [−1, 2]: three mirrored periods, the middle one upright.</summary>
    public const float FoldNoiseScale = 3f;

    public const float FoldNoiseOffset = 1f;

    // ---- Case 3: the ALT ping-pong (render_BlendLastLevelFrameWithNew).

    public const int AltSize = 256;

    /// <summary>The camera moved right 8 and up 4 world units since the last frame, at zoom 1.</summary>
    public static readonly Vector2 AltCameraDelta = new(8f, 4f);

    public const float AltZoom = 1f;

    /// <summary>The ALT targets' clear (e_graphics.js:1530 with the clear colour last set at :1470).</summary>
    public static readonly Vector4 AltClear = new(0f, 0f, 0f, 1f);

    public const int BlockX = 120;

    public const int BlockY = 100;

    public const int BlockWidth = 32;

    public const int BlockHeight = 24;

    public static readonly Vector4 BlockColour = new(1f, 0.5f, 0.25f, 1f);

    /// <summary>The LEVEL background the block sits on (opaque black).</summary>
    public static readonly Vector4 BlockBackground = new(0f, 0f, 0f, 1f);

    /// <summary>The ALT pass's uniform shift for <see cref="AltCameraDelta"/>, GL bottom-up uv.</summary>
    public static Vector2 AltShiftGl => CpuReference.AltShift(AltCameraDelta, AltZoom, new Vector2(AltSize));

    /// <summary>Block pixels in a Case 3 output: red well above the black background.</summary>
    public static bool IsBlockPixel(Vector4 c) => c.X > 0.3f;

    // ---- Case 4: shockwave quads (render_WarpMap).

    /// <summary>The WARP target, w_width × w_height.</summary>
    public const int WarpSize = 400;

    public const int ShockTextureSize = 16;

    /// <summary>render_WarpMap's clear (e_graphics.js:1434).</summary>
    public static readonly Vector4 WarpClear = new(0f, 0.5f, 0.5f, 1f);

    /// <summary>
    /// Two overlapping quads with a different intensity at each corner. The WARP pass uses cameraMatrix_Ortho_Level
    /// (ortho ±656, e_graphics.js:1439) in a 400×400 viewport, so world units shrink by 400/1312 and the 16-texel
    /// stand-in is still magnified (NEAREST).
    /// </summary>
    public static readonly ShockQuad[] ShockQuads =
    {
        Quad(-200f, 150f, 250f, 1f, 0.5f, 0f, 0.75f),
        Quad(150f, -100f, 300f, 0.2f, 1f, 1f, 0.4f),
    };

    /// <summary>A square quad; uv in the original's GL convention (v = 1 at the top edge).</summary>
    public static ShockQuad Quad(float centreX, float centreY, float half,
                                 float topLeft, float topRight, float bottomRight, float bottomLeft) =>
        new(new ShockVertex(centreX - half, centreY + half, 0f, 1f, topLeft),
            new ShockVertex(centreX + half, centreY + half, 1f, 1f, topRight),
            new ShockVertex(centreX + half, centreY - half, 1f, 0f, bottomRight),
            new ShockVertex(centreX - half, centreY - half, 0f, 0f, bottomLeft));
}
