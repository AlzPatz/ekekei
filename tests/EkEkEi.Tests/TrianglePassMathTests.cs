using System.Numerics;
using EkEkEi.Game;
using EkEkEi.Graphics;

namespace EkEkEi.Tests;

/// <summary>
/// The CPU side of the P8a triangle passes (<see cref="TrianglePassMath"/>): the equal-depth first-wins rule through the
/// CPU twin (UNorm16 depth, plane-form interpolation), the WebGL blend arithmetic of the walls and of ECHO (Q2, Q-W3),
/// the stable far-first sort, the world camera matrix and the shockwave index order. No GPU.
/// </summary>
public class TrianglePassMathTests
{
    // Byte-exact compares: both sides are quantised to 8 bits by the same Quantize, so equal means bitwise equal.
    private static readonly Vector4 Clear = new(0f, 0f, 0f, 1f);

    [Fact]
    public void EqualDepthOverlappingWallTriangles_TheLaterOneIsAbsentAtEveryOverlapPixel()
    {
        // Wall depth 0.35 gives window depth 0.35 - 0.1 = 0.25 (debugtriworld.vert:11): 0.25 * 65535 = 16383.75, not a
        // .5 rounding midpoint, so the tie does not hinge on how a midpoint rounds (FIT.md Case 1 cause and fix).
        const double depth = 0.35;
        Assert.Equal(0.25, TrianglePassMath.WallWindowDepth(depth), 12);
        Assert.NotEqual(0.5, (0.25 * 65535) % 1.0);

        var first = Wall(-100.3f, -80.7f, 120.1f, -60.2f, 10.6f, 140.9f, depth, 0.6);
        var later = Wall(-40.2f, -120.4f, 160.7f, 20.3f, -20.9f, 110.1f, depth, 0.9);
        var m = TrianglePassMath.OrthoCameraMatrix(TrianglePassMath.RenderHalfExtent, 15.0, 15.0);
        const int size = RenderPipeline.RenderAreaSize;

        var both = Render(m, size, first, later);
        var firstOnly = Render(m, size, first);
        var laterOnly = Render(m, size, later);

        var overlap = 0;
        var laterVisibleElsewhere = 0;
        for (var i = 0; i < both.Length; i++)
        {
            var coveredByFirst = firstOnly[i] != Clear;
            var coveredByLater = laterOnly[i] != Clear;
            if (coveredByFirst && coveredByLater)
            {
                overlap++;
                // The later triangle fails LESS (equal UNorm16 depth): the pixel is the first triangle's alone.
                Assert.Equal(firstOnly[i], both[i]);
                Assert.NotEqual(TrianglePassMath.Quantize(TrianglePassMath.WebGlBlend(Grey(0.9f), firstOnly[i])), both[i]);
            }
            else if (coveredByLater)
            {
                laterVisibleElsewhere++;
                Assert.Equal(laterOnly[i], both[i]);
            }
        }

        // Guards: the triangles do overlap, and the later one is drawn where the first is not.
        Assert.True(overlap > 1000, $"overlap {overlap}");
        Assert.True(laterVisibleElsewhere > 1000, $"later alone {laterVisibleElsewhere}");
    }

    [Fact]
    public void NearerWallTriangleDrawnLater_StillWins_SoTheTieTestIsAboutEqualDepthOnly()
    {
        // The same two triangles with the later one nearer by far more than a 16-bit step: LESS passes and it blends on top.
        var first = Wall(-100.3f, -80.7f, 120.1f, -60.2f, 10.6f, 140.9f, 0.35, 0.6);
        var later = Wall(-40.2f, -120.4f, 160.7f, 20.3f, -20.9f, 110.1f, 0.30, 0.9);
        var m = TrianglePassMath.OrthoCameraMatrix(TrianglePassMath.RenderHalfExtent, 15.0, 15.0);
        const int size = RenderPipeline.RenderAreaSize;

        var both = Render(m, size, first, later);
        var firstOnly = Render(m, size, first);
        var laterOnly = Render(m, size, later);

        var checkedPixels = 0;
        for (var i = 0; i < both.Length; i++)
        {
            if (firstOnly[i] != Clear && laterOnly[i] != Clear)
            {
                checkedPixels++;
                Assert.Equal(TrianglePassMath.Quantize(TrianglePassMath.WebGlBlend(Grey(0.9f), firstOnly[i])), both[i]);
            }
        }

        Assert.True(checkedPixels > 1000);
    }

