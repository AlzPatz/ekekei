using EkEkEi.Geometry;

namespace EkEkEi.Game;

/// <summary>
/// The echo system, ported whole from <c>legacy/altplayground.xyz/js/game/echoSystem.js</c> (<c>echoSystemObject</c>):
/// <see cref="Update"/>, <see cref="TriggerEcho"/>, <see cref="ScanAroundEcho"/>, <see cref="RefineRcTempPoints"/> and
/// <see cref="CreateTempFinalNode"/>. The JS reads the globals <c>map</c>, <c>geo</c> and <c>graphics</c>; here they are
/// passed in. The JS Int16Array fields are <c>short[]</c> and the Float32Array fields <c>float[]</c>: every value is
/// computed in double in the JS operation order and cast on store. The plain JS fields are double instance fields that
/// persist between calls, as in the JS.
/// Outputs: the echo wall segment arrays (<see cref="Seg_pIndex"/> … <see cref="Seg_eStrength"/>, read by P6) and the
/// echo floor two-tri requests in <see cref="DrawList"/>.
/// </summary>
public sealed class EchoSystem
{
    /// <summary>echoSystem.js:8 <c>speedOfSound</c>.</summary>
    public const double SpeedOfSound = 700.0;

    /// <summary>echoSystem.js:12 <c>maxNumEchos</c>.</summary>
    public const int MaxNumEchos = 20;

    /// <summary>echoSystem.js:31 <c>num_divisions</c>.</summary>
    public const int NumDivisions = 360;

    /// <summary>echoSystem.js:52 <c>num_refine_steps</c>.</summary>
    public const int NumRefineSteps = 4;

    /// <summary>echoSystem.js:73 <c>max_num_wall_segments</c>.</summary>
    public const int MaxNumWallSegments = 1024;

    /// <summary>echoSystem.js:33 <c>aDelta</c>.</summary>
    public const double ADelta = (2.0 * Math.PI) / NumDivisions;

    private readonly LevelMap _map;
    private readonly Geo _geo;
    private readonly DrawList _drawList;

    // Echo Variables (echoSystem.js:12-26)
    public int NumActiveEchos;
    public readonly short[] Echo_Active = new short[MaxNumEchos];
    public readonly float[] Echo_Pos_x = new float[MaxNumEchos];
    public readonly float[] Echo_Pos_y = new float[MaxNumEchos];
    public readonly float[] Echo_Strength = new float[MaxNumEchos];
    public readonly float[] Echo_Distance = new float[MaxNumEchos];
    public readonly float[] Echo_Thickness = new float[MaxNumEchos];
    public readonly float[] Echo_CurrentDistance = new float[MaxNumEchos];
    public readonly float[] Echo_CurrentFraction = new float[MaxNumEchos];
    public readonly float[] Echo_CurrentStrength = new float[MaxNumEchos];

    // Scan Working Variables (echoSystem.js:31-68)
    private double _angle;
    private readonly RayCastResultEcho _result = new();
    private readonly Vec2d _tpos = new(0.0, 0.0);
    private readonly Vec2d _tunit = new(0.0, 0.0);
    private double _tminDis;
    private double _tmaxDis;
    private double _clippedThickness;

    private readonly short[] _rcTemp_Processed = new short[NumDivisions];
    private readonly float[] _rcTemp_Angle = new float[NumDivisions];
    private readonly float[] _rcTemp_UnitX = new float[NumDivisions];
    private readonly float[] _rcTemp_UnitY = new float[NumDivisions];
    private readonly short[] _rcTemp_Type = new short[NumDivisions];
    private readonly float[] _rcTemp_MinX = new float[NumDivisions];
    private readonly float[] _rcTemp_MinY = new float[NumDivisions];
    private readonly float[] _rcTemp_MaxX = new float[NumDivisions];
    private readonly float[] _rcTemp_MaxY = new float[NumDivisions];
    private readonly float[] _rcTemp_StrengthAtMax = new float[NumDivisions];
    private readonly short[] _rcTemp_pIndex = new short[NumDivisions];
    private readonly short[] _rcTemp_vIndex = new short[NumDivisions];
    private readonly float[] _rcTemp_Fraction = new float[NumDivisions];

