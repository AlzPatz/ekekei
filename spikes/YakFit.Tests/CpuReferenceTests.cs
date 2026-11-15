using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using Yak2D;

namespace YakFit.Tests;

// The CPU reference maths of the fit spike (YakFit.CpuReference). No GPU, no window: these run under
// `dotnet test EkEkEi.slnx`. The GPU readbacks are compared against the same functions by `YakFit --backend gl|vulkan`.
public class CpuReferenceTests
{
    private const float Eps = 1e-6f;

    // Quantize rounds to the nearest 1/255, so a hand value and its stored form differ by at most half a step.
    private const float HalfStep = 0.5f / 255f + 1e-6f;

    private static readonly Vector4 OpaqueBlack = new(0f, 0f, 0f, 1f);

    // ---- blend

    [Fact]
    public void WebGlBlend_UsesSrcAlphaOneMinusSrcAlphaOnAllFourChannels()
    {
        var src = new Vector4(0.8f, 0.4f, 0.2f, 0.6f);
        var dst = new Vector4(0.1f, 0.5f, 0.9f, 0.3f);

        var result = CpuReference.WebGlBlend(src, dst);

        AssertClose(new Vector4(
            (0.8f * 0.6f) + (0.1f * 0.4f),
            (0.4f * 0.6f) + (0.5f * 0.4f),
            (0.2f * 0.6f) + (0.9f * 0.4f),
            (0.6f * 0.6f) + (0.3f * 0.4f)), result);
    }

    [Fact]
    public void WebGlAlpha_DiffersFromYak2DAlpha_InAlphaOnly()
    {
        var src = new Vector4(1f, 0f, 0f, 0.5f);
        var dst = new Vector4(0f, 0f, 1f, 1f);

        var webGl = CpuReference.WebGlBlend(src, dst);
        var yak2D = CpuReference.Yak2DAlphaBlend(src, dst);

        AssertClose(new Vector4(0.5f, 0f, 0.5f, 0.75f), webGl);   // a = Sa² + Da(1 − Sa)
        AssertClose(new Vector4(0.5f, 0f, 0.5f, 1f), yak2D);      // a = Sa + Da(1 − Sa)
        Assert.Equal(webGl.X, yak2D.X, Eps);
        Assert.Equal(webGl.Y, yak2D.Y, Eps);
        Assert.Equal(webGl.Z, yak2D.Z, Eps);
        Assert.True(MathF.Abs(webGl.W - yak2D.W) > 0.2f);
    }

    [Fact]
    public void EqualDepthReference_KeepsTheFirstTriangle()
    {
        // Two opaque triangles covering the whole 32×32 view at the same depth: red first, then green.
        var red = new Vector4(1f, 0f, 0f, 1f);
        var green = new Vector4(0f, 1f, 0f, 1f);
        var m = CpuReference.OrthoCameraMatrix(16f, 16f, Vector2.Zero);

        var result = CpuReference.RenderWorldTriangles(
            new[] { CoveringTriangle(red, 0.5f), CoveringTriangle(green, 0.5f) }, 32, 32, m, OpaqueBlack);

        Assert.All(result.Image.Pixels, p => AssertClose(red, p));
    }

    [Fact]
    public void DepthReference_IsLess_NearerLaterTriangleWins_FurtherLaterTriangleIsDropped()
    {
        var red = new Vector4(1f, 0f, 0f, 1f);
        var green = new Vector4(0f, 1f, 0f, 1f);
        var m = CpuReference.OrthoCameraMatrix(16f, 16f, Vector2.Zero);

        var nearer = CpuReference.RenderWorldTriangles(
            new[] { CoveringTriangle(red, 0.5f), CoveringTriangle(green, 0.3f) }, 32, 32, m, OpaqueBlack);
        var further = CpuReference.RenderWorldTriangles(
            new[] { CoveringTriangle(red, 0.5f), CoveringTriangle(green, 0.7f) }, 32, 32, m, OpaqueBlack);

        AssertClose(green, nearer.Image[16, 16]);
        AssertClose(red, further.Image[16, 16]);
    }