    [Theory]
    [InlineData(0.6f, 0f, 0f, 0f, 1f)]
    [InlineData(0.9f, 0.36f, 0.36f, 0.36f, 0.76f)]
    [InlineData(0.25f, 0.2f, 0.5f, 0.75f, 0.4f)]
    public void WallBlend_RgbIsSSquaredPlusDstTimesOneMinusS_AndAlphaIsBlendedToo(float s, float dr, float dg, float db, float da)
    {
        // Pass 4b: per-vertex colour (s, s, s, s) through SRC_ALPHA / ONE_MINUS_SRC_ALPHA on rgb and alpha (Q-W3).
        var dst = new Vector4(dr, dg, db, da);
        var result = TrianglePassMath.WebGlBlend(Grey(s), dst);

        Assert.Equal((s * s) + (dr * (1f - s)), result.X, 6);
        Assert.Equal((s * s) + (dg * (1f - s)), result.Y, 6);
        Assert.Equal((s * s) + (db * (1f - s)), result.Z, 6);
        Assert.Equal((s * s) + (da * (1f - s)), result.W, 6);
    }

    [Theory]
    [InlineData(0.5f, 0f, 0f, 0f, 1f)]
    [InlineData(0.8f, 0.3f, 0.6f, 0.2f, 0.9f)]
    [InlineData(1f, 0.4f, 0.4f, 0.4f, 1f)]
    public void EchoColour_IsZeroOneOneOneTimesI_SoGIsISquaredPlusDst_AndRIsOnlyDst(float i, float dr, float dg, float db, float da)
    {
        // uniform4f(loc, false, 1, 1, 1, 1) shifts the arguments: uColour = (0, 1, 1, 1) (Q2).
        Assert.Equal(new Vector4(0f, 1f, 1f, 1f), TrianglePassMath.EchoUniformColour);
        Assert.Equal(new Vector4(0f, i, i, i), TrianglePassMath.EchoColour(i));

        var dst = new Vector4(dr, dg, db, da);
        var result = TrianglePassMath.WebGlBlend(TrianglePassMath.EchoColour(i), dst);

        Assert.Equal(dr * (1f - i), result.X, 6);
        Assert.Equal((i * i) + (dg * (1f - i)), result.Y, 6);
        Assert.Equal((i * i) + (db * (1f - i)), result.Z, 6);
        Assert.Equal((i * i) + (da * (1f - i)), result.W, 6);
    }

    [Fact]
    public void SortFarFirst_IsDescendingByDepth_AndStableForEqualDepths()
    {
        var requests = new (string Id, double Depth)[]
        {
            ("a", 0.5), ("b", 0.9), ("c", 0.5), ("d", 0.9), ("e", 0.7), ("f", 0.9), ("g", 0.5),
        };

        var sorted = TrianglePassMath.SortFarFirst(requests, r => r.Depth);

        Assert.Equal(new[] { "b", "d", "f", "e", "a", "c", "g" }, sorted.Select(r => r.Id).ToArray());
    }

