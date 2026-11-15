using EkEkEi.Geometry;

namespace EkEkEi.Tests;

/// <summary>The useful.js vec2 behaviours the port keeps.</summary>
public class Vec2dTests
{
    [Fact]
    public void Normalize_ZeroVector_StaysZero()
    {
        var v = new Vec2d(0.0, 0.0);
        v.Normalize();

        Assert.Equal(0.0, v.X);
        Assert.Equal(0.0, v.Y);
        Assert.False(double.IsNaN(v.X) || double.IsNaN(v.Y));
    }

    [Fact]
    public void Normalize_NonZero_IsUnitLength()
    {
        var v = new Vec2d(3.0, 4.0);
        v.Normalize();

        Assert.Equal(0.6, v.X, 1e-12);
        Assert.Equal(0.8, v.Y, 1e-12);
    }

    [Fact]
    public void AddAndSubtract_WriteOutWithoutAccumulating()
    {
        var a = new Vec2d(1.0, 2.0);
        var b = new Vec2d(10.0, 20.0);

        var sum = new Vec2d(100.0, 100.0);
        a.Add(b, sum);
        Assert.Equal(11.0, sum.X);
        Assert.Equal(22.0, sum.Y);

        var diff = new Vec2d(100.0, 100.0);
        b.Subtract(a, diff);
        Assert.Equal(9.0, diff.X);
        Assert.Equal(18.0, diff.Y);
    }
}