    private readonly RayCastResultEcho _refineResult = new();
    private readonly Vec2d _refineUnit = new(0.0, 0.0);

    // createTempFinalNode's results (echoSystem.js:56-68). JS starts them undefined; they are only read after a set
    // for the group's type, except temp_fraction, which stays stale for a type-2 group (only read for type 1).
    // temp_set, temp_angle and temp_unitX/Y are written but never read in the JS; they are internal so the compiler
    // does not flag them as unused.
    internal bool TempSet;
    private int _tempT;
    private double _tempMinX;
    private double _tempMinY;
    private double _tempMaxX;
    private double _tempMaxY;
    internal double TempAngle;
    private double _tempStrengthAtMax;
    private double _tempFraction;
    internal double TempUnitX;
    internal double TempUnitY;

    // Wall Segment Storing Data (echoSystem.js:73-80)
    public int NumWallSegments;
    public readonly short[] Seg_pIndex = new short[MaxNumWallSegments];
    public readonly short[] Seg_vIndex = new short[MaxNumWallSegments];
    public readonly float[] Seg_sFrac = new float[MaxNumWallSegments];
    public readonly float[] Seg_eFrac = new float[MaxNumWallSegments];
    public readonly float[] Seg_sStrength = new float[MaxNumWallSegments];
    public readonly float[] Seg_eStrength = new float[MaxNumWallSegments];

    // echoSystem.js:3-83
    public EchoSystem(LevelMap map, Geo geo, DrawList drawList)
    {
        _map = map;
        _geo = geo;
        _drawList = drawList;
        for (var e = 0; e < MaxNumEchos; e++)
        {
            Echo_Active[e] = -1;
        }
    }

    // echoSystem.js:85-116 (frameTimer.seconds is the dt argument)
    public void Update(double dt)
    {
        var numRemoved = 0;
        for (var e = 0; e < MaxNumEchos; e++)
        {
            if (Echo_Active[e] == -1)
                continue;
            Echo_CurrentDistance[e] = (float)(Echo_CurrentDistance[e] + (dt * SpeedOfSound));
            if (Echo_CurrentDistance[e] >= Echo_Distance[e])
            {
                Echo_CurrentDistance[e] = Echo_Distance[e];
                Echo_Active[e] = -1;
                numRemoved++;
                continue;
            }

            Echo_CurrentFraction[e] = (float)(Echo_CurrentDistance[e] / (double)Echo_Distance[e]);
            Echo_CurrentStrength[e] = (float)((1.0 - Echo_CurrentFraction[e]) * Echo_Strength[e]);
        }

        NumActiveEchos -= numRemoved;

        // Reset the wall segment counts
        NumWallSegments = 0;

        // Scan Area around each echo and create circular segments
        for (var e = 0; e < MaxNumEchos; e++)
        {
            if (Echo_Active[e] == -1)
                continue;
            ScanAroundEcho(e);
        }
    }

    // echoSystem.js:118-137
    public void TriggerEcho(double x, double y, double strength, double distance, double thickness)
    {
        if (NumActiveEchos >= MaxNumEchos)
            return;
        var index = 0;
        while (Echo_Active[index] == 1)
        {
            index++;
        }

        Echo_Active[index] = 1;
        Echo_Pos_x[index] = (float)x;
        Echo_Pos_y[index] = (float)y;
        Echo_Strength[index] = (float)strength;
        Echo_Distance[index] = (float)distance;
        Echo_Thickness[index] = (float)thickness;

        Echo_CurrentDistance[index] = 0.0f;
        Echo_CurrentFraction[index] = 0.0f;
        Echo_CurrentStrength[index] = (float)strength;
        NumActiveEchos++;
    }