    [Fact]
    public void QuantisedDepthTie_LaterTriangleNearerInFloatButEqualInUNorm16_IsDropped()
    {
        // Red at depth 0.250004, then green at 0.25: green is nearer in float, so a float LESS would draw it. Stored as
        // R16_UNorm both are round(z·65535) = 16384 (16384.01 and 16383.75, neither near a .5 midpoint), so they tie,
        // the tie fails LESS and red stays, as on the GPU.
        var red = new Vector4(1f, 0f, 0f, 1f);
        var green = new Vector4(0f, 1f, 0f, 1f);
        var m = CpuReference.OrthoCameraMatrix(16f, 16f, Vector2.Zero);
        var redZ = CpuReference.ToWindow(m, 0f, 0f, -0.250004f, 32, 32).Z;
        var greenZ = CpuReference.ToWindow(m, 0f, 0f, -0.25f, 32, 32).Z;
        Assert.True(greenZ < redZ, $"green {greenZ} must be nearer than red {redZ} in float");
        Assert.Equal((ushort)16384, CpuReference.QuantizeDepth16(redZ));
        Assert.Equal((ushort)16384, CpuReference.QuantizeDepth16(greenZ));

        var result = CpuReference.RenderWorldTriangles(
            new[] { CoveringTriangle(red, 0.250004f), CoveringTriangle(green, 0.25f) }, 32, 32, m, OpaqueBlack);

        Assert.All(result.Image.Pixels, p => AssertClose(red, p));
    }

    [Fact]
    public void MidpointDepth_DifferentlyShapedTrianglesAtHalf_KeepTheFirstAtEveryOverlappingCarePixel()
    {
        // Depth 0.5 is 32767.5 in 16-bit steps, a rounding midpoint. Two opaque triangles of different shape (so their
        // barycentrics differ at every pixel) both cover the whole 128×128 view at depth 0.5. Interpolated exactly, every
        // fragment of both stores the same value, so the first (red) keeps every pixel. A per-pixel ulp in the depth
        // sum can round some pixels to 32767 and others to 32768, and let green win at some.
        var red = new Vector4(1f, 0f, 0f, 1f);
        var green = new Vector4(0f, 1f, 0f, 1f);
        const int size = 128;
        var m = CpuReference.OrthoCameraMatrix(size / 2f, size / 2f, Vector2.Zero);
        var first = new WorldTriangle(
            new WorldVertex(-500.5f, -400.25f, red),
            new WorldVertex(450.75f, -420.5f, red),
            new WorldVertex(20.125f, 600.375f, red),
            0.5f);
        var second = new WorldTriangle(
            new WorldVertex(-801.2f, -602.8f, green),
            new WorldVertex(723.6f, -680.8f, green),
            new WorldVertex(42.4f, 841.6f, green),
            0.5f);

        var result = CpuReference.RenderWorldTriangles(new[] { first, second }, size, size, m, OpaqueBlack);

        // Both triangles' edges lie far outside the view, so every pixel is covered by both and is a care pixel.
        var carePixels = Enumerable.Range(0, size * size).Where(i => result.Care[i]).ToArray();
        Assert.Equal(size * size, carePixels.Length);
        Assert.All(carePixels, i => AssertClose(red, result.Image.Pixels[i]));
    }

    [Fact]
    public void InterpolateDepth_IsExactForEqualVertexDepths_AndPlanarOtherwise()
    {
        foreach (var z in new[] { 0.5f, 0.25f, 0.7f, 0.3141593f })
        {
            var s0 = new Vector3(10.3f, 20.7f, z);
            var s1 = new Vector3(500.1f, 30.2f, z);
            var s2 = new Vector3(200.6f, 400.9f, z);
            for (var b1 = 0f; b1 <= 1f; b1 += 0.0173f)
            {
                for (var b2 = 0f; b1 + b2 <= 1f; b2 += 0.0191f)
                {
                    Assert.Equal(z, CpuReference.InterpolateDepth(s0, s1, s2, b1, b2));
                }
            }
        }

        // Unequal depths: the plane through (0.2, 0.6, 0.4) at b = (0.25, 0.25, 0.5) is 0.2·0.25 + 0.6·0.25 + 0.4·0.5.
        var depth = CpuReference.InterpolateDepth(new Vector3(0f, 0f, 0.2f), new Vector3(1f, 0f, 0.6f), new Vector3(0f, 1f, 0.4f), 0.25f, 0.5f);
        Assert.Equal(0.4f, depth, Eps);
    }

