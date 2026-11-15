using EkEkEi.Engine;
using EkEkEi.Geometry;
using EkEkEi.Graphics;

namespace EkEkEi.Game;

/// <summary>
/// The main-screen game core, ported from <c>legacy/altplayground.xyz/js/game/ek_core.js:30-85</c>
/// (<c>initialise</c>, <c>update</c>, <c>checkInput</c>, <c>updateCamera</c>, <c>checkForPolysInArea</c>). The camera
/// fields stand in for <c>graphics.camera_x/_y</c> and <c>camera_last_x/_y</c> (<c>e_graphics.js:103-104</c>).
/// <c>runRayCastScan</c> and <c>drawVisibleLevel</c> (ek_core.js:87-93) drive the <c>RayCastDriver</c>;
/// <c>echoSystem.update</c> (:42) drives the <see cref="Game.EchoSystem"/>, <c>drawCharacter</c> (:45) puts the player
/// circle into the echo two-tri list and <c>doTestStuff</c> (:369-381) fires an echo and a shockwave (into the shared
/// <see cref="ShockwaveSystem"/> given at construction) every 0.7 s. <c>createSkewedWallSegments</c> (:99-263) trims the echo wall segments to the line-of-sight edgePolys and
/// extrudes them into slabs, and the full-wall branch of <c>updateDebug</c> (:326-366) turns each slab into two wall
/// triangles in the <see cref="Game.DrawList"/>. The JS reaches <c>updateDebug</c> only because <c>debug = true</c>; the
/// walls are the whole visible picture, so the port treats them as the normal path with no debug flag (Q11).
/// </summary>
public sealed class EkCore
{
    /// <summary>
    /// Half the screen AABB at zoom 1: <c>graphics.r_halfwidth</c> (= r_halfheight) × <c>camera_one_over_zoom</c> 1.0
    /// (ek_core.js:81-82).
    /// </summary>
    public const double ScreenHalfExtent = 656.0;

    /// <summary>ek_core.js:11 <c>this.wall_edge_skewed = true</c>.</summary>
    public const bool WallEdgeSkewed = true;

    /// <summary>ek_core.js:3 <c>this.draw_floor = true</c>.</summary>
    public const bool DrawFloor = true;

    /// <summary>ek_core.js:5 <c>this.depth_floor = 0.9</c>.</summary>
    public const double DepthFloor = 0.9;

    /// <summary>ek_core.js:7 <c>this.col_floor = new col4(1.0, 1.0, 1.0, 1.0)</c>.</summary>
    public static readonly (double R, double G, double B, double A) ColFloor = (1.0, 1.0, 1.0, 1.0);

    /// <summary>ek_core.js:13 <c>this.lineOfSight_numSegments = 360</c>.</summary>
    public const int LineOfSightNumSegments = 360;

    /// <summary>ek_core.js:14 <c>this.lineOfSight_distance = 375</c>.</summary>
    public const double LineOfSightDistance = 375.0;

    /// <summary>ek_core.js:10 <c>this.wall_render_height = 1000.0</c>.</summary>
    public const double WallRenderHeight = 1000.0;

    /// <summary>ek_core.js:16 <c>this.max_num_filtered_wall_segments = 1024</c>.</summary>
    public const int MaxNumFilteredWallSegments = 1024;

    /// <summary>The depth literal of the updateDebug full-wall triangles (ek_core.js:334, :353).</summary>
    public const double DepthWallTri = 0.8;

    /// <summary>ek_core.js:17 <c>num_filtered_wall_segments</c>.</summary>
    public int NumFilteredWallSegments;

    // ek_core.js:18-27: the filteredWallSeg_* Float32Arrays.
    public readonly float[] FilteredWallSeg_s0_x = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_s0_y = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_s1_x = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_s1_y = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_e0_x = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_e0_y = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_e1_x = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_e1_y = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_s_f = new float[MaxNumFilteredWallSegments];
    public readonly float[] FilteredWallSeg_e_f = new float[MaxNumFilteredWallSegments];

    public readonly LevelMap Map;
    public readonly Geo Geo;
    public readonly Player Player;
    public readonly RayCastDriver RayCastDriver;
    public readonly EchoSystem EchoSystem;

