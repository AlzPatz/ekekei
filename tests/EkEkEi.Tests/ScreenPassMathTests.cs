using EkEkEi.Graphics;
using Rgba = EkEkEi.Graphics.ScreenPassMath.Rgba;

namespace EkEkEi.Tests;

/// <summary>
/// <see cref="ScreenPassMath"/>, the CPU twin of passes 5-7 (ALT feedback, warp view section, post-process), against
/// <c>legacy/altplayground.xyz/fx/levelBlend.frag</c>, <c>warpEffect.frag</c>, <c>postProcess.frag</c> and
/// spikes/YakFit/FIT.md rows 5-7 and items 3-5. No GPU.
/// </summary>
public class ScreenPassMathTests
{
    // Pure double arithmetic on short expressions: equal to well within 1e-12.
    private const int Places = 12;

    [Fact]
    public void Constants_AreTheOriginals()
    {
        Assert.Equal(0.6, ScreenPassMath.Blur);              // e_graphics.js:232
        Assert.Equal(0.02, ScreenPassMath.WarpFactor);       // e_graphics.js:233
        Assert.Equal(1312, ScreenPassMath.AltSize);          // e_graphics.js:81, :375
        Assert.Equal(800, ScreenPassMath.OffsSize);          // e_graphics.js:369
        Assert.Equal(256.0 / 1312.0, ScreenPassMath.ViewBorderUv); // e_graphics.js:1065
        Assert.Equal(0.608, ScreenPassMath.OpaqueScreenAlpha);
    }

    [Fact]
    public void Fold_IsTheWebGlBlendOverOpaqueBlack_AfterClamping()
    {
        AssertRgba(new Rgba(0.4, 0.4, 0.4, 0.84), ScreenPassMath.Fold(new Rgba(0.5, 0.5, 0.5, 0.8)));
        // Clamped first: rgb·a with a = 1, a² + 1 − a = 1.
        AssertRgba(new Rgba(1.0, 0.0, 0.5, 1.0), ScreenPassMath.Fold(new Rgba(2.0, -1.0, 0.5, 1.5)));
        AssertRgba(new Rgba(0.0, 0.0, 0.0, 1.0), ScreenPassMath.Fold(new Rgba(0.7, 0.7, 0.7, 0.0)));
    }

    [Fact]
    public void AltBlend_FirstFrame_PrevIsZeros_GivesTheFoldOf08Level()
    {
        // Q17: ALT_prev is zeros on the first frame, so c = 0.8·LEVEL; LEVEL is opaque, so a = 0.8 and the fold
        // gives rgb·0.64, a = 0.64 + 0.2 (FIT.md row 5).
        var level = new Rgba(0.5, 0.25, 1.0, 1.0);
        var alt = ScreenPassMath.AltBlend(level, default, offEdge: false);

        AssertRgba(new Rgba(0.5 * 0.64, 0.25 * 0.64, 0.64, 0.84), alt);
    }

    [Fact]
    public void AltBlend_IsClampOf08LevelPlus093Prev_ThenFolded()
    {
        var level = new Rgba(0.1, 0.2, 0.3, 1.0);
        var prev = new Rgba(0.2, 0.4, 0.9, 1.0);

        // 0.8·level + 0.93·prev = (0.266, 0.532, 1.077 → 1, 1.73 → 1); a = 1, so the fold leaves rgb.
        AssertRgba(new Rgba(0.266, 0.532, 1.0, 1.0), ScreenPassMath.AltBlend(level, prev, offEdge: false));
    }

    [Fact]
    public void AltBlend_ConstantLevel_SaturatesTowardOne()
    {
        // Saturating feedback: the steady state is 0.8/(1 − 0.93) ≈ 11.4× the input, so a constant g = 0.2 reaches 1.
        var level = new Rgba(0.2, 0.2, 0.2, 1.0);
        var alt = default(Rgba);
        var previousG = -1.0;
        for (var frame = 0; frame < 60; frame++)
        {
            alt = ScreenPassMath.AltBlend(level, alt, offEdge: false);
            Assert.True(alt.G >= previousG, $"frame {frame}: g fell from {previousG} to {alt.G}");
            previousG = alt.G;
        }

        AssertRgba(new Rgba(1.0, 1.0, 1.0, 1.0), alt);
    }

    [Fact]
    public void AltBlend_SmallConstantLevel_ConvergesTo08Over007OfIt()
    {
        // Below saturation the fixed point is 0.8·g / 0.07 (alpha saturates to 1 on the second frame).
        var level = new Rgba(0.005, 0.005, 0.005, 1.0);
        var alt = default(Rgba);
        for (var frame = 0; frame < 400; frame++)
        {
            alt = ScreenPassMath.AltBlend(level, alt, offEdge: false);
        }

        Assert.Equal(1.0, alt.A, Places);
        // 0.93^400 ≈ 2.5e-13 of the start remains.
        Assert.Equal(0.8 * 0.005 / 0.07, alt.G, 9);
    }

