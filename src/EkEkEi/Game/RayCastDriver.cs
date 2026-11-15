using System.Diagnostics;
using EkEkEi.Geometry;

namespace EkEkEi.Game;

/// <summary>
/// The line-of-sight scan, ported line by line from <c>legacy/altplayground.xyz/js/game/rayCastDriver.js</c>.
/// A fan of rays from the player (angle 0 = +y, clockwise, unit = (sin a, cos a)) is cast against the tree's found
/// polys; edge runs and blank arcs become line-of-sight triangles, and edge runs also become edgePolys. As in the JS,
/// every array is a Float32Array/Int32Array, so values are stored as <c>float</c>/<c>int</c> while all maths is done
/// in <c>double</c> in the JS operation order. The JS globals <c>map</c> and <c>geo</c> are passed to the constructor.
/// </summary>
public sealed class RayCastDriver
{
    private readonly LevelMap _map;
    private readonly Geo _geo;

    // rayCastDriver.js:1-62
    public const int NumRefineSteps = 4;
    public const double EdgeRefineFactor = 0.99;
    public const double TwoPi = 2.0 * Math.PI;

    public const int MaxDivisions = 360;
    public const int ABuffer = 24;
    public const int ASize = MaxDivisions + ABuffer;

    // Skew refinement (only read by refineEdgePolys, which is skipped: see Q5 in ScanArea).
    public const double MaxDelta = 4.0;
    public const double MaxDeltaSq = MaxDelta * MaxDelta;

    public readonly float[] LineOfSightTriangles_v0_x = new float[ASize];
    public readonly float[] LineOfSightTriangles_v0_y = new float[ASize];
    public readonly float[] LineOfSightTriangles_v1_x = new float[ASize];
    public readonly float[] LineOfSightTriangles_v1_y = new float[ASize];
    public readonly float[] LineOfSightTriangles_v2_x = new float[ASize];
    public readonly float[] LineOfSightTriangles_v2_y = new float[ASize];
    public int NumLineOfSightTriangles;

    public bool EdgePolysSkewed = true; // Although set on each ScanArea call
    public readonly float[] EdgePolys_p0_x = new float[ASize];
    public readonly float[] EdgePolys_p0_y = new float[ASize];
    public readonly float[] EdgePolys_p1_x = new float[ASize];
    public readonly float[] EdgePolys_p1_y = new float[ASize];
    public readonly float[] EdgePolys_n0_x = new float[ASize];
    public readonly float[] EdgePolys_n0_y = new float[ASize];
    public readonly float[] EdgePolys_n1_x = new float[ASize];
    public readonly float[] EdgePolys_n1_y = new float[ASize];
    public readonly float[] EdgePolys_f_x = new float[ASize];
    public readonly float[] EdgePolys_f_y = new float[ASize];
    public readonly float[] EdgePolys_f0 = new float[ASize];
    public readonly float[] EdgePolys_f1 = new float[ASize];
    public readonly int[] EdgePolys_pIndex = new int[ASize];
    public readonly int[] EdgePolys_vIndex = new int[ASize];
    public int NumEdgePolys;

    public readonly float[] StitchPoints_x = new float[ASize];
    public readonly float[] StitchPoints_y = new float[ASize];
    public int NumStitchPoints;

    public readonly float[] BlankArchPoints_x = new float[ASize];
    public readonly float[] BlankArchPoints_y = new float[ASize];
    public int NumBlankArchPoints;

    // Working state (rayCastDriver.js:3-12, :56-61 and the fields scanArea creates).
    private readonly Vec2d _unit = new(0.0, 0.0);
    private Vec2d _innerUnit = new(0.0, 0.0);
    private Vec2d _refineUnit = new(0.0, 0.0);
    private Vec2d _pos = new(0.0, 0.0);
    private readonly RayCastResult _result = new();
    private readonly RayCastResult _innerResult = new();
    private readonly RayCastResult _refineResult = new();
    private readonly RayCastResult _tResult = new();
    private int _numDivs;
    private double _scanDelta;
    private bool _complete;
    private double _angle;
    private bool _hit;
    private int _num;
    private IReadOnlyList<int> _polys = [];
    private double _radius;
    private double _innerAngle;
    private bool _cont;
    private bool _endhit;
    private double _angle0;
    private double _angle1;
    private double _angleM;
    private bool _tHitNewBlank;
    private Vec2d _tUnit = new(0.0, 0.0);
    private readonly Vec2d _eNormA = new();
    private readonly Vec2d _eNormB = new();