    // The refine band casts (echoSystem.js:544, :617, :654): same poly set as the scan (see the Q16 note there).
    private void BandCast(Vec2d unit, RayCastResultEcho result)
    {
        _geo.RayCast_NearestPolyWithinBand(_tpos, unit, _map.Tree.NumFoundPolys, _map.Tree.FoundPolys,
                                           _tminDis, _tmaxDis, result);
    }

    // Wall segment store (echoSystem.js:413-428). The JS writes past the Int16Array/Float32Array end are silent no-ops
    // while the count still increments; the guard reproduces that (the reference never comes near 1024).
    private void StoreWallSegment(int pIndex, int vIndex, double sFrac, double eFrac, double sStrength, double eStrength)
    {
        if (NumWallSegments < MaxNumWallSegments)
        {
            Seg_pIndex[NumWallSegments] = (short)pIndex;
            Seg_vIndex[NumWallSegments] = (short)vIndex;
            Seg_sFrac[NumWallSegments] = (float)sFrac;
            Seg_eFrac[NumWallSegments] = (float)eFrac;
            Seg_sStrength[NumWallSegments] = (float)sStrength;
            Seg_eStrength[NumWallSegments] = (float)eStrength;
        }

        NumWallSegments++;
    }

    // echoSystem.js:139-533
    private void ScanAroundEcho(int e)
    {
        // Run once for each echo
        _tpos.X = Echo_Pos_x[e];
        _tpos.Y = Echo_Pos_y[e];

        // Take scan point at each delta and mark type
        for (var n = 0; n < NumDivisions; n++)
        {
            _angle = n * ADelta;
            _tunit.X = Math.Sin(_angle);
            _tunit.Y = Math.Cos(_angle);
            _tminDis = Echo_CurrentDistance[e] - (double)Echo_Thickness[e];
            if (_tminDis < 0.0)
            {
                _tminDis = 0.0;
            }

            _tmaxDis = Echo_CurrentDistance[e];
            _clippedThickness = _tmaxDis - _tminDis;
            // Q16: the scan's band cast (echoSystem.js:169) uses map.tree.foundPolys only, the current screen query
            // (ek_core.js:80-85), so far rings pass through walls outside the query. Kept as faithful.
            _geo.RayCast_NearestPolyWithinBand(_tpos, _tunit, _map.Tree.NumFoundPolys, _map.Tree.FoundPolys,
                                               _tminDis, _tmaxDis, _result);

            _rcTemp_Processed[n] = -1;
            _rcTemp_Angle[n] = (float)_angle;
            _rcTemp_UnitX[n] = (float)_tunit.X;
            _rcTemp_UnitY[n] = (float)_tunit.Y;
            _rcTemp_Type[n] = (short)_result.Type;
            switch (_rcTemp_Type[n])
            {
                case 0:
                    // Means a wall within the min radius of the echo
                    _rcTemp_MinX[n] = -1.0f;
                    _rcTemp_MinY[n] = -1.0f;
                    _rcTemp_MaxX[n] = -1.0f;
                    _rcTemp_MaxY[n] = -1.0f;
                    _rcTemp_StrengthAtMax[n] = -1.0f;
                    _rcTemp_pIndex[n] = -1;
                    _rcTemp_vIndex[n] = -1;
                    _rcTemp_Fraction[n] = -1.0f;
                    break;
                case 1:
                    // RayCast does intersect wall
                    _rcTemp_MinX[n] = (float)(_tpos.X + (_tunit.X * _tminDis));
                    _rcTemp_MinY[n] = (float)(_tpos.Y + (_tunit.Y * _tminDis));
                    _rcTemp_MaxX[n] = (float)_result.Point.X;
                    _rcTemp_MaxY[n] = (float)_result.Point.Y;
                    _rcTemp_StrengthAtMax[n] = (float)(Echo_CurrentStrength[e] *
                                                       ((_result.Distance - _tminDis) / _clippedThickness));
                    _rcTemp_pIndex[n] = (short)_result.PIndex;
                    _rcTemp_vIndex[n] = (short)_result.VIndex;
                    _rcTemp_Fraction[n] = (float)_result.Fraction;
                    break;
                case 2:
                    // RayCast does not intersect wall
                    _rcTemp_MinX[n] = (float)(_tpos.X + (_tunit.X * _tminDis));
                    _rcTemp_MinY[n] = (float)(_tpos.Y + (_tunit.Y * _tminDis));
                    _rcTemp_MaxX[n] = (float)(_tpos.X + (_tunit.X * _tmaxDis));
                    _rcTemp_MaxY[n] = (float)(_tpos.Y + (_tunit.Y * _tmaxDis));
                    _rcTemp_StrengthAtMax[n] = Echo_CurrentStrength[e];
                    _rcTemp_pIndex[n] = -1;
                    _rcTemp_vIndex[n] = -1;
                    _rcTemp_Fraction[n] = -1.0f;
                    break;
            }
        }

        // Now we have scanned around the circle, we need to process this data. Starting at index 0, scan backwards for
        // a barrier between types / vertex / index, without rotating indefinitely if the type doesn't change.
        var tIndex = 0;
        int iType = _rcTemp_Type[tIndex];
        int iPIndex = _rcTemp_pIndex[tIndex];
        int iVIndex = _rcTemp_vIndex[tIndex];
        var iIndex = NumDivisions - 1;

        var iFullCircle = false;
        while (_rcTemp_Type[iIndex] == iType &&
               _rcTemp_pIndex[iIndex] == iPIndex &&
               _rcTemp_vIndex[iIndex] == iVIndex)
        {
            iIndex--;
            if (iIndex == tIndex)
            {
                iFullCircle = true;
                break;
            }
        }

        tIndex = iIndex + 1;
        if (tIndex >= NumDivisions)
        {
            tIndex = 0;
        }

        if (iFullCircle)
        {
            tIndex = 0;
            // Special case: the type does not change in a full circle, so this is TYPE 0 or TYPE 2.
            if (_rcTemp_Type[tIndex] == 0)
            {
                // TYPE 0 all the way round. Invalid walls too close. No need to do anything
                return;
            }

            if (_rcTemp_Type[tIndex] == 1)
            {
                // Clipped Wall collision all the way around is impossible
                Console.WriteLine("ERROR: Impossible Result achieved from Echo RayCast. Same Clipped Edge all the way around");
                return;
            }

            // Type 2 all the way around: draw the whole ring, with no edge segment data
            for (var n = 0; n < NumDivisions; n++)
            {
                var m = n + 1;
                if (m >= NumDivisions)
                {
                    m = 0;
                }

                // Two Triangles per segment.
                // Q3: the JS passes a 19th argument, the undefined ekCore.depth_echo_floor (echoSystem.js:293), which
                // requestDraw_EchoFloorTwoTris ignores; it is dropped here.
                _drawList.AddEchoFloorTwoTris(_rcTemp_MinX[n], _rcTemp_MinY[n], 0.0,
                                              _rcTemp_MaxX[n], _rcTemp_MaxY[n], _rcTemp_StrengthAtMax[n],
                                              _rcTemp_MaxX[m], _rcTemp_MaxY[m], _rcTemp_StrengthAtMax[m],
                                              _rcTemp_MinX[n], _rcTemp_MinY[n], 0.0,
                                              _rcTemp_MaxX[m], _rcTemp_MaxY[m], _rcTemp_StrengthAtMax[m],
                                              _rcTemp_MinX[m], _rcTemp_MinY[m], 0.0);
            }

            return;
        }

        // Normal case: tIndex is the first of a certain type of collision
        var processStartIndex = tIndex;
        var n0 = processStartIndex;
        do
        {
            // First find the end of the type/edge/shape segment
            int t0 = _rcTemp_Type[n0];
            int v0 = _rcTemp_vIndex[n0];
            int p0 = _rcTemp_pIndex[n0];
            var n1 = n0; // The one after
            do
            {
                n1++;
                if (n1 >= NumDivisions)
                {
                    n1 = 0;
                }
            } while (_rcTemp_Type[n1] == t0 && _rcTemp_vIndex[n1] == v0 && _rcTemp_pIndex[n1] == p0);

            var nX = n1 - 1; // The final of same type: this could mean that nX == n0
            if (nX < 0)
            {
                nX = NumDivisions - 1;
            }

            // Refine Starting Node
            if (_rcTemp_Processed[n0] == -1)
            {
                RefineRcTempPoints(n0, e);
            }

            // Refine Trailing Node
            if (_rcTemp_Processed[n1] == -1)
            {
                RefineRcTempPoints(n1, e);
            }

            // Create a Temp End 'Node' on current type
            CreateTempFinalNode(nX, e);

            // Type 0: the echo has passed through walls; nothing to do.
            // Type 1: the ray cast intersects a wall: store the edge segment data, then FALL THROUGH (JS switch) to the
            // type 2 floor triangle loop below.
            if (t0 == 1)
            {
                for (var nc = n0; nc != n1; nc++)
                {
                    if (nc >= NumDivisions)
                    {
                        nc = 0;
                        if (nc == n1)
                        {
                            // If we shift up over the boundary and n1 == 0 we would miss it, so capture here
                            break;
                        }
                    }

                    var nn = nc + 1;
                    if (nn >= NumDivisions)
                    {
                        nn = 0;
                    }

                    if (nc == nX)
                    {
                        StoreWallSegment(_rcTemp_pIndex[nc], _rcTemp_vIndex[nc], _rcTemp_Fraction[nc], _tempFraction,
                                         _rcTemp_StrengthAtMax[nc], _tempStrengthAtMax);
                    }
                    else
                    {
                        StoreWallSegment(_rcTemp_pIndex[nc], _rcTemp_vIndex[nc], _rcTemp_Fraction[nc], _rcTemp_Fraction[nn],
                                         _rcTemp_StrengthAtMax[nc], _rcTemp_StrengthAtMax[nn]);
                    }
                }
            }

            if (t0 == 1 || t0 == 2)
            {
                // Raycast does not intersect anything, the simple arc case (shared with type 1)
                for (var nc = n0; nc != n1; nc++)
                {
                    if (nc >= NumDivisions)
                    {
                        nc = 0;
                        if (nc == n1)
                        {
                            // If we shift up over the boundary and n1 == 0 we would miss it, so capture here
                            break;
                        }
                    }

                    if (nc == nX)
                    {
                        // Capture if we are at the final node of this segment.
                        // Q3: the undefined 19th argument ekCore.depth_echo_floor (echoSystem.js:465) is dropped.
                        _drawList.AddEchoFloorTwoTris(_rcTemp_MinX[nc], _rcTemp_MinY[nc], 0.0,
                                                      _rcTemp_MaxX[nc], _rcTemp_MaxY[nc], _rcTemp_StrengthAtMax[nc],
                                                      _tempMaxX, _tempMaxY, _tempStrengthAtMax,
                                                      _rcTemp_MinX[nc], _rcTemp_MinY[nc], 0.0,
                                                      _tempMaxX, _tempMaxY, _tempStrengthAtMax,
                                                      _tempMinX, _tempMinY, 0.0);
                        // Stitch to next
                        switch (_rcTemp_Type[n1])
                        {
                            case 0:
                                // Do nothing, next segment is the invalid as walls too close
                                break;
                            case 1:
                            case 2:
                                // Same approach for either un hindered echo or partial intersect.
                                // Q3: the undefined 19th argument ekCore.depth_echo_floor (echoSystem.js:494) is dropped.
                                _drawList.AddEchoFloorTwoTris(_tempMinX, _tempMinY, 0.0,
                                                              _tempMaxX, _tempMaxY, _tempStrengthAtMax,
                                                              _rcTemp_MaxX[n1], _rcTemp_MaxY[n1], _rcTemp_StrengthAtMax[n1],
                                                              _tempMinX, _tempMinY, 0.0,
                                                              _rcTemp_MaxX[n1], _rcTemp_MaxY[n1], _rcTemp_StrengthAtMax[n1],
                                                              _rcTemp_MinX[n1], _rcTemp_MinY[n1], 0.0);
                                break;
                        }
                    }
                    else
                    {
                        // Standard node
                        var nn = nc + 1;
                        if (nn >= NumDivisions)
                        {
                            nn = 0;
                        }

                        // Q3: the undefined 19th argument ekCore.depth_echo_floor (echoSystem.js:524) is dropped.
                        _drawList.AddEchoFloorTwoTris(_rcTemp_MinX[nc], _rcTemp_MinY[nc], 0.0,
                                                      _rcTemp_MaxX[nc], _rcTemp_MaxY[nc], _rcTemp_StrengthAtMax[nc],
                                                      _rcTemp_MaxX[nn], _rcTemp_MaxY[nn], _rcTemp_StrengthAtMax[nn],
                                                      _rcTemp_MinX[nc], _rcTemp_MinY[nc], 0.0,
                                                      _rcTemp_MaxX[nn], _rcTemp_MaxY[nn], _rcTemp_StrengthAtMax[nn],
                                                      _rcTemp_MinX[nn], _rcTemp_MinY[nn], 0.0);
                    }
                }
            }

            n0 = n1;
        } while (n0 != processStartIndex);
    }