    [Fact]
    public void OffEdge_IsAnyAxisOutsideZeroToOne_OnTheUnclampedCoord()
    {
        Assert.False(ScreenPassMath.IsOffEdge(0.0, 0.0));
        Assert.False(ScreenPassMath.IsOffEdge(1.0, 1.0));
        Assert.False(ScreenPassMath.IsOffEdge(0.5, 0.5));
        Assert.True(ScreenPassMath.IsOffEdge(-1e-9, 0.5));
        Assert.True(ScreenPassMath.IsOffEdge(1.0 + 1e-9, 0.5));
        Assert.True(ScreenPassMath.IsOffEdge(0.5, -1e-9));
        Assert.True(ScreenPassMath.IsOffEdge(0.5, 1.0 + 1e-9));
    }

    [Fact]
    public void OffEdge_GivesOnly08Level_WhateverPrevHolds()
    {
        var level = new Rgba(0.5, 0.5, 0.5, 1.0);
        var prev = new Rgba(1.0, 1.0, 1.0, 1.0);

        var off = ScreenPassMath.AltBlend(level, prev, offEdge: true);
        var on = ScreenPassMath.AltBlend(level, prev, offEdge: false);

        AssertRgba(ScreenPassMath.Fold(new Rgba(0.4, 0.4, 0.4, 0.8)), off);
        AssertRgba(new Rgba(1.0, 1.0, 1.0, 1.0), on);
    }

    [Fact]
    public void OffEdge_ShiftedPastTheEdge_ByAltShift()
    {
        // A pixel at the right edge, camera moved right by 8: the GL shift +8/1312 takes the coord past u = 1.
        var (sx, sy) = ScreenPassMath.AltShift(23.0, 15.0, 15.0, 15.0);
        var t = (U: 1.0 - (0.5 / 1312.0), V: 0.5);

        Assert.True(ScreenPassMath.IsOffEdge(t.U + sx, t.V - sy));
        Assert.False(ScreenPassMath.IsOffEdge(0.5 + sx, t.V - sy));
    }

    [Theory]
    [InlineData(-0.25, 0.25)]
    [InlineData(1.25, 0.75)]
    [InlineData(2.5, 0.5)]
    [InlineData(0.3, 0.3)]
    [InlineData(1.0, 1.0)]
    [InlineData(2.0, 0.0)]
    [InlineData(-1.0, 1.0)]
    [InlineData(3.75, 0.25)]
    public void MirrorRepeat_IsGlMirroredRepeat(double u, double expected)
    {
        Assert.Equal(expected, ScreenPassMath.MirrorRepeat(u), Places);
    }

    [Fact]
    public void ClampToEdge_KeepsTheOuterTexelCentres()
    {
        Assert.Equal(0.5 / 800.0, ScreenPassMath.ClampToEdge(-0.3, 800), Places);
        Assert.Equal(1.0 - (0.5 / 800.0), ScreenPassMath.ClampToEdge(1.7, 800), Places);
        Assert.Equal(0.5, ScreenPassMath.ClampToEdge(0.5, 800), Places);
        Assert.Equal(0.5 / 1312.0, ScreenPassMath.ClampToEdge(0.0, 1312), Places);
    }

