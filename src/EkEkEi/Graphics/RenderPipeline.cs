using Yak2D;
using EkEkEi.Game;

namespace EkEkEi.Graphics;

/// <summary>
/// Passes 1 to 4b of the original <c>graphicsObject.render</c> (<c>legacy/altplayground.xyz/js/engine/e_graphics.js:1299-1311</c>),
/// queued in its order: BASE level triangles (<c>render_LevelGeometry</c>), the WARP shockwave map
/// (<c>render_WarpMap</c>), the ECHO map (<c>render_EchoMap</c>), the LEVEL combine (<c>render_DrawLevelUnderEchoMap</c>)
/// and the wall triangles into LEVEL (<c>render_Debug</c>). It owns the four targets and the stages. Stage types follow
/// spikes/YakFit/FIT.md "Stage per pass": a <see cref="WorldTriStage"/> CustomVeldrid stage each for passes 1, 2, 3 and
/// 4b, and a CustomShader with BlendState.Override and the in-shader fold for 4a. Passes 5-7 (ALT, OFFS, post-process)
/// are <see cref="ScreenPasses"/>, which read LEVEL and WARP; nothing here reaches the window directly.
/// <para>
/// Clear colour is global GL state in the original. Every clear in passes 1-4 that sets a colour sets (0, 0, 0, 1), except
/// WARP's (0, .5, .5, 1); pass 4 (:1502) clears with the last colour set, which is pass 3's (0, 0, 0, 1) (:1470), so it
/// is queued as (0, 0, 0, 1) here.
/// </para>
/// </summary>
public sealed class RenderPipeline
{
    /// <summary>BASE, LEVEL (and ALT): r = 800 + 2·256 (e_graphics.js:81, :375).</summary>
    public const int RenderAreaSize = 1312;

    /// <summary>WARP: 0.5·v (e_graphics.js:82, :380).</summary>
    public const int WarpSize = 400;

    /// <summary>ECHO: 0.5·r (e_graphics.js:83, :383).</summary>
    public const int EchoSize = 656;

    /// <summary>The CustomShader of pass 4a, embedded as Shaders/echoLevelCombine.glsl.</summary>
    public const string CombineShaderName = "echoLevelCombine";