    // echoSystem.js:535-593. Compares with the never-reset refine result: for type 0/2 nodes rcTemp_pIndex is -1 and
    // the stale result pIndex (initially 0) never matches, exactly as in the JS.
    private void RefineRcTempPoints(int n, int e)
    {
        var tDelta = 0.5 * ADelta;
        double tAngle = _rcTemp_Angle[n];
        tAngle -= tDelta;
        int t = _rcTemp_Type[n];
        for (var s = 0; s < NumRefineSteps; s++)
        {
            _refineUnit.X = Math.Sin(tAngle);
            _refineUnit.Y = Math.Cos(tAngle);
            BandCast(_refineUnit, _refineResult);
            tDelta *= 0.5;
            if (t == _refineResult.Type &&
                _rcTemp_pIndex[n] == _refineResult.PIndex &&
                _rcTemp_vIndex[n] == _refineResult.VIndex)
            {
                // On the same type / edge
                tAngle -= tDelta;

                _rcTemp_Angle[n] = (float)tAngle;
                _rcTemp_UnitX[n] = (float)_refineUnit.X;
                _rcTemp_UnitY[n] = (float)_refineUnit.Y;

                switch (t)
                {
                    case 0:
                        // Nothing to update anyway...
                        break;
                    case 1:
                        // RayCast does intersect wall
                        _rcTemp_MinX[n] = (float)(_tpos.X + (_refineUnit.X * _tminDis));
                        _rcTemp_MinY[n] = (float)(_tpos.Y + (_refineUnit.Y * _tminDis));
                        _rcTemp_MaxX[n] = (float)_refineResult.Point.X;
                        _rcTemp_MaxY[n] = (float)_refineResult.Point.Y;
                        _rcTemp_StrengthAtMax[n] = (float)(Echo_CurrentStrength[e] *
                                                           ((_refineResult.Distance - _tminDis) / _clippedThickness));
                        _rcTemp_Fraction[n] = (float)_refineResult.Fraction;
                        break;
                    case 2:
                        // RayCast does not intersect wall
                        _rcTemp_MinX[n] = (float)(_tpos.X + (_refineUnit.X * _tminDis));
                        _rcTemp_MinY[n] = (float)(_tpos.Y + (_refineUnit.Y * _tminDis));
                        _rcTemp_MaxX[n] = (float)(_tpos.X + (_refineUnit.X * _tmaxDis));
                        _rcTemp_MaxY[n] = (float)(_tpos.Y + (_refineUnit.Y * _tmaxDis));
                        break;
                }
            }
            else
            {
                // On a different type / edge
                tAngle += tDelta;
            }
        }

        _rcTemp_Processed[n] = 1;
    }