    [Fact]
    public void Case1Scene_HasAnEqualDepthProbeWhereFirstAndLaterWinsDiffer()
    {
        var m = CpuReference.OrthoCameraMatrix(FitScenes.WorldHalf, FitScenes.WorldHalf, FitScenes.Camera);

        var result = CpuReference.RenderWorldTriangles(
            FitScenes.WorldTriangles, FitScenes.WorldSize, FitScenes.WorldSize, m, FitScenes.WorldClear);

        Assert.True(result.ProbeIndex >= 0);
        var first = result.Image.Pixels[result.ProbeIndex];
        var later = result.LaterWinsAtProbe;
        var rgbGap = MathF.Max(MathF.Abs(first.X - later.X), MathF.Max(MathF.Abs(first.Y - later.Y), MathF.Abs(first.Z - later.Z)));
        Assert.True(rgbGap > 10f * CpuReference.Tolerance, $"first {first} and later {later} are too close to tell apart");
    }

    // ---- fold

    [Fact]
    public void Fold_IsWebGlBlendOverOpaqueBlack()
    {
        foreach (var src in new[]
                 {
                     new Vector4(0.6f, 0.4f, 0.2f, 0.5f),
                     new Vector4(1f, 1f, 1f, 0f),
                     new Vector4(0.3f, 0.7f, 0.9f, 1f),
                     new Vector4(0.25f, 0.5f, 0.75f, 0.2f),
                 })
        {
            AssertClose(CpuReference.WebGlBlend(src, OpaqueBlack), CpuReference.FoldOverOpaqueBlack(src));
        }

        // rgb·a, a² + 1 − a
        AssertClose(new Vector4(0.3f, 0.2f, 0.1f, 0.75f), CpuReference.FoldOverOpaqueBlack(new Vector4(0.6f, 0.4f, 0.2f, 0.5f)));
    }

    // ---- clamp

    [Fact]
    public void ClampToEdge_LeavesInRangeUvAlone_AndHoldsOutOfRangeUvAtTheOuterTexelCentres()
    {
        var size = new Vector2(4f, 4f);

        AssertClose(new Vector2(0.3f, 0.6f), CpuReference.ClampToEdge(new Vector2(0.3f, 0.6f), size));
        AssertClose(new Vector2(0.125f, 0.875f), CpuReference.ClampToEdge(new Vector2(-0.2f, 1.3f), size));
        AssertClose(new Vector2(0.875f, 0.125f), CpuReference.ClampToEdge(new Vector2(0.9f, 0.1f), size));
    }

    [Fact]
    public void BilinearClamp_ReadsTheEdgeTexelOutOfRange_AndInterpolatesInRange()
    {
        var image = new RgbaImage(2, 1, new[] { new Vector4(0f, 0f, 0f, 1f), new Vector4(1f, 1f, 1f, 1f) });

        AssertClose(new Vector4(0f, 0f, 0f, 1f), CpuReference.SampleBilinearClamp(image, new Vector2(-1f, 0.5f)));
        AssertClose(new Vector4(1f, 1f, 1f, 1f), CpuReference.SampleBilinearClamp(image, new Vector2(2f, 0.5f)));
        AssertClose(new Vector4(0.5f, 0.5f, 0.5f, 1f), CpuReference.SampleBilinearClamp(image, new Vector2(0.5f, 0.5f)));
        AssertClose(new Vector4(0f, 0f, 0f, 1f), CpuReference.SampleNearestClamp(image, new Vector2(-3f, 9f)));
    }

    // ---- mirror

    [Fact]
    public void MirroredRepeat_FoldsBackPastOneAndZero_WithPeriodTwo()
    {
        Assert.Equal(0.75f, CpuReference.MirroredRepeat(1.25f), Eps);
        Assert.Equal(0.25f, CpuReference.MirroredRepeat(-0.25f), Eps);
        Assert.Equal(0.25f, CpuReference.MirroredRepeat(0.25f), Eps);
        foreach (var f in new[] { -1.7f, -0.3f, 0.1f, 0.6f, 1.4f })
        {
            Assert.Equal(CpuReference.MirroredRepeat(f), CpuReference.MirroredRepeat(f + 2f), 1e-5f);
        }
    }