    [Fact]
    public void SortFarFirst_AllAtOneDepth_KeepsRequestOrder()
    {
        // Every level triangle is at 0.9 and every wall triangle at 0.8, so in practice the sort must change nothing.
        var walls = Enumerable.Range(0, 300).Select(i => (Id: i, Depth: EkCore.DepthWallTri)).ToList();

        var sorted = TrianglePassMath.SortFarFirst(walls, w => w.Depth);

        Assert.Equal(Enumerable.Range(0, 300).ToArray(), sorted.Select(w => w.Id).ToArray());
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(15.0, 15.0)]
    [InlineData(255.0, -225.0)]
    [InlineData(-1234.5, 876.25)]
    public void OrthoCameraMatrix_MapsTheCameraToNdcZero_AndPlusMinus656ToPlusMinusOne(double camX, double camY)
    {
        var m = TrianglePassMath.OrthoCameraMatrix(TrianglePassMath.RenderHalfExtent, camX, camY);

        // float32 matrix entries (gl-matrix's Float32Array): 2/1312 and −cam·2/1312 are stored as float, so the result
        // is off by a few float ulps of the larger term; 1e-5 is well above that (|x| ≤ ~2 here) and far below a pixel
        // (1/656 ≈ 1.5e-3 in NDC).
        const float tolerance = 1e-5f;
        var centre = TrianglePassMath.Transform(m, new Vector4((float)camX, (float)camY, 0f, 1f));
        Assert.Equal(0f, centre.X, tolerance);
        Assert.Equal(0f, centre.Y, tolerance);

        var topRight = TrianglePassMath.Transform(m, new Vector4((float)(camX + 656), (float)(camY + 656), 0f, 1f));
        Assert.Equal(1f, topRight.X, tolerance);
        Assert.Equal(1f, topRight.Y, tolerance);

        var bottomLeft = TrianglePassMath.Transform(m, new Vector4((float)(camX - 656), (float)(camY - 656), 0f, 1f));
        Assert.Equal(-1f, bottomLeft.X, tolerance);
        Assert.Equal(-1f, bottomLeft.Y, tolerance);
        Assert.Equal(1f, bottomLeft.W);
    }

    [Fact]
    public void WindowDepths_BaseIsDepth_WallsAreDepthMinusPointOne_EchoIsHalf()
    {
        var m = TrianglePassMath.OrthoCameraMatrix(TrianglePassMath.RenderHalfExtent, 15.0, 15.0);

        // levelGeometry.vert z = −depth, debugtriworld.vert z = −depth + 0.1, echo.vert z = −0.5; ortho(…, 0, 1) gives
        // clip z = −2z − 1, window depth (ndc z + 1) / 2.
        Assert.Equal(0.9f, TrianglePassMath.ToWindow(m, 15f, 15f, -0.9f + TrianglePassMath.BaseZOffset, 1312, 1312).Z, 6);
        Assert.Equal(0.7f, TrianglePassMath.ToWindow(m, 15f, 15f, -0.8f + TrianglePassMath.WallZOffset, 1312, 1312).Z, 6);
        Assert.Equal(0.5f, TrianglePassMath.ToWindow(m, 15f, 15f, TrianglePassMath.EchoZ, 656, 656).Z, 6);
        Assert.Equal(0.9, TrianglePassMath.BaseWindowDepth(0.9));
        Assert.Equal(0.7, TrianglePassMath.WallWindowDepth(0.8), 12);
        Assert.Equal(0.5, TrianglePassMath.EchoWindowDepth);

        // The world origin offset by the camera lands at the window centre; +y up is toward row 0.
        var centre = TrianglePassMath.ToWindow(m, 15f, 15f, 0f, 1312, 1312);
        Assert.Equal(656f, centre.X, 3);
        Assert.Equal(656f, centre.Y, 3);
        Assert.True(TrianglePassMath.ToWindow(m, 15f, 100f, 0f, 1312, 1312).Y < 656f);
    }

    [Fact]
    public void QuantizeDepth16_RoundsToUNorm16()
    {
        Assert.Equal(0, TrianglePassMath.QuantizeDepth16(0f));
        Assert.Equal(65535, TrianglePassMath.QuantizeDepth16(1f));
        Assert.Equal(65535, TrianglePassMath.QuantizeDepth16(2f));
        Assert.Equal(16384, TrianglePassMath.QuantizeDepth16(0.25f));
    }

    [Fact]
    public void InterpolateDepth_IsExactForEqualVertexDepths()
    {
        var s0 = new Vector3(1.3f, 7.9f, 0.25f);
        var s1 = new Vector3(100.7f, 3.1f, 0.25f);
        var s2 = new Vector3(40.2f, 90.6f, 0.25f);
        foreach (var (b1, b2) in new[] { (0.1f, 0.2f), (0.333333f, 0.333333f), (0.71f, 0.05f) })
        {
            Assert.Equal(0.25f, TrianglePassMath.InterpolateDepth(s0, s1, s2, b1, b2));
        }
    }