    // echoSystem.js:595-703. The temp_* results are plain JS fields (doubles, not stored to typed arrays).
    private void CreateTempFinalNode(int n, int e)
    {
        TempSet = false; // If not set then later on we simply use nX for this bit
        _tempT = _rcTemp_Type[n];
        // (JS :605-606 assigns the rcTemp_pIndex/vIndex arrays to temp_pIndex/vIndex, which are never read.)

        var tDelta = 0.5 * ADelta;
        double tAngle = _rcTemp_Angle[n];

        // Need to set the temp nodes details
        _refineUnit.X = Math.Sin(tAngle);
        _refineUnit.Y = Math.Cos(tAngle);
        BandCast(_refineUnit, _refineResult);
        switch (_tempT)
        {
            case 0:
                // Nothing to update anyway...
                break;
            case 1:
                _tempMinX = _tpos.X + (_refineUnit.X * _tminDis);
                _tempMinY = _tpos.Y + (_refineUnit.Y * _tminDis);
                _tempMaxX = _refineResult.Point.X;
                _tempMaxY = _refineResult.Point.Y;
                _tempStrengthAtMax = Echo_CurrentStrength[e] *
                                     ((_refineResult.Distance - _tminDis) / _clippedThickness);
                _tempFraction = _refineResult.Fraction;
                break;
            case 2:
                // RayCast does not intersect wall
                _tempMinX = _tpos.X + (_refineUnit.X * _tminDis);
                _tempMinY = _tpos.Y + (_refineUnit.Y * _tminDis);
                _tempMaxX = _tpos.X + (_refineUnit.X * _tmaxDis);
                _tempMaxY = _tpos.Y + (_refineUnit.Y * _tmaxDis);
                _tempStrengthAtMax = Echo_CurrentStrength[e];
                break;
        }

        tAngle += tDelta;

        for (var s = 0; s < NumRefineSteps; s++)
        {
            _refineUnit.X = Math.Sin(tAngle);
            _refineUnit.Y = Math.Cos(tAngle);
            BandCast(_refineUnit, _refineResult);
            tDelta *= 0.5;
            if (_tempT == _refineResult.Type &&
                _rcTemp_pIndex[n] == _refineResult.PIndex &&
                _rcTemp_vIndex[n] == _refineResult.VIndex)
            {
                // On the same type / edge
                tAngle += tDelta;

                TempAngle = tAngle;
                TempUnitX = _refineUnit.X;
                TempUnitY = _refineUnit.Y;

                switch (_tempT)
                {
                    case 0:
                        // Nothing to update anyway...
                        break;
                    case 1:
                        _tempMinX = _tpos.X + (_refineUnit.X * _tminDis);
                        _tempMinY = _tpos.Y + (_refineUnit.Y * _tminDis);
                        _tempMaxX = _refineResult.Point.X;
                        _tempMaxY = _refineResult.Point.Y;
                        _tempStrengthAtMax = Echo_CurrentStrength[e] *
                                             ((_refineResult.Distance - _tminDis) / _clippedThickness);
                        _tempFraction = _refineResult.Fraction;
                        break;
                    case 2:
                        // RayCast does not intersect wall
                        _tempMinX = _tpos.X + (_refineUnit.X * _tminDis);
                        _tempMinY = _tpos.Y + (_refineUnit.Y * _tminDis);
                        _tempMaxX = _tpos.X + (_refineUnit.X * _tmaxDis);
                        _tempMaxY = _tpos.Y + (_refineUnit.Y * _tmaxDis);
                        _tempStrengthAtMax = Echo_CurrentStrength[e];
                        break;
                }
            }
            else
            {
                // On a different type / edge
                tAngle -= tDelta;
            }
        }
    }
}