    /// <summary>ek_core.js:371-377 <c>this.ttimer</c>: the echo pulse timer (JS starts it undefined, which acts as 0).</summary>
    public double TTimer;

    /// <summary>The frame's draw requests: cleared at the start of <see cref="Update"/>, so afterwards it holds that frame's.</summary>
    public readonly DrawList DrawList = new();

    public double CameraX;
    public double CameraY;

    /// <summary>The previous frame's camera; stored at frame end (e_graphics.js:1330-1332), so after a frame it equals the camera.</summary>
    public double CameraLastX;
    public double CameraLastY;

    /// <summary>The AABB of the last <see cref="CheckForPolysInArea"/> (<c>this.screen_aabb</c>).</summary>
    public Aabb? ScreenAabb { get; private set; }

    /// <summary><c>map.tree.numFoundPolys</c>: after an <see cref="Update"/>, the screen query's count.</summary>
    public int FoundCount => Map.Tree.NumFoundPolys;

    /// <summary>
    /// The JS <c>graphics</c> shockwave system that <c>triggerShockWave</c> feeds (P7). It belongs to the app's
    /// <see cref="GraphicsState"/>, which outlives a re-made core, as the JS graphics object outlives <c>ekCore</c>.
    /// Null: pulses fire no shockwave.
    /// </summary>
    private readonly ShockwaveSystem? _shockwaves;

    // ek_core.js:30-36 initialise
    public EkCore(LevelMap map, ShockwaveSystem? shockwaves = null)
    {
        _shockwaves = shockwaves;
        Map = map;
        Geo = new Geo(map.Polys);
        Player = new Player(map, Geo);
        RayCastDriver = new RayCastDriver(map, Geo);
        EchoSystem = new EchoSystem(map, Geo, DrawList);
        CameraX = 0;
        CameraY = 0;
        CameraLastX = 0.0;
        CameraLastY = 0.0;
    }

    // ek_core.js:38-53
    public void Update(HeldKeys keys)
    {
        // Stands in for the per-frame reset of the JS graphics request queue.
        DrawList.Clear();
        CheckInput(keys);
        UpdateCamera();
        CheckForPolysInArea();
        EchoUpdate();
        RunRayCastScan();
        DrawVisibleLevel();
        DrawCharacter();
        if (WallEdgeSkewed)
        {
            CreateSkewedWallSegments();
        }

        DoTestStuff();
        // The JS gates this on `debug` (ek_core.js:50-52, core.js:31 debug = true); the wall slabs are the normal
        // path in the port (Q11), so it always runs.
        UpdateDebug();

        // e_graphics.js:1330-1332: the end-of-render store of the camera as camera_last.
        CameraLastX = CameraX;
        CameraLastY = CameraY;
    }

    // ek_core.js:55-73: each held key moves separately, in the order W, S, A, D (y up).
    private void CheckInput(HeldKeys keys)
    {
        if ((keys & HeldKeys.W) != 0)
            Player.TryMovePos(new Vec2d(0.0, 1.0));
        if ((keys & HeldKeys.S) != 0)
            Player.TryMovePos(new Vec2d(0.0, -1.0));
        if ((keys & HeldKeys.A) != 0)
            Player.TryMovePos(new Vec2d(-1.0, 0.0));
        if ((keys & HeldKeys.D) != 0)
            Player.TryMovePos(new Vec2d(1.0, 0.0));
    }

    // ek_core.js:75-78
    private void UpdateCamera()
    {
        CameraX = Player.Pos.X;
        CameraY = Player.Pos.Y;
    }

    // ek_core.js:80-85: re-queries the tree, overwriting the player's last FoundPolys.
    private void CheckForPolysInArea()
    {
        var min = new Vec2d(CameraX - (ScreenHalfExtent * 1.0), CameraY - (ScreenHalfExtent * 1.0));
        var max = new Vec2d(CameraX + (ScreenHalfExtent * 1.0), CameraY + (ScreenHalfExtent * 1.0));
        ScreenAabb = new Aabb().InitLimits(min, max);
        Map.Tree.LocatePolysInArea(ScreenAabb);
    }

