using System.Numerics;
using EkEkEi.Engine;

namespace EkEkEi.Tests;

/// <summary>The square 800×800 picture in a resizable window: sharp-bilinear prescale N, centred viewport, bars.</summary>
public class WindowLayoutTests
{
    [Fact]
    public void Fit800x800_IsTheWholeWindow_N1()
    {
        var l = WindowLayout.Fit(800, 800);

        Assert.Equal(new WindowLayout(800, 800, 0, 0, 800, 800, 1), l);
        Assert.Equal((800, 800), (l.IntermediateWidth, l.IntermediateHeight));
    }

    [Fact]
    public void Fit1920x1080_IsACentredSquare_WithBarsOnX()
    {
        var l = WindowLayout.Fit(1920, 1080);

        // scale = min(1920/800, 1080/800) = 1.35: a 1080 square, bars of 420 left and right, prescale floor(1.35) = 1.
        Assert.Equal(new WindowLayout(1920, 1080, 420, 0, 1080, 1080, 1), l);
    }

    [Fact]
    public void FitTallWindow_HasBarsOnY()
    {
        var l = WindowLayout.Fit(800, 1000);

        Assert.Equal(new WindowLayout(800, 1000, 0, 100, 800, 800, 1), l);
    }

    [Fact]
    public void Fit1600x1700_PrescalesBy2()
    {
        var l = WindowLayout.Fit(1600, 1700);

        Assert.Equal(new WindowLayout(1600, 1700, 0, 50, 1600, 1600, 2), l);
        Assert.Equal((1600, 1600), (l.IntermediateWidth, l.IntermediateHeight));
    }

    [Fact]
    public void FitMinimumWindow_400x400_HalvesThePicture_N1()
    {
        Assert.Equal(400, WindowLayout.MinWindowWidth);
        Assert.Equal(400, WindowLayout.MinWindowHeight);

        var l = WindowLayout.Fit(WindowLayout.MinWindowWidth, WindowLayout.MinWindowHeight);

        Assert.Equal(new WindowLayout(400, 400, 0, 0, 400, 400, 1), l);
    }

    [Fact]
    public void WindowToGame_MapsThroughTheLetterbox()
    {
        var l = WindowLayout.Fit(1920, 1080);

        Assert.Equal((new Vector2(0f, 0f), true), l.WindowToGame(new Vector2(420f, 0f)));
        Assert.Equal((new Vector2(400f, 400f), true), l.WindowToGame(new Vector2(960f, 540f)));
        Assert.False(l.WindowToGame(new Vector2(419f, 500f)).Inside);
        Assert.False(l.WindowToGame(new Vector2(1500f, 500f)).Inside);
    }

    [Theory]
    [InlineData(1920, 1080, 1)]
    [InlineData(3840, 2160, 2)]
    [InlineData(1700, 1700, 2)]
    [InlineData(800, 600, 1)]
    public void DefaultScale_IsTheLargestWholeMultipleThatFits(int w, int h, int expected)
    {
        Assert.Equal(expected, WindowLayout.DefaultScale(w, h));
    }
}