    [Fact]
    public void BlurTaps_AreEightNeighbours_WithNoCentreTap()
    {
        var taps = ScreenPassMath.BlurTapOffsets;

        Assert.Equal(8, taps.Length);
        Assert.Equal(8, taps.Distinct().Count());
        Assert.DoesNotContain((0, 0), taps);
        Assert.All(taps, o => Assert.True(Math.Abs(o.X) <= 1 && Math.Abs(o.Y) <= 1));
        // postProcess.frag:50-57 in its order: +x, −x, +y, −y, then the diagonals.
        Assert.Equal(new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }, taps);
        // Symmetric in y, so the GL and top-down tap sets are the same.
        Assert.Equal(taps.OrderBy(o => o).ToArray(), taps.Select(o => (o.X, -o.Y)).OrderBy(o => o).ToArray());
    }

    [Fact]
    public void BlurTaps_AreClampedToTheOffsEdge()
    {
        const double lo = 0.5 / 800.0;
        const double hi = 1.0 - (0.5 / 800.0);

        Assert.Equal((lo, lo), ScreenPassMath.BlurTapUv(lo, lo, (-1, -1)));
        Assert.Equal((hi, hi), ScreenPassMath.BlurTapUv(hi, hi, (1, 1)));
        Assert.Equal((lo, hi), ScreenPassMath.BlurTapUv(lo, hi, (-1, 1)));
        var (u, v) = ScreenPassMath.BlurTapUv(0.5, 0.5, (1, -1));
        Assert.Equal(0.5 + (1.0 / 800.0), u, Places);
        Assert.Equal(0.5 - (1.0 / 800.0), v, Places);
        foreach (var o in ScreenPassMath.BlurTapOffsets)
        {
            var (tu, tv) = ScreenPassMath.BlurTapUv(lo, hi, o);
            Assert.InRange(tu, lo, hi);
            Assert.InRange(tv, lo, hi);
        }
    }

    [Fact]
    public void PostProcess_OpaqueOffs_BlackNoise_IsRgbTimes0608Times08Times036_AndOpaque()
    {
        var avg = new Rgba(0.5, 0.25, 1.0, 1.0);

        var c = ScreenPassMath.PostProcess(avg, noise: 0.0);
        var screen = ScreenPassMath.Screen(c);

        Assert.Equal(0.608, c.A, Places);
        Assert.Equal(ScreenPassMath.OpaqueScreenAlpha, c.A, Places);
        AssertRgba(new Rgba(0.608 * 0.8 * 0.36 * 0.5, 0.608 * 0.8 * 0.36 * 0.25, 0.608 * 0.8 * 0.36 * 1.0, 1.0), screen);
    }

    [Fact]
    public void PostProcess_WithNoise_IsTheTicketsScreenModel()
    {
        // screen = 0.608 · 0.8 · (0.36·avg8(OFFS) + 0.4·noise), alpha written 1.
        var avg = new Rgba(0.3, 0.6, 0.9, 1.0);
        const double n = 0.5;

        var screen = ScreenPassMath.Screen(ScreenPassMath.PostProcess(avg, n));

        AssertRgba(
            new Rgba(
                0.608 * 0.8 * ((0.36 * 0.3) + (0.4 * n)),
                0.608 * 0.8 * ((0.36 * 0.6) + (0.4 * n)),
                0.608 * 0.8 * ((0.36 * 0.9) + (0.4 * n)),
                1.0),
            screen);
    }

    [Fact]
    public void AltShift_IsCameraDeltaOver1312_GlBottomUp()
    {
        // Holding D 60 frames: camera (15, 15) → (255, 15).
        var (sx, sy) = ScreenPassMath.AltShift(255.0, 15.0, 15.0, 15.0);
        Assert.Equal(240.0 / 1312.0, sx, Places);
        Assert.Equal(0.0, sy, Places);

        // FIT.md Case 3: the camera moves (+8, +4), the GL shift is (+8, +4)/1312; top-down it is (+8, −4)/1312, so a
        // pixel at t reads the old frame at t + (8, −4)/1312: content moves left and down (−8, +4) px.
        var (cx, cy) = ScreenPassMath.AltShift(23.0, 19.0, 15.0, 15.0);
        Assert.Equal(8.0 / 1312.0, cx, Places);
        Assert.Equal(4.0 / 1312.0, cy, Places);
        var topDown = (X: cx, Y: -cy);
        Assert.True(topDown.X > 0 && topDown.Y < 0);
        Assert.Equal(-8.0, -topDown.X * 1312.0, Places);
        Assert.Equal(4.0, -topDown.Y * 1312.0, Places);

        // zoom scales it.
        Assert.Equal(16.0 / 1312.0, ScreenPassMath.AltShift(23.0, 15.0, 15.0, 15.0, zoom: 2.0).X, Places);
    }

    [Fact]
    public void ViewUv_SpansTheViewWindow_AndWarpShiftIsCentredOnHalf()
    {
        Assert.Equal(256.0 / 1312.0, ScreenPassMath.ViewUv(0.0), Places);
        Assert.Equal(1056.0 / 1312.0, ScreenPassMath.ViewUv(1.0), Places);
        Assert.Equal(0.5, ScreenPassMath.ViewUv(0.5), Places);

        Assert.Equal((0.0, 0.0), ScreenPassMath.WarpShift(0.5, 0.5));
        var (wx, wy) = ScreenPassMath.WarpShift(1.0, 0.0);
        Assert.Equal(0.02, wx, Places);
        Assert.Equal(-0.02, wy, Places);
    }

    private static void AssertRgba(Rgba expected, Rgba actual)
    {
        Assert.Equal(expected.R, actual.R, Places);
        Assert.Equal(expected.G, actual.G, Places);
        Assert.Equal(expected.B, actual.B, Places);
        Assert.Equal(expected.A, actual.A, Places);
    }
}