    [Fact]
    public void MirroredTexel_MirrorsTexelIndices_AndAgreesWithTheNormalisedForm()
    {
        Assert.Equal(new[] { 0, 1, 2, 3, 3, 2, 1, 0, 0, 1 },
                     Enumerable.Range(0, 10).Select(i => CpuReference.MirroredTexel(i, 4)).ToArray());
        Assert.Equal(0, CpuReference.MirroredTexel(-1, 4));
        Assert.Equal(3, CpuReference.MirroredTexel(-4, 4));
        Assert.Equal(3, CpuReference.MirroredTexel(-5, 4));

        const int n = 32;
        for (var u = -1.9f; u < 2.9f; u += 0.0137f)
        {
            var texel = u * n;
            if (MathF.Abs(texel - MathF.Round(texel)) < 1e-3f)
            {
                continue; // on a texel boundary the two forms may round differently
            }

            var fromNormalised = Math.Min((int)MathF.Floor(CpuReference.MirroredRepeat(u) * n), n - 1);
            Assert.Equal(fromNormalised, CpuReference.MirroredTexel((int)MathF.Floor(texel), n));
        }
    }

    // ---- ping-pong (fx/levelBlend.frag)

    [Fact]
    public void PingPong_OnTheImage_IsPointEightNewPlusPointNineThreeOld_FoldedOverTheClear()
    {
        var newImage = RgbaImage.Filled(4, 4, new Vector4(0.25f, 0.25f, 0.25f, 0.25f));
        var oldImage = RgbaImage.Filled(4, 4, new Vector4(0.5f, 0f, 0f, 0.5f));

        var result = CpuReference.PingPongStep(newImage, oldImage, Vector2.Zero);

        // c = 0.8·new + 0.93·old = (0.665, 0.2, 0.2, 0.665); folded: rgb·a, a² + 1 − a.
        var expected = new Vector4(0.665f * 0.665f, 0.2f * 0.665f, 0.2f * 0.665f, (0.665f * 0.665f) + 1f - 0.665f);
        Assert.All(result.Pixels, p => AssertClose(expected, p, HalfStep));
    }

    [Fact]
    public void PingPong_OffTheImage_IsPointEightNewOnly()
    {
        var newImage = RgbaImage.Filled(4, 4, new Vector4(0.25f, 0.25f, 0.25f, 0.25f));
        var oldImage = RgbaImage.Filled(4, 4, new Vector4(0.5f, 0f, 0f, 0.5f));

        // Half the width to the right: columns 2 and 3 read past u = 1.
        var result = CpuReference.PingPongStep(newImage, oldImage, new Vector2(0.5f, 0f));

        var onEdge = new Vector4(0.665f * 0.665f, 0.2f * 0.665f, 0.2f * 0.665f, (0.665f * 0.665f) + 1f - 0.665f);
        var offEdge = new Vector4(0.2f * 0.2f, 0.2f * 0.2f, 0.2f * 0.2f, (0.2f * 0.2f) + 1f - 0.2f);
        for (var y = 0; y < 4; y++)
        {
            AssertClose(onEdge, result[0, y], HalfStep);
            AssertClose(onEdge, result[1, y], HalfStep);
            AssertClose(offEdge, result[2, y], HalfStep);
            AssertClose(offEdge, result[3, y], HalfStep);
        }

        Assert.True(CpuReference.IsOffEdge(new Vector2(1.01f, 0.5f)));
        Assert.True(CpuReference.IsOffEdge(new Vector2(0.5f, -0.01f)));
        Assert.False(CpuReference.IsOffEdge(new Vector2(1f, 0f)));
    }