    [Fact]
    public void PackShockQuads_FollowsIndexBufferShockWave_012_213()
    {
        // e_graphics.js:1137-1147: per wave 0,1,2,2,1,3 into its 4 vertices (v0 top-left, v1 top-right, v2 bottom-left,
        // v3 bottom-right, ShockwaveSystem.BuildQuads).
        var sw = new ShockwaveSystem();
        sw.Trigger(10.0, 20.0, 1.0, 2000.0, 0.7, 1.0);
        sw.Update(1.0 / 60.0);
        sw.BuildQuads();
        Assert.Equal(4, sw.Quads.Count);

        var dest = new float[1];
        var count = TrianglePassMath.PackShockQuads(sw.Quads, ref dest);

        Assert.Equal(6, count);
        int[] expected = [0, 1, 2, 2, 1, 3];
        for (var v = 0; v < 6; v++)
        {
            var q = sw.Quads[expected[v]];
            var o = v * TrianglePassMath.ShockFloatsPerVertex;
            Assert.Equal(new[] { q.X, q.Y, q.U, q.V, q.Intensity }, dest[o..(o + 5)]);
        }
    }

    [Fact]
    public void PackWallTris_WritesPerVertexColour_AndTheDepthAsFloat()
    {
        var draw = new DrawList();
        draw.AddWallTri(1f, 2f, 3f, 4f, 5f, 6f, 0.8,
                        0.11, 0.12, 0.13, 0.14,
                        0.21, 0.22, 0.23, 0.24,
                        0.31, 0.32, 0.33, 0.34);
        var dest = Array.Empty<float>();

        var count = TrianglePassMath.PackWallTris(draw.WallTris, ref dest);

        Assert.Equal(3, count);
        // x, y, depth, r, g, b, a; AddWallTri takes each vertex colour as a, r, g, b.
        Assert.Equal(new[] { 1f, 2f, 0.8f, 0.12f, 0.13f, 0.14f, 0.11f }, dest[0..7]);
        Assert.Equal(new[] { 3f, 4f, 0.8f, 0.22f, 0.23f, 0.24f, 0.21f }, dest[7..14]);
        Assert.Equal(new[] { 5f, 6f, 0.8f, 0.32f, 0.33f, 0.34f, 0.31f }, dest[14..21]);
    }

    [Fact]
    public void Premultiply_MultipliesRgbByAlpha()
    {
        Vector4[] pixels = [new(1f, 0.5f, 0.25f, 0.5f), new(0.2f, 0.4f, 0.6f, 1f)];

        TrianglePassMath.Premultiply(pixels);

        Assert.Equal(new Vector4(0.5f, 0.25f, 0.125f, 0.5f), pixels[0]);
        Assert.Equal(new Vector4(0.2f, 0.4f, 0.6f, 1f), pixels[1]);
    }

    private static Vector4 Grey(float s) => new(s, s, s, s);

    // A wall triangle as ek_core.js's updateDebug makes them: one colour (s, s, s, s) on every vertex.
    private static WallTri Wall(float x0, float y0, float x1, float y1, float x2, float y2, double depth, double s) => new()
    {
        V0X = x0, V0Y = y0, V1X = x1, V1Y = y1, V2X = x2, V2Y = y2, Depth = depth,
        R0 = s, G0 = s, B0 = s, A0 = s,
        R1 = s, G1 = s, B1 = s, A1 = s,
        R2 = s, G2 = s, B2 = s, A2 = s,
    };

    // The walls pass as RenderPipeline queues it: far-first sort, PackWallTris, z offset +0.1, on a (0, 0, 0, 1) clear.
    private static Vector4[] Render(float[] m, int size, params WallTri[] walls)
    {
        var sorted = TrianglePassMath.SortFarFirst(walls, w => w.Depth);
        var verts = Array.Empty<float>();
        var count = TrianglePassMath.PackWallTris(sorted, ref verts);
        return TrianglePassMath.RasterWorldTriangles(size, size, m, verts, count, TrianglePassMath.WallZOffset, Clear);
    }
}