    /// <summary>BASE (t0) and ECHO (t1), one resource set each: texture at binding 0, sampler at binding 1.</summary>
    public static readonly ShaderUniformDescription[] CombineUniforms =
    {
        new ShaderUniformDescription { Name = "Level", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Echo", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
    };

    /// <summary>clearColour (0, 0, 0, 1) of BASE (:1400), ECHO (:1470) and so of LEVEL (:1502).</summary>
    public static readonly Colour ClearBlack = new(0f, 0f, 0f, 1f);

    /// <summary>clearColour (0, .5, .5, 1) of WARP (:1434).</summary>
    public static readonly Colour ClearWarp = new(0f, 0.5f, 0.5f, 1f);

    // Initial GPU vertex capacities: the JS array caps (e_graphics.js: level triangles 384, echo two-tris 2048, debug
    // world triangles 2048, shockwaves 100).
    private const int LevelTriangleCap = 384;
    private const int ShockwaveCap = ShockwaveSystem.MaxNumber;

    private readonly WorldTriStage _levelStage;
    private readonly ICustomVeldridStage _levelHandle;
    private readonly WorldTriStage _shockStage;
    private readonly ICustomVeldridStage _shockHandle;
    private readonly WorldTriStage _echoStage;
    private readonly ICustomVeldridStage _echoHandle;
    private readonly WorldTriStage _wallStage;
    private readonly ICustomVeldridStage _wallHandle;
    private readonly ICustomShaderStage _combine;
    private readonly ITexture _shock;

    private float[] _levelVertices = new float[LevelTriangleCap * 3 * TrianglePassMath.WorldFloatsPerVertex];
    private float[] _wallVertices = new float[DrawList.MaxWallTris * 3 * TrianglePassMath.WorldFloatsPerVertex];
    private float[] _shockVertices = new float[ShockwaveCap * 6 * TrianglePassMath.ShockFloatsPerVertex];

    /// <summary>
    /// The pipeline over already created targets and stages (the tests pass fakes). <paramref name="levelStage"/>,
    /// <paramref name="shockStage"/>, <paramref name="echoStage"/> and <paramref name="wallStage"/> are the CustomVeldrid
    /// stage objects whose handles are given beside them; <paramref name="shock"/> is shock.png.
    /// </summary>
    public RenderPipeline(
        IRenderTarget baseTarget, IRenderTarget warp, IRenderTarget echo, IRenderTarget level, ITexture shock,
        WorldTriStage levelStage, ICustomVeldridStage levelHandle,
        WorldTriStage shockStage, ICustomVeldridStage shockHandle,
        WorldTriStage echoStage, ICustomVeldridStage echoHandle,
        WorldTriStage wallStage, ICustomVeldridStage wallHandle,
        ICustomShaderStage combine)
    {
        Base = baseTarget;
        Warp = warp;
        Echo = echo;
        Level = level;
        _shock = shock;
        _levelStage = levelStage;
        _levelHandle = levelHandle;
        _shockStage = shockStage;
        _shockHandle = shockHandle;
        _echoStage = echoStage;
        _echoHandle = echoHandle;
        _wallStage = wallStage;
        _wallHandle = wallHandle;
        _combine = combine;
    }

    /// <summary>
    /// The intended look (decisions e46ed1a9, 14895ecd): pass 4a draws the BASE × ECHO combine with the Q1 attribute bug
    /// fixed. False (the shipped look, the default): LEVEL gets only its clear and the walls. P9 exposes and verifies it.
    /// </summary>
    public bool IntendedLook { get; set; }

    /// <summary>BASE 1312², RGBA8 + depth, LINEAR (e_graphics.js:874-891).</summary>
    public IRenderTarget Base { get; }

    /// <summary>WARP 400² (e_graphics.js:965-982).</summary>
    public IRenderTarget Warp { get; }

    /// <summary>ECHO 656² (e_graphics.js:987-1004).</summary>
    public IRenderTarget Echo { get; }

    /// <summary>LEVEL 1312² (e_graphics.js:896-913).</summary>
    public IRenderTarget Level { get; }

    /// <summary>
    /// Creates the targets and stages. Every original target is RGBA8 with a DEPTH_COMPONENT16 renderbuffer, LINEAR and
    /// CLAMP_TO_EDGE (e_graphics.js:870-1005): yak2d render targets carry an R16_UNorm depth attachment, LINEAR is
    /// SamplerType.Linear, and the clamp is done in the shaders. None is auto-cleared: BASE must stay stale when a frame
    /// has no level triangles (Q15).
    /// </summary>
    public static RenderPipeline Create(IServices services, ITexture shock)
    {
        var surfaces = services.Surfaces;
        var stages = services.Stages;

        IRenderTarget Target(int size) => surfaces.CreateRenderTarget((uint)size, (uint)size, false, SamplerType.Linear, 1);

        var baseTarget = Target(RenderAreaSize);
        var level = Target(RenderAreaSize);
        var warp = Target(WarpSize);
        var echo = Target(EchoSize);

        var levelStage = new WorldTriStage(WorldTriProgram.LevelTriangles, LevelTriangleCap * 3);
        var shockStage = new WorldTriStage(WorldTriProgram.ShockQuads, ShockwaveCap * 6);
        var echoStage = new WorldTriStage(WorldTriProgram.Echo, DrawList.MaxEchoTwoTris * 6);
        var wallStage = new WorldTriStage(WorldTriProgram.WallTriangles, DrawList.MaxWallTris * 3);

        var combine = stages.CreateCustomShaderStage(
            CombineShaderName, AssetSourceEnum.Embedded, CombineUniforms, BlendState.Override, true);

        return new RenderPipeline(
            baseTarget, warp, echo, level, shock,
            levelStage, stages.CreateCustomVeldridStage(levelStage),
            shockStage, stages.CreateCustomVeldridStage(shockStage),
            echoStage, stages.CreateCustomVeldridStage(echoStage),
            wallStage, stages.CreateCustomVeldridStage(wallStage),
            combine);
    }

    /// <summary>Passes 1-4b for <paramref name="core"/>'s frame, camera (core.CameraX, core.CameraY).</summary>
    public void Queue(IRenderQueue q, EkCore core, ShockwaveSystem shockwaves) =>
        Queue(q, core.DrawList, core.CameraX, core.CameraY, shockwaves);

    /// <summary>
    /// Passes 1-4b in <c>render</c>'s order (e_graphics.js:1299-1311) for one frame's draw requests, with the world camera
    /// at (<paramref name="cameraX"/>, <paramref name="cameraY"/>) (<c>calc_CameraMatrices</c>, :1335-1355).
    /// </summary>
    public void Queue(IRenderQueue q, DrawList draw, double cameraX, double cameraY, ShockwaveSystem shockwaves)
    {
        var matrix = TrianglePassMath.OrthoCameraMatrix(TrianglePassMath.RenderHalfExtent, cameraX, cameraY);

        // Pass 1, BASE (render_LevelGeometry, :1357-1423). No level triangles: the JS returns before binding or clearing
        // anything (:1358), so BASE keeps the last frame's picture (Q15).
        if (draw.LevelTriangles.Count > 0)
        {
            var sorted = TrianglePassMath.SortFarFirst(draw.LevelTriangles, t => t.Depth); // :1362
            var count = TrianglePassMath.PackLevelTriangles(sorted, ref _levelVertices);
            _levelStage.SetFrame(_levelVertices, count, matrix);
            q.ClearColour(Base, ClearBlack); // :1400-1402
            q.ClearDepth(Base);
            q.CustomVeldrid(_levelHandle, null, null, null, null, Base);
        }

        // Pass 2, WARP (render_WarpMap, :1425-1462): updateShockWaveBuffer runs first (:1426); depth off (:1302); colour
        // clear only (:1434-1436); the render-area matrix into the 400² target (:1439), which keeps the 0.61 scale
        // (Q-W1/Q6); quads drawn through indexBuffer_ShockWave's 0,1,2,2,1,3 (:1456).
        shockwaves.BuildQuads();
        var shockCount = TrianglePassMath.PackShockQuads(shockwaves.Quads, ref _shockVertices);
        _shockStage.SetFrame(_shockVertices, shockCount, matrix);
        q.ClearColour(Warp, ClearWarp);
        q.CustomVeldrid(_shockHandle, _shock, null, null, null, Warp);

        // Pass 3, ECHO (render_EchoMap, :1464-1495): colour and depth cleared (:1470-1472), depth LESS again (:1461);
        // the two-tri buffer as stored, unsorted (6 vertices per request), so equal-depth overlaps keep the first
        // (Q-W2/Q7).
        _echoStage.SetFrame(draw.EchoTwoTris, draw.NumEchoTwoTris * 6, matrix);
        q.ClearColour(Echo, ClearBlack);
        q.ClearDepth(Echo);
        q.CustomVeldrid(_echoHandle, null, null, null, null, Echo);

        // Pass 4, LEVEL (render_DrawLevelUnderEchoMap, :1497-1520): clear with the colour pass 3 left set, (0, 0, 0, 1),
        // and depth (:1502). Shipped: the quad draws nothing (Q1: aTexCoord is never bound, :649 vs :1507-1511), so it is
        // skipped. Intended look: BASE (t0) × ECHO (t1) → g·g, folded over the clear.
        q.ClearColour(Level, ClearBlack);
        q.ClearDepth(Level);
        if (IntendedLook)
        {
            q.CustomShader(_combine, Base, Echo, null, null, Level);
        }

        // Pass 4b, walls (render_Debug, :1620-1690): depth clear only (:1624); no requests returns after it (:1629);
        // otherwise far-first sorted (:1633), per-vertex colour, z = −depth + 0.1, depth LESS first-wins.
        q.ClearDepth(Level);
        if (draw.WallTris.Count > 0)
        {
            var sorted = TrianglePassMath.SortFarFirst(draw.WallTris, t => t.Depth);
            var count = TrianglePassMath.PackWallTris(sorted, ref _wallVertices);
            _wallStage.SetFrame(_wallVertices, count, matrix);
            q.CustomVeldrid(_wallHandle, null, null, null, null, Level);
        }
    }
}