    [Fact]
    public void PingPong_ShiftMovesContentAgainstTheCamera_LeftAndDownForACameraMovingRightAndUp()
    {
        const int size = 8;
        var oldImage = RgbaImage.Filled(size, size, Vector4.Zero);
        oldImage[5, 2] = Vector4.One;
        var newImage = RgbaImage.Filled(size, size, Vector4.Zero);
        // e_graphics.js:1534-1535: camera moved +2 x (right) and +1 y (up) at zoom 1 on an 8-pixel target.
        var shift = CpuReference.AltShift(new Vector2(2f, 1f), 1f, new Vector2(size));
        AssertClose(new Vector2(2f / size, 1f / size), shift);

        var result = CpuReference.PingPongStep(newImage, oldImage, shift);

        var moved = CpuReference.Centroid(result, p => p.X > 0.5f);
        Assert.NotNull(moved);
        var expectedMove = CpuReference.ExpectedDisplacementTopDown(shift, new Vector2(size));
        AssertClose(new Vector2(-2f, 1f), expectedMove);                       // left 2 columns, down 1 row
        AssertClose(new Vector2(5f, 2f) + expectedMove, moved!.Value);
        AssertClose(new Vector4(0.93f * 0.93f, 0.93f * 0.93f, 0.93f * 0.93f, (0.93f * 0.93f) + 1f - 0.93f), result[3, 3], HalfStep);
    }

    // ---- shockwave (fx/shockwave.frag)

    [Fact]
    public void ShockwaveTexel_ScalesGreenAndBlueAboutAHalf_ByTheIntensity()
    {
        var tex = new Vector4(0.3f, 0.9f, 0.1f, 0.8f);

        AssertClose(new Vector4(0.3f, 0.7f, 0.3f, 0.8f), CpuReference.ShockwaveTexel(tex, 0.5f));
        AssertClose(new Vector4(0.3f, 0.5f, 0.5f, 0.8f), CpuReference.ShockwaveTexel(tex, 0f));
        AssertClose(tex, CpuReference.ShockwaveTexel(tex, 1f));
    }

    [Fact]
    public void ShockStandIn_IsUprightAndPremultiplied()
    {
        const int n = FitScenes.ShockTextureSize;
        var shock = RgbaImage.FromRgbaBytes(n, n, CpuReference.ShockStandIn(n));

        // b follows y (top higher), g follows x (right higher), inside the opaque disc.
        Assert.True(shock[n / 2, n / 2 - 4].Z > shock[n / 2, n / 2 + 3].Z);
        Assert.True(shock[n / 2 + 3, n / 2].Y > shock[n / 2 - 4, n / 2].Y);
        // The corner is outside the disc: transparent and, premultiplied, black.
        Assert.Equal(Vector4.Zero, shock[0, 0]);
        // The ring is alpha 0.5 with colour already multiplied by it (every channel at most the alpha).
        var ring = shock[n / 2, 1];
        Assert.Equal(128f / 255f, ring.W, Eps);
        Assert.True(ring.X <= ring.W && ring.Y <= ring.W && ring.Z <= ring.W);
    }

    // ---- camera (e_graphics.js:1335-1355)

    [Fact]
    public void OrthoCameraMatrix_IsGlMatrixOrthoNearZeroFarOne_WithTheCameraTranslation()
    {
        var m = CpuReference.OrthoCameraMatrix(656f, 656f, new Vector2(100f, -50f));

        Assert.Equal(-2f, m[10], Eps); // clip z = −2z − 1
        Assert.Equal(-1f, m[14], Eps);

        // The camera's top-left corner lands on the top-left pixel corner; levelGeometry.vert's z = −depth gives
        // window depth = depth.
        var topLeft = CpuReference.ToWindow(m, 100f - 656f, -50f + 656f, -0.25f, 1312, 1312);
        Assert.Equal(0f, topLeft.X, 1e-3f);
        Assert.Equal(0f, topLeft.Y, 1e-3f);
        Assert.Equal(0.25f, topLeft.Z, Eps);
        var bottomRight = CpuReference.ToWindow(m, 100f + 656f, -50f - 656f, -0.75f, 1312, 1312);
        Assert.Equal(1312f, bottomRight.X, 1e-3f);
        Assert.Equal(1312f, bottomRight.Y, 1e-3f);
        Assert.Equal(0.75f, bottomRight.Z, Eps);
    }

    // ---- compare (±1/255)

