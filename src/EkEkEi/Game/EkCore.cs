using EkEkEi.Engine;
using EkEkEi.Geometry;

namespace EkEkEi.Game;

/// <summary>
/// The main-screen game core, ported from <c>legacy/altplayground.xyz/js/game/ek_core.js:30-85</c>
/// (<c>initialise</c>, <c>update</c>, <c>checkInput</c>, <c>updateCamera</c>, <c>checkForPolysInArea</c>). The camera
/// fields stand in for <c>graphics.camera_x/_y</c> and <c>camera_last_x/_y</c> (<c>e_graphics.js:103-104</c>). The later
/// stages of <c>update</c> are empty stubs in their JS order, filled by later tickets.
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

    public readonly LevelMap Map;
    public readonly Geo Geo;
    public readonly Player Player;

    public double CameraX;
    public double CameraY;

    /// <summary>The previous frame's camera; stored at frame end (e_graphics.js:1330-1332), so after a frame it equals the camera.</summary>
    public double CameraLastX;
    public double CameraLastY;

    /// <summary>The AABB of the last <see cref="CheckForPolysInArea"/> (<c>this.screen_aabb</c>).</summary>
    public Aabb? ScreenAabb { get; private set; }

    /// <summary><c>map.tree.numFoundPolys</c>: after an <see cref="Update"/>, the screen query's count.</summary>
    public int FoundCount => Map.Tree.NumFoundPolys;

    // ek_core.js:30-36 initialise
    public EkCore(LevelMap map)
    {
        Map = map;
        Geo = new Geo(map.Polys);
        Player = new Player(map, Geo);
        CameraX = 0;
        CameraY = 0;
        CameraLastX = 0.0;
        CameraLastY = 0.0;
    }

    // ek_core.js:38-53
    public void Update(HeldKeys keys)
    {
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

    // ek_core.js:42 echoSystem.update(): later ticket.
    private void EchoUpdate() { }

    // ek_core.js:87-89: later ticket.
    private void RunRayCastScan() { }

    // ek_core.js:91-93: later ticket.
    private void DrawVisibleLevel() { }

    // ek_core.js:95-97: later ticket (echo map only; no visible player in the shipped look).
    private void DrawCharacter() { }

    // ek_core.js:99-: later ticket.
    private void CreateSkewedWallSegments() { }

    // ek_core.js doTestStuff: later ticket.
    private void DoTestStuff() { }

    // ek_core.js updateDebug (only when debug): later ticket.
    private void UpdateDebug() { }
}