    // ek_core.js:42 echoSystem.update(): frameTimer.seconds is the fixed 1/60 step.
    private void EchoUpdate()
    {
        EchoSystem.Update(StepTime.Fixed.Seconds);
    }

    // ek_core.js:87-89: the line-of-sight scan against the screen query's found polys.
    private void RunRayCastScan()
    {
        RayCastDriver.ScanArea(Player.Pos, LineOfSightDistance, LineOfSightNumSegments, WallEdgeSkewed);
    }

    // ek_core.js:91-93: queue the visible floor (draw_floor true, draw_walls false).
    private void DrawVisibleLevel()
    {
        RayCastDriver.SubmitLevelRenderRequests(DrawList, DrawFloor, DepthFloor, ColFloor.R, ColFloor.G, ColFloor.B, ColFloor.A);
    }

    // ek_core.js:95-97 → player.js:81-84 submitRenderRequests: the player circle goes into the echo two-tri list only
    // (requestDraw_DebugCircleWorld(pos, char_radius, numDivs, col.r)); the commented-out LevelCircle stays out.
    private void DrawCharacter()
    {
        DrawList.AddDebugCircleWorld(Player.Pos, Player.CharRadius, Player.NumDivs, Player.ColR);
    }

    // ek_core.js:99-263 createSkewedWallSegments: trims each echo wall segment to the line-of-sight edgePoly on the same
    // edge and extrudes it along the skew normals by wall_render_height. Every intermediate is a double (JS number);
    // the stores cast to float (Float32Array).
    //
    // JS-ism (ek_core.js:108-111): view_n0_x and view_n1_y are each declared twice, so view_n0_y and view_n1_x are
    // undeclared implicit globals. Both branches at :174-190 assign all four before any read, so no value carries over
    // between iterations or frames, and plain double locals reproduce exactly what runs.
    private void CreateSkewedWallSegments()
    {
        NumFilteredWallSegments = 0;

        double echo_f0;
        double echo_f1;
        double echo_s0;
        double echo_s1;
        double view_f0;
        double view_f1;
        double view_n0_x;
        double view_n0_y;
        double view_n1_x;
        double view_n1_y;

        int poly;
        int edge0;
        int edge1;

        double calc_v_width;
        double calc_e_width;
        double calc_s_width;
        double calc_v_f0; // These 4 fracs are not edge frac values, just frac of the segments
        double calc_v_f1;
        double calc_e_f0;
        double calc_e_f1;
        double calc_l;

        double res_f0;
        double res_f1;
        double res_s0;
        double res_s1;
        double res_n0_x;
        double res_n0_y;
        double res_n1_x;
        double res_n1_y;

        double p0_x;
        double p0_y;
        double p1_x;
        double p1_y;

        var echo = EchoSystem;
        var rcd = RayCastDriver;

        for (var seg_echo = 0; seg_echo < echo.NumWallSegments; seg_echo++)
        {
            for (var seg_view = 0; seg_view < rcd.NumEdgePolys; seg_view++)
            {
                if (rcd.EdgePolys_pIndex[seg_view] == echo.Seg_pIndex[seg_echo] &&
                    rcd.EdgePolys_vIndex[seg_view] == echo.Seg_vIndex[seg_echo])
                {
                    if (NumFilteredWallSegments >= MaxNumFilteredWallSegments)
                    {
                        Console.WriteLine("WARNING: Max Filtered Wall Segments Hit, Skipping...");
                        continue;
                    }

                    // Store to make this less verbose
                    poly = rcd.EdgePolys_pIndex[seg_view];
                    edge0 = rcd.EdgePolys_vIndex[seg_view];
                    edge1 = edge0 + 1;
                    if (edge1 >= Map.Polys[poly].Num)
                    {
                        edge1 = 0;
                    }

                    // Each segment's lowest fraction along the edge becomes the 0 version.
                    if (echo.Seg_sFrac[seg_echo] < echo.Seg_eFrac[seg_echo])
                    {
                        echo_f0 = echo.Seg_sFrac[seg_echo];
                        echo_f1 = echo.Seg_eFrac[seg_echo];
                        echo_s0 = echo.Seg_sStrength[seg_echo];
                        echo_s1 = echo.Seg_eStrength[seg_echo];
                    }
                    else
                    {
                        // Swap the order
                        echo_f1 = echo.Seg_sFrac[seg_echo];
                        echo_f0 = echo.Seg_eFrac[seg_echo];
                        echo_s1 = echo.Seg_sStrength[seg_echo];
                        echo_s0 = echo.Seg_eStrength[seg_echo];
                    }

                    // Same again for those coming from the view raycast system
                    if (rcd.EdgePolys_f0[seg_view] < rcd.EdgePolys_f1[seg_view])
                    {
                        view_f0 = rcd.EdgePolys_f0[seg_view];
                        view_f1 = rcd.EdgePolys_f1[seg_view];
                        view_n0_x = rcd.EdgePolys_n0_x[seg_view];
                        view_n0_y = rcd.EdgePolys_n0_y[seg_view];
                        view_n1_x = rcd.EdgePolys_n1_x[seg_view];
                        view_n1_y = rcd.EdgePolys_n1_y[seg_view];
                    }
                    else
                    {
                        // Swap the order
                        view_f1 = rcd.EdgePolys_f0[seg_view];
                        view_f0 = rcd.EdgePolys_f1[seg_view];
                        view_n1_x = rcd.EdgePolys_n0_x[seg_view];
                        view_n1_y = rcd.EdgePolys_n0_y[seg_view];
                        view_n0_x = rcd.EdgePolys_n1_x[seg_view];
                        view_n0_y = rcd.EdgePolys_n1_y[seg_view];
                    }

                    // Check if the two segments overlap in 1D
                    if (!(echo_f1 >= view_f0 && view_f1 >= echo_f0))
                    {
                        continue;
                    }

                    calc_v_width = view_f1 - view_f0;
                    calc_e_width = echo_f1 - echo_f0;

                    if (echo_f0 >= view_f0)
                    {
                        res_f0 = echo_f0;
                        calc_v_f0 = (echo_f0 - view_f0) / calc_v_width;
                        calc_e_f0 = 0.0;
                    }
                    else
                    {
                        res_f0 = view_f0;
                        calc_v_f0 = 0.0;
                        calc_e_f0 = (view_f0 - echo_f0) / calc_e_width;
                    }

                    if (echo_f1 <= view_f1)
                    {
                        res_f1 = echo_f1;
                        calc_v_f1 = 1.0 - ((view_f1 - echo_f1) / calc_v_width);
                        calc_e_f1 = 1.0;
                    }
                    else
                    {
                        res_f1 = view_f1;
                        calc_v_f1 = 1.0;
                        calc_e_f1 = 1.0 - ((echo_f1 - view_f1) / calc_e_width);
                    }

                    calc_s_width = echo_s1 - echo_s0;
                    res_s0 = echo_s0 + (calc_e_f0 * calc_s_width);
                    res_s1 = echo_s0 + (calc_e_f1 * calc_s_width);

                    res_n0_x = (calc_v_f0 * view_n1_x) + ((1.0 - calc_v_f0) * view_n0_x);
                    res_n0_y = (calc_v_f0 * view_n1_y) + ((1.0 - calc_v_f0) * view_n0_y);

                    calc_l = Math.Sqrt((res_n0_x * res_n0_x) + (res_n0_y * res_n0_y));
                    res_n0_x /= calc_l;
                    res_n0_y /= calc_l;

                    res_n1_x = (calc_v_f1 * view_n1_x) + ((1.0 - calc_v_f1) * view_n0_x);
                    res_n1_y = (calc_v_f1 * view_n1_y) + ((1.0 - calc_v_f1) * view_n0_y);

                    calc_l = Math.Sqrt((res_n1_x * res_n1_x) + (res_n1_y * res_n1_y));
                    res_n1_x /= calc_l;
                    res_n1_y /= calc_l;

                    var verts = Map.Polys[poly].Verts;
                    p0_x = verts[edge0].X + (res_f0 * (verts[edge1].X - verts[edge0].X));
                    p0_y = verts[edge0].Y + (res_f0 * (verts[edge1].Y - verts[edge0].Y));
                    p1_x = verts[edge0].X + (res_f1 * (verts[edge1].X - verts[edge0].X));
                    p1_y = verts[edge0].Y + (res_f1 * (verts[edge1].Y - verts[edge0].Y));

                    // Store em up (Float32Array stores; s1/e1 use the double p0/p1, not the stored float)
                    var n = NumFilteredWallSegments;
                    FilteredWallSeg_s0_x[n] = (float)p0_x;
                    FilteredWallSeg_s0_y[n] = (float)p0_y;
                    FilteredWallSeg_s1_x[n] = (float)(p0_x + (res_n0_x * WallRenderHeight));
                    FilteredWallSeg_s1_y[n] = (float)(p0_y + (res_n0_y * WallRenderHeight));
                    FilteredWallSeg_e0_x[n] = (float)p1_x;
                    FilteredWallSeg_e0_y[n] = (float)p1_y;
                    FilteredWallSeg_e1_x[n] = (float)(p1_x + (res_n1_x * WallRenderHeight));
                    FilteredWallSeg_e1_y[n] = (float)(p1_y + (res_n1_y * WallRenderHeight));
                    FilteredWallSeg_s_f[n] = (float)res_s0;
                    FilteredWallSeg_e_f[n] = (float)res_s1;
                    NumFilteredWallSegments++;
                }
            }
        }
    }