    [Fact]
    public void Compare_PassesWithinOneStep_FailsBeyond_AndSkipsDontCarePixels()
    {
        var expected = RgbaImage.Filled(2, 2, new Vector4(100f, 100f, 100f, 255f) / 255f);

        var same = CpuReference.Compare(expected, RgbaImage.Filled(2, 2, expected.Pixels[0]));
        Assert.True(same.Pass);
        Assert.Equal(0f, same.MaxError);

        var oneStep = RgbaImage.Filled(2, 2, expected.Pixels[0]);
        oneStep.Pixels[3] = new Vector4(101f, 99f, 100f, 254f) / 255f;
        var withinOne = CpuReference.Compare(expected, oneStep);
        Assert.True(withinOne.Pass);
        Assert.Equal(CpuReference.Tolerance, withinOne.MaxError, 1e-5f);

        var twoSteps = RgbaImage.Filled(2, 2, expected.Pixels[0]);
        twoSteps.Pixels[2] = new Vector4(100f, 102f, 100f, 255f) / 255f;
        var beyond = CpuReference.Compare(expected, twoSteps);
        Assert.False(beyond.Pass);
        Assert.Equal(2f / 255f, beyond.MaxError, 1e-5f);
        Assert.Equal(2, beyond.WorstIndex);

        var care = new[] { true, true, false, true };
        var skipped = CpuReference.Compare(expected, twoSteps, care);
        Assert.True(skipped.Pass);
        Assert.Equal(1, skipped.Skipped);
        Assert.Equal(3, skipped.Compared);

        Assert.False(CpuReference.Compare(expected, RgbaImage.Filled(2, 1, expected.Pixels[0])).Pass);
    }

    [Fact]
    public void Compare_CountsMismatchedPixels_AndLeavesDontCarePixelsOut()
    {
        var expected = RgbaImage.Filled(2, 2, new Vector4(100f, 100f, 100f, 255f) / 255f);
        var actual = RgbaImage.Filled(2, 2, expected.Pixels[0]);
        actual.Pixels[0] = new Vector4(102f, 100f, 100f, 255f) / 255f; // 2 steps: mismatched
        actual.Pixels[1] = new Vector4(101f, 99f, 100f, 254f) / 255f;  // 1 step: within tolerance
        actual.Pixels[2] = new Vector4(100f, 100f, 100f, 250f) / 255f; // 5 steps in alpha: mismatched unless don't-care
        var care = new[] { true, true, false, true };

        var all = CpuReference.Compare(expected, actual);
        Assert.Equal(2, all.Mismatched);
        Assert.Equal(4, all.Compared);
        Assert.Equal(new[] { true, false, true, false }, CpuReference.MismatchMask(expected, actual, null));

        var cared = CpuReference.Compare(expected, actual, care);
        Assert.Equal(1, cared.Mismatched);
        Assert.Equal(3, cared.Compared);
        Assert.Equal(1, cared.Skipped);
        Assert.False(cared.Pass);
        Assert.Equal(new[] { true, false, false, false }, CpuReference.MismatchMask(expected, actual, care));

        Assert.Equal(0, CpuReference.Compare(expected, RgbaImage.Filled(2, 2, expected.Pixels[0])).Mismatched);
    }

    // ---- PNG (--dump-diff)

    [Fact]
    public void Crc32_MatchesTheStandardCheckValue()
    {
        // CRC-32/ISO-HDLC check value of "123456789".
        Assert.Equal(0xCBF43926u, PngWriter.Crc32(System.Text.Encoding.ASCII.GetBytes("123456789")));
    }