    public RayCastDriver(LevelMap map, Geo geo)
    {
        _map = map;
        _geo = geo;
    }

    /// <summary>The clamped division count of the last scan (<c>this.numDivs</c>); the JS never reads it after the clamp.</summary>
    public int NumDivs => _numDivs;

    /// <summary>The angle step of the last scan, from the unclamped division count (<c>this.scanDelta</c>).</summary>
    public double ScanDelta => _scanDelta;

    // rayCastDriver.js:64-103
    public void ScanArea(Vec2d pos, double radius, int numDivisions, bool edgeSkewed)
    {
        EdgePolysSkewed = edgeSkewed;
        _pos = pos;
        _complete = false;
        _angle = 0.0;
        _hit = false;
        _num = _map.Tree.NumFoundPolys;
        _polys = _map.Tree.FoundPolys;
        _radius = radius;
        _numDivs = numDivisions;
        NumLineOfSightTriangles = 0;
        NumEdgePolys = 0;
        NumStitchPoints = 0;
        if (_numDivs > MaxDivisions)
        {
            _numDivs = MaxDivisions;
        }

        // As written: the unclamped num_divisions, not numDivs.
        _scanDelta = TwoPi * (1.0 / numDivisions);

        while (!_complete)
        {
            if (_angle >= TwoPi)
            {
                _angle = TwoPi;
                _complete = true;
            }

            _unit.X = Math.Sin(_angle);
            _unit.Y = Math.Cos(_angle);
            _hit = _geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _unit, _num, _polys, _result, _radius);
            if (!_complete)
            {
                if (_hit)
                {
                    ScanToEndOfPolyEdge(_result);
                }
                else
                {
                    ScanToEndOfBlank(_result);
                }
            }
        }