    // ek_core.js:369-416 doTestStuff. The JS `if(!this.ttimer) this.ttimer = 0` is TTimer starting at 0. The
    // commented-out random echo block (ek_core.js:382-415) stays out: there is no RNG.
    private void DoTestStuff()
    {
        TTimer += StepTime.Fixed.Seconds;
        if (TTimer > 0.7)
        {
            TTimer = 0;
            EchoSystem.TriggerEcho(Player.Pos.X, Player.Pos.Y, 1.0, 1500.0, 150.0);
            TriggerShockWave(Player.Pos.X, Player.Pos.Y, 1.0, 2000.0, 0.7, 1.0);
        }
    }

    // graphics.triggerShockWave(x, y, min, max, duration, intensity) (ek_core.js:379 → e_graphics.js:327): starts a
    // wave in the shared ShockwaveSystem; its size and intensity are set by the graphics update after this frame's core.
    private void TriggerShockWave(double x, double y, double min, double max, double duration, double intensity)
    {
        _shockwaves?.Trigger(x, y, min, max, duration, intensity);
    }

    // ek_core.js:326-366 updateDebug, full-wall branch: in the original this runs only because debug = true (core.js:31,
    // Q11), and these slabs are the whole visible picture, so the port runs it every frame with no debug flag.
    // doFullWall and wall_edge_skewed are both true, so the non-full-wall branch (ek_core.js:268-324) is dead and not
    // ported. Each filtered segment gives two triangles at depth 0.8; colours are passed per vertex as a, r, g, b.
    private void UpdateDebug()
    {
        for (var s = 0; s < NumFilteredWallSegments; s++)
        {
            double sf = FilteredWallSeg_s_f[s];
            double ef = FilteredWallSeg_e_f[s];
            DrawList.AddWallTri(FilteredWallSeg_s0_x[s], FilteredWallSeg_s0_y[s],
                                FilteredWallSeg_s1_x[s], FilteredWallSeg_s1_y[s],
                                FilteredWallSeg_e1_x[s], FilteredWallSeg_e1_y[s],
                                DepthWallTri,
                                sf, sf, sf, sf,
                                ef, ef, ef, ef,
                                ef, ef, ef, ef);
            DrawList.AddWallTri(FilteredWallSeg_s0_x[s], FilteredWallSeg_s0_y[s],
                                FilteredWallSeg_e1_x[s], FilteredWallSeg_e1_y[s],
                                FilteredWallSeg_e0_x[s], FilteredWallSeg_e0_y[s],
                                DepthWallTri,
                                sf, sf, sf, sf,
                                ef, ef, ef, ef,
                                sf, sf, sf, sf);
        }
    }
}
