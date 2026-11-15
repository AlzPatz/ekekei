namespace EkEkEi.Geometry;

/// <summary>
/// The legacy 2d vector (legacy/altplayground.xyz/js/engine/useful.js:6-71). A mutable class of doubles, like the JS
/// object-style vec2: callers share and overwrite instances the way the JS does. add/subtract write the out value
/// (they do not accumulate into it), and normalize of a zero-length vector logs and leaves it unchanged.
/// </summary>
public sealed class Vec2d
{
    public double X;
    public double Y;

    public Vec2d()
    {
    }

    public Vec2d(double x, double y)
    {
        X = x;
        Y = y;
    }

    // useful.js:11-14
    public void AddSelf(Vec2d v)
    {
        X += v.X;
        Y += v.Y;
    }

    // useful.js:16-19
    public void Add(Vec2d v, Vec2d output)
    {
        output.X = X + v.X;
        output.Y = Y + v.Y;
    }

    // useful.js:21-24
    public void SubtractSelf(Vec2d v)
    {
        X -= v.X;
        Y -= v.Y;
    }

    // useful.js:26-29
    public void Subtract(Vec2d v, Vec2d output)
    {
        output.X = X - v.X;
        output.Y = Y - v.Y;
    }

    // useful.js:31-34
    public void ScaleSelf(double s)
    {
        X *= s;
        Y *= s;
    }

    // useful.js:36-39
    public void Scale(double s, Vec2d output)
    {
        output.X = X * s;
        output.Y = Y * s;
    }

    // useful.js:52-54
    public double Length() => Math.Sqrt((X * X) + (Y * Y));

    // useful.js:56-58
    public double LengthSquared() => (X * X) + (Y * Y);

    // useful.js:60-67
    public void Normalize()
    {
        if (Length() == 0.0)
        {
            System.Diagnostics.Debug.WriteLine("Normalised a zero vector");
            return;
        }

        var iLen = 1 / Length();
        X *= iLen;
        Y *= iLen;
    }

    // useful.js:69-71
    public double Dot(Vec2d v) => (X * v.X) + (Y * v.Y);

    public override string ToString() => $"({X}, {Y})";
}