        StitchTogetherLineOfSightPolygons();
        // Q5: refineEdgePolys (rayCastDriver.js:378-459) is skipped; it returns at once because draw_walls is false
        // (ek_core.js:4), and its bodiless if at :438 guards the next line.
    }

    // rayCastDriver.js:105-151
    private void ScanToEndOfPolyEdge(RayCastResult result)
    {
        _innerAngle = _angle;
        _cont = false;
        _endhit = false;
        while (!_cont)
        {
            _innerAngle += _scanDelta;
            if (_innerAngle >= TwoPi)
            {
                _innerAngle = TwoPi;
                _endhit = true;
            }

            _innerUnit = new Vec2d(Math.Sin(_innerAngle), Math.Cos(_innerAngle));
            if (_geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _innerUnit, _num, _polys, _innerResult, _radius))
            {
                if (result.PIndex == _innerResult.PIndex && result.VIndex == _innerResult.VIndex)
                {
                    if (_endhit)
                    {
                        // Have Hit Same Poly. It is also the end of the circular rotation
                        _cont = true;
                        _complete = true;
                        CreateLineOfSightPoly(result, _innerResult);
                    }
                    else
                    {
                        // Have Hit Same Poly. It is not the end of the circular rotation
                    }
                }
                else
                {
                    // Have Hit a Different Poly or Edge
                    _cont = true;
                    _angle = _innerAngle;
                    if (_endhit)
                    {
                        _complete = true;
                    }

                    RefineIntersection(result, _innerResult);
                    CreateLineOfSightPoly(result, _innerResult);
                }
            }
            else
            {
                // Have Hit a Blank Area
                _cont = true;
                _angle = _innerAngle;
                if (_endhit)
                {
                    _complete = true;
                }

                RefineIntersection(result, _innerResult);
                CreateLineOfSightPoly(result, _innerResult);
            }
        }
    }

    // rayCastDriver.js:153-187: overwrites rPolyB with the last point found on rPolyA's edge, and may pull angle back.
    private void RefineIntersection(RayCastResult rPolyA, RayCastResult rPolyB)
    {
        _angle1 = _angle;
        _angle0 = _angle1 - _scanDelta;
        // Grab an end point guaranteed to be on the edge of a shape
        _refineUnit = new Vec2d(Math.Sin(_angle0), Math.Cos(_angle0));
        if (!_geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _refineUnit, _num, _polys, rPolyB, _radius))
        {
            Debug.WriteLine("Should not get here");
        }

        for (var t = 0; t < NumRefineSteps; t++)
        {
            _angleM = 0.5 * (_angle0 + _angle1);
            _refineUnit = new Vec2d(Math.Sin(_angleM), Math.Cos(_angleM));
            if (_geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _refineUnit, _num, _polys, _refineResult, _radius))
            {
                if (_refineResult.PIndex == rPolyA.PIndex && _refineResult.VIndex == rPolyA.VIndex)
                {
                    // Hit on the rPolyA Edge
                    _angle0 = _angleM;
                    rPolyB.Distance = _refineResult.Distance;
                    rPolyB.Point.X = _refineResult.Point.X;
                    rPolyB.Point.Y = _refineResult.Point.Y;
                    rPolyB.Fraction = _refineResult.Fraction;
                    rPolyB.PIndex = _refineResult.PIndex;
                    rPolyB.VIndex = _refineResult.VIndex;
                }
                else
                {
                    // Hit on a different Edge (could be rPolyB, but now we don't care)
                    _angle1 = _angleM;
                    _angle = _angle1;
                }
            }
            else
            {
                // Hit blank
                _angle1 = _angleM;
                _angle = _angle1;
            }
        }
    }

    // rayCastDriver.js:189-256
    private void CreateLineOfSightPoly(RayCastResult rPolyA, RayCastResult rPolyB)
    {
        // The results are confirmed to be the two ends of a section of the same poly
        if (rPolyA.Fraction < rPolyB.Fraction)
        {
            CheckSnapStart(rPolyA);
            CheckSnapEnd(rPolyB);
        }
        else
        {
            CheckSnapStart(rPolyB);
            CheckSnapEnd(rPolyA);
        }

        LineOfSightTriangles_v0_x[NumLineOfSightTriangles] = (float)_pos.X;
        LineOfSightTriangles_v0_y[NumLineOfSightTriangles] = (float)_pos.Y;
        LineOfSightTriangles_v1_x[NumLineOfSightTriangles] = (float)rPolyA.Point.X;
        LineOfSightTriangles_v1_y[NumLineOfSightTriangles] = (float)rPolyA.Point.Y;
        LineOfSightTriangles_v2_x[NumLineOfSightTriangles] = (float)rPolyB.Point.X;
        LineOfSightTriangles_v2_y[NumLineOfSightTriangles] = (float)rPolyB.Point.Y;
        NumLineOfSightTriangles++;

        var faceNormal = _map.Polys[rPolyA.PIndex].EdgeNormals[rPolyA.VIndex];
        if (EdgePolysSkewed)
        {
            _eNormA.X = rPolyA.Point.X - _pos.X;
            _eNormA.Y = rPolyA.Point.Y - _pos.Y;
            _eNormA.Normalize();
            _eNormB.X = rPolyB.Point.X - _pos.X;
            _eNormB.Y = rPolyB.Point.Y - _pos.Y;
            _eNormB.Normalize();

            EdgePolys_p0_x[NumEdgePolys] = (float)rPolyA.Point.X;
            EdgePolys_p0_y[NumEdgePolys] = (float)rPolyA.Point.Y;
            EdgePolys_p1_x[NumEdgePolys] = (float)rPolyB.Point.X;
            EdgePolys_p1_y[NumEdgePolys] = (float)rPolyB.Point.Y;
            EdgePolys_n0_x[NumEdgePolys] = (float)_eNormA.X;
            EdgePolys_n0_y[NumEdgePolys] = (float)_eNormA.Y;
            EdgePolys_n1_x[NumEdgePolys] = (float)_eNormB.X;
            EdgePolys_n1_y[NumEdgePolys] = (float)_eNormB.Y;
            EdgePolys_f0[NumEdgePolys] = (float)rPolyA.Fraction;
            EdgePolys_f1[NumEdgePolys] = (float)rPolyB.Fraction;
            EdgePolys_f_x[NumEdgePolys] = (float)-faceNormal.X;
            EdgePolys_f_y[NumEdgePolys] = (float)-faceNormal.Y;
            EdgePolys_pIndex[NumEdgePolys] = rPolyA.PIndex;
            EdgePolys_vIndex[NumEdgePolys] = rPolyA.VIndex;
            NumEdgePolys++;
        }
        else
        {
            EdgePolys_p0_x[NumEdgePolys] = (float)rPolyA.Point.X;
            EdgePolys_p0_y[NumEdgePolys] = (float)rPolyA.Point.Y;
            EdgePolys_p1_x[NumEdgePolys] = (float)rPolyB.Point.X;
            EdgePolys_p1_y[NumEdgePolys] = (float)rPolyB.Point.Y;
            EdgePolys_n0_x[NumEdgePolys] = (float)-faceNormal.X;
            EdgePolys_n0_y[NumEdgePolys] = (float)-faceNormal.Y;
            EdgePolys_n1_x[NumEdgePolys] = (float)-faceNormal.X;
            EdgePolys_n1_y[NumEdgePolys] = (float)-faceNormal.Y;
            EdgePolys_f0[NumEdgePolys] = (float)rPolyA.Fraction;
            EdgePolys_f1[NumEdgePolys] = (float)rPolyB.Fraction;
            EdgePolys_f_x[NumEdgePolys] = (float)-faceNormal.X;
            EdgePolys_f_y[NumEdgePolys] = (float)-faceNormal.Y;
            EdgePolys_pIndex[NumEdgePolys] = rPolyA.PIndex;
            EdgePolys_vIndex[NumEdgePolys] = rPolyA.VIndex;
            NumEdgePolys++;
        }

        StitchPoints_x[NumStitchPoints] = (float)rPolyA.Point.X;
        StitchPoints_y[NumStitchPoints] = (float)rPolyA.Point.Y;
        NumStitchPoints++;
        StitchPoints_x[NumStitchPoints] = (float)rPolyB.Point.X;
        StitchPoints_y[NumStitchPoints] = (float)rPolyB.Point.Y;
        NumStitchPoints++;
    }

    // rayCastDriver.js:258-265. Q4: scanToleranceToEdge_Min is never defined, so `fraction < undefined` is always
    // false and no start snapping ever happens. Ported as a no-op.
    private static void CheckSnapStart(RayCastResult result)
    {
    }

    // rayCastDriver.js:267-278. Q4: scanToleranceToEdge_Max is never defined, so `fraction > undefined` is always
    // false and no end snapping ever happens. Ported as a no-op.
    private static void CheckSnapEnd(RayCastResult result)
    {
    }

    // rayCastDriver.js:280-315
    private void ScanToEndOfBlank(RayCastResult result)
    {
        _innerAngle = _angle;
        _cont = false;
        NumBlankArchPoints = 0;
        _endhit = false;
        // Add first blank bit
        _innerUnit = new Vec2d(Math.Sin(_innerAngle), Math.Cos(_innerAngle));
        BlankArchPoints_x[NumBlankArchPoints] = (float)(_pos.X + (_innerUnit.X * _radius));
        BlankArchPoints_y[NumBlankArchPoints] = (float)(_pos.Y + (_innerUnit.Y * _radius));
        NumBlankArchPoints++;

        while (!_cont)
        {
            _innerAngle += _scanDelta;
            if (_innerAngle >= TwoPi)
            {
                _innerAngle = TwoPi;
                _endhit = true;
            }

            _innerUnit = new Vec2d(Math.Sin(_innerAngle), Math.Cos(_innerAngle));
            if (_geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _innerUnit, _num, _polys, _tResult, _radius))
            {
                _angle = _innerAngle;
                RefineIntersection_BlankPoly(result);
                CreateBlankArcPoly();
                _cont = true;
            }
            else
            {
                BlankArchPoints_x[NumBlankArchPoints] = (float)(_pos.X + (_innerUnit.X * _radius));
                BlankArchPoints_y[NumBlankArchPoints] = (float)(_pos.Y + (_innerUnit.Y * _radius));
                NumBlankArchPoints++;
                if (_endhit)
                {
                    CreateBlankArcPoly();
                    _cont = true;
                    _complete = true;
                }
            }
        }
    }

    // rayCastDriver.js:317-338. rBlank is unused, as in the JS.
    private void RefineIntersection_BlankPoly(RayCastResult rBlank)
    {
        _ = rBlank;
        _tHitNewBlank = false;
        _angle1 = _angle;
        _angle0 = _angle1 - _scanDelta;
        for (var t = 0; t < NumRefineSteps; t++)
        {
            _angleM = 0.5 * (_angle0 + _angle1);
            _tUnit = new Vec2d(Math.Sin(_angleM), Math.Cos(_angleM));
            if (_geo.RayCast_NearestPolygonOfSet_ClippedDistance(_pos, _tUnit, _num, _polys, _tResult, _radius))
            {
                _angle = _angleM;
                _angle1 = _angleM;
            }
            else
            {
                _tHitNewBlank = true;
                _angle0 = _angleM;
            }
        }

        // t_unit is the last refinement ray's unit, whichever way that ray went (as written).
        if (_tHitNewBlank)
        {
            BlankArchPoints_x[NumBlankArchPoints] = (float)(_pos.X + (_tUnit.X * _radius));
            BlankArchPoints_y[NumBlankArchPoints] = (float)(_pos.Y + (_tUnit.Y * _radius));
            NumBlankArchPoints++;
        }
    }

    // rayCastDriver.js:340-358
    private void CreateBlankArcPoly()
    {
        for (var n = 0; n < NumBlankArchPoints - 1; n++)
        {
            var m = n + 1;
            LineOfSightTriangles_v0_x[NumLineOfSightTriangles] = (float)_pos.X;
            LineOfSightTriangles_v0_y[NumLineOfSightTriangles] = (float)_pos.Y;
            LineOfSightTriangles_v1_x[NumLineOfSightTriangles] = BlankArchPoints_x[n];
            LineOfSightTriangles_v1_y[NumLineOfSightTriangles] = BlankArchPoints_y[n];
            LineOfSightTriangles_v2_x[NumLineOfSightTriangles] = BlankArchPoints_x[m];
            LineOfSightTriangles_v2_y[NumLineOfSightTriangles] = BlankArchPoints_y[m];
            NumLineOfSightTriangles++;
        }

        StitchPoints_x[NumStitchPoints] = BlankArchPoints_x[0];
        StitchPoints_y[NumStitchPoints] = BlankArchPoints_y[0];
        NumStitchPoints++;
        StitchPoints_x[NumStitchPoints] = BlankArchPoints_x[NumBlankArchPoints - 1];
        StitchPoints_y[NumStitchPoints] = BlankArchPoints_y[NumBlankArchPoints - 1];
        NumStitchPoints++;
    }

    // rayCastDriver.js:360-376: fills the gap between each section's end point and the next section's start point.
    private void StitchTogetherLineOfSightPolygons()
    {
        var m = 0;
        for (var n = 1; n < NumStitchPoints; n += 2)
        {
            m = n + 1;
            if (m >= NumStitchPoints)
            {
                m = 0;
            }

            LineOfSightTriangles_v0_x[NumLineOfSightTriangles] = (float)_pos.X;
            LineOfSightTriangles_v0_y[NumLineOfSightTriangles] = (float)_pos.Y;
            LineOfSightTriangles_v1_x[NumLineOfSightTriangles] = StitchPoints_x[n];
            LineOfSightTriangles_v1_y[NumLineOfSightTriangles] = StitchPoints_y[n];
            LineOfSightTriangles_v2_x[NumLineOfSightTriangles] = StitchPoints_x[m];
            LineOfSightTriangles_v2_y[NumLineOfSightTriangles] = StitchPoints_y[m];
            NumLineOfSightTriangles++;
        }
    }

    // rayCastDriver.js:461-512: the floor branch only.
    public void SubmitLevelRenderRequests(DrawList list, bool drawFloor, double depth, double r, double g, double b, double a)
    {
        if (drawFloor)
        {
            // Draw Floor
            for (var t = 0; t < NumLineOfSightTriangles; t++)
            {
                list.AddLevelTriangle(LineOfSightTriangles_v0_x[t],
                                      LineOfSightTriangles_v0_y[t],
                                      LineOfSightTriangles_v1_x[t],
                                      LineOfSightTriangles_v1_y[t],
                                      LineOfSightTriangles_v2_x[t],
                                      LineOfSightTriangles_v2_y[t],
                                      depth, r, g, b, a);
            }
        }

        // rayCastDriver.js:477-511: the draw_walls branch (wall quads from edgePolys) is dead because draw_walls is
        // false (ek_core.js:4), so it is not ported.
    }
}