    [Fact]
    public void Png_HasSignatureIhdrIdatIend_AndTheIdatInflatesToFilterZeroScanlinesOfTheInput()
    {
        const int w = 3;
        const int h = 2;
        var bytes = new byte[w * h * 4];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 37) + 11);
        }

        var png = PngWriter.Encode(RgbaImage.FromRgbaBytes(w, h, bytes));

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);

        // Walk the chunks, checking every CRC (over type + data).
        var chunks = new List<(string Type, byte[] Data)>();
        var o = 8;
        while (o < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(o, 4));
            var type = System.Text.Encoding.ASCII.GetString(png, o + 4, 4);
            var data = png.AsSpan(o + 8, length).ToArray();
            var crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(o + 8 + length, 4));
            Assert.Equal(PngWriter.Crc32(png.AsSpan(o + 4, 4 + length)), crc);
            chunks.Add((type, data));
            o += 12 + length;
        }

        Assert.Equal(png.Length, o);
        Assert.Equal(new[] { "IHDR", "IDAT", "IEND" }, chunks.Select(c => c.Type).ToArray());

        var ihdr = chunks[0].Data;
        Assert.Equal(13, ihdr.Length);
        Assert.Equal((uint)w, BinaryPrimitives.ReadUInt32BigEndian(ihdr.AsSpan(0, 4)));
        Assert.Equal((uint)h, BinaryPrimitives.ReadUInt32BigEndian(ihdr.AsSpan(4, 4)));
        Assert.Equal(new byte[] { 8, 6, 0, 0, 0 }, ihdr[8..]); // 8-bit, RGBA, deflate, filter 0, no interlace

        // The file ends with the empty IEND chunk and its fixed CRC AE 42 60 82.
        Assert.Equal(new byte[] { 0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82 }, png[^12..]);

        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        var raw = inflated.ToArray();
        Assert.Equal(h * (1 + (w * 4)), raw.Length);
        for (var y = 0; y < h; y++)
        {
            var row = y * (1 + (w * 4));
            Assert.Equal((byte)0, raw[row]);
            Assert.Equal(bytes.AsSpan(y * w * 4, w * 4).ToArray(), raw.AsSpan(row + 1, w * 4).ToArray());
        }
    }

    // ---- command line

    [Fact]
    public void Arguments_MapGlAndVulkan_AndRejectAnythingElse()
    {
        Assert.True(FitArguments.TryParse(new[] { "--backend", "gl" }, out var gl, out var noDir, out _));
        Assert.Equal(GraphicsApi.OpenGL, gl);
        Assert.Null(noDir);
        Assert.True(FitArguments.TryParse(new[] { "--backend", "vulkan" }, out var vulkan, out _, out _));
        Assert.Equal(GraphicsApi.Vulkan, vulkan);

        Assert.False(FitArguments.TryParse(Array.Empty<string>(), out _, out _, out _));
        Assert.False(FitArguments.TryParse(new[] { "--backend", "d3d" }, out _, out _, out var error));
        Assert.Contains("d3d", error);
        Assert.False(FitArguments.TryParse(new[] { "--backend" }, out _, out _, out _));
        Assert.False(FitArguments.TryParse(new[] { "--backend", "gl", "--extra" }, out _, out _, out _));
    }

    [Fact]
    public void Arguments_AcceptDumpDiffInEitherOrder_AndRejectItWithoutADirectory()
    {
        Assert.True(FitArguments.TryParse(new[] { "--backend", "gl", "--dump-diff", "out/diffs" }, out var gl, out var dir1, out _));
        Assert.Equal(GraphicsApi.OpenGL, gl);
        Assert.Equal("out/diffs", dir1);
        Assert.True(FitArguments.TryParse(new[] { "--dump-diff", "d", "--backend", "vulkan" }, out var vulkan, out var dir2, out _));
        Assert.Equal(GraphicsApi.Vulkan, vulkan);
        Assert.Equal("d", dir2);

        Assert.False(FitArguments.TryParse(new[] { "--backend", "gl", "--dump-diff" }, out _, out _, out var missing));
        Assert.Contains("--dump-diff", missing);
        Assert.False(FitArguments.TryParse(new[] { "--dump-diff", "--backend", "gl" }, out _, out _, out _));
        Assert.False(FitArguments.TryParse(new[] { "--dump-diff", "d" }, out _, out _, out _)); // no backend
        Assert.False(FitArguments.TryParse(new[] { "--backend", "gl", "--dump-diff", "a", "--dump-diff", "b" }, out _, out _, out _));
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static WorldTriangle CoveringTriangle(Vector4 colour, float depth) => new(
        new WorldVertex(-100f, -100f, colour),
        new WorldVertex(100f, -100f, colour),
        new WorldVertex(0.3f, 100f, colour),
        depth);

    private static void AssertClose(Vector4 expected, Vector4 actual, float tolerance = 1e-5f)
    {
        var d = Vector4.Abs(expected - actual);
        Assert.True(d.X <= tolerance && d.Y <= tolerance && d.Z <= tolerance && d.W <= tolerance,
                    $"expected {expected}, got {actual}");
    }

    private static void AssertClose(Vector2 expected, Vector2 actual, float tolerance = 1e-5f)
    {
        var d = Vector2.Abs(expected - actual);
        Assert.True(d.X <= tolerance && d.Y <= tolerance, $"expected {expected}, got {actual}");
    }
}
