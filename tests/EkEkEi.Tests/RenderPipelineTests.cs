using System.Collections;
using System.Globalization;
using Yak2D;
using EkEkEi.Game;
using EkEkEi.Graphics;
using EkEkEi.Scenes;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// <see cref="RenderPipeline"/>'s queue order against <c>render</c> (e_graphics.js:1299-1311), with yak2d replaced by the
/// recording fakes of CaptureWiringTests (<see cref="RecordingRenderQueue"/>, <see cref="PlainProxy"/>,
/// <see cref="FakeServices"/>). The <see cref="WorldTriStage"/> objects are real (their constructors touch no GPU); the
/// test reads back what each was handed for the frame. No GPU.
/// </summary>
public class RenderPipelineTests
{
    private static readonly Colour Black = new(0f, 0f, 0f, 1f);
    private static readonly Colour WarpClear = new(0f, 0.5f, 0.5f, 1f);

    [Fact]
    public void IntendedLook_DefaultsToFalse()
    {
        Assert.False(new Rig().Pipeline.IntendedLook);
    }

    [Fact]
    public void Shipped_QueuesBaseWarpEchoLevelWalls_InRenderOrder_WithTheOriginalClears()
    {
        var rig = new Rig();
        var draw = FrameWithEverything();

        var calls = rig.Run(draw);

        Assert.Equal(new[]
        {
            "ClearColour(BASE,0,0,0,1)", "ClearDepth(BASE)", "CustomVeldrid(level,-,-,-,-,BASE)",
            "ClearColour(WARP,0,0.5,0.5,1)", "CustomVeldrid(shock,shockTex,-,-,-,WARP)",
            "ClearColour(ECHO,0,0,0,1)", "ClearDepth(ECHO)", "CustomVeldrid(echo,-,-,-,-,ECHO)",
            "ClearColour(LEVEL,0,0,0,1)", "ClearDepth(LEVEL)",
            "ClearDepth(LEVEL)", "CustomVeldrid(wall,-,-,-,-,LEVEL)",
        }, calls);
    }

    [Fact]
    public void Shipped_QueuesNoCustomShader_SoLevelGetsOnlyItsClearAndTheWalls()
    {
        var rig = new Rig();

        var calls = rig.Run(FrameWithEverything());

        Assert.DoesNotContain(rig.Queue.Calls, c => c.Method == "CustomShader");
        var level = calls.Where(c => c.Contains("LEVEL")).ToArray();
        Assert.Equal(new[] { "ClearColour(LEVEL,0,0,0,1)", "ClearDepth(LEVEL)", "ClearDepth(LEVEL)", "CustomVeldrid(wall,-,-,-,-,LEVEL)" }, level);
    }

    [Fact]
    public void IntendedLook_QueuesOneCombineCustomShader_BaseT0EchoT1IntoLevel_BetweenTheLevelClearAndTheWalls()
    {
        var rig = new Rig();
        rig.Pipeline.IntendedLook = true;

        var calls = rig.Run(FrameWithEverything());

        Assert.Single(rig.Queue.Calls, c => c.Method == "CustomShader");
        Assert.Equal(new[]
        {
            "ClearColour(LEVEL,0,0,0,1)", "ClearDepth(LEVEL)", "CustomShader(combine,BASE,ECHO,-,-,LEVEL)",
            "ClearDepth(LEVEL)", "CustomVeldrid(wall,-,-,-,-,LEVEL)",
        }, calls.Skip(8).ToArray());
    }

    [Fact]
    public void NoLevelTriangles_QueuesNothingForBase_Q15()
    {
        var rig = new Rig();
        var draw = FrameWithEverything();
        draw.LevelTriangles.Clear();

        var calls = rig.Run(draw);

        Assert.DoesNotContain(calls, c => c.Contains("BASE"));
        Assert.Equal("ClearColour(WARP,0,0.5,0.5,1)", calls[0]);
        Assert.Equal(0, rig.Level.VertexCount);
    }

    [Fact]
    public void NoWallTriangles_TheWallsPassIsOnlyTheDepthClear()
    {
        var rig = new Rig();
        var draw = FrameWithEverything();
        draw.WallTris.Clear();

        var calls = rig.Run(draw);

        Assert.Equal(new[] { "ClearColour(LEVEL,0,0,0,1)", "ClearDepth(LEVEL)", "ClearDepth(LEVEL)" }, calls.Skip(8).ToArray());
    }

    [Fact]
    public void Stages_GetTheirFramesData_SortedFarFirst_WithTheRenderAreaCamera()
    {
        var rig = new Rig();
        var draw = new DrawList();
        // Two level triangles requested near-first: the far one (0.95) must be submitted first (e_graphics.js:1362).
        draw.AddLevelTriangle(0f, 0f, 1f, 0f, 0f, 1f, 0.5, 1.0, 1.0, 1.0, 1.0);
        draw.AddLevelTriangle(5f, 5f, 6f, 5f, 5f, 6f, 0.95, 1.0, 1.0, 1.0, 1.0);
        draw.AddWallTri(0f, 0f, 1f, 0f, 0f, 1f, 0.8, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        draw.AddEchoFloorTwoTris(0, 0, 0.5, 1, 0, 0.5, 0, 1, 0.5, 1, 1, 0.5, 1, 0, 0.5, 0, 1, 0.5);
        draw.AddEchoFloorTwoTris(2, 2, 0.25, 3, 2, 0.25, 2, 3, 0.25, 3, 3, 0.25, 3, 2, 0.25, 2, 3, 0.25);
        var sw = new ShockwaveSystem();
        sw.Trigger(15.0, 15.0, 1.0, 2000.0, 0.7, 1.0);
        sw.Update(1.0 / 60.0);

        rig.Run(draw, sw, cameraX: 255.0, cameraY: -225.0);

        var expected = TrianglePassMath.OrthoCameraMatrix(656f, 255.0, -225.0);
        foreach (var stage in new[] { rig.Level, rig.Shock, rig.Echo, rig.Wall })
        {
            Assert.Equal(expected, stage.Matrix);
        }

        Assert.Equal(6, rig.Level.VertexCount);
        // Far first: the 0.95 triangle (requested second) is submitted first; x, y, depth, r, g, b, a per vertex.
        var level = rig.Level.FrameVertices;
        Assert.Equal(new[] { 5f, 5f, 0.95f, 1f, 1f, 1f, 1f }, level[0..7]);
        Assert.Equal(new[] { 0f, 0f, 0.5f, 1f, 1f, 1f, 1f }, level[21..28]);
        Assert.Equal(3, rig.Wall.VertexCount);
        // Echo: the two-tri buffer as stored, 6 vertices per request, unsorted.
        Assert.Equal(12, rig.Echo.VertexCount);
        // WARP: BuildQuads ran in the pass (nothing else calls it), one live wave = 6 vertices.
        Assert.Equal(4, sw.Quads.Count);
        Assert.Equal(6, rig.Shock.VertexCount);
    }

    [Fact]
    public void RenderPipeline_UsesTheOriginalTargetSizes()
    {
        Assert.Equal(1312, RenderPipeline.RenderAreaSize);
        Assert.Equal(400, RenderPipeline.WarpSize);
        Assert.Equal(656, RenderPipeline.EchoSize);
        Assert.Equal(new[] { "BASE", "WARP", "ECHO", "LEVEL" }, TargetDump.TargetNames);
        Assert.Equal(new[] { 1312, 400, 656, 1312 }, TargetDump.TargetSizes);
    }

    [Fact]
    public void Shaders_AreEmbedded_AndTheCombineUsesPerSetBindingsAndTheRowsDefine()
    {
        var assembly = typeof(RenderPipeline).Assembly;
        var names = assembly.GetManifestResourceNames();
        foreach (var program in Enum.GetValues<WorldTriProgram>())
        {
            var (vertex, fragment) = WorldTriStage.ShaderResourceNames(program);
            Assert.Contains(vertex, names);
            Assert.Contains(fragment, names);
        }

        // yak2d loads an embedded CustomShader as <assembly>.Shaders.<name>.glsl.
        var combineName = $"EkEkEi.Shaders.{RenderPipeline.CombineShaderName}.glsl";
        Assert.Contains(combineName, names);
        using var reader = new StreamReader(assembly.GetManifestResourceStream(combineName)!);
        var source = reader.ReadToEnd();
        Assert.StartsWith("#version 450", source);
        Assert.Contains("layout(set = 0, binding = 0) uniform texture2D Texture_Level;", source);
        Assert.Contains("layout(set = 0, binding = 1) uniform sampler Sampler_Level;", source);
        Assert.Contains("layout(set = 1, binding = 0) uniform texture2D Texture_Echo;", source);
        Assert.Contains("layout(set = 1, binding = 1) uniform sampler Sampler_Echo;", source);
        Assert.Contains("#if YAK2D_TEXTURE_ROWS_BOTTOM_UP", source);
        Assert.Equal(new[] { "Level", "Echo" }, RenderPipeline.CombineUniforms.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void AppRenderPasses_RunOnlyOnTheMainScreenWithACore()
    {
        var rig = new Rig();
        var dump = new TargetDump(TargetDumpSettings.Disabled, CaptureSettings.Disabled);
        var sw = new ShockwaveSystem();

        var splash = new SplashScene(new MainScene());
        EkEkEiApp.QueueRenderPasses((IRenderQueue)(object)rig.Queue, splash, rig.Pipeline, sw, dump, []);
        var coreless = new MainScene();
        coreless.Enter();
        EkEkEiApp.QueueRenderPasses((IRenderQueue)(object)rig.Queue, coreless, rig.Pipeline, sw, dump, []);

        Assert.Empty(rig.Queue.Calls);
    }

    [Fact]
    public void TargetDump_ReadsBackBaseWarpEchoLevel_AfterThePasses_OnlyAtAPendingTick()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ekekei-target-dump-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (services, stages) = FakeServices.Create();
            var capture = CaptureSettings.Parse(new Hashtable { ["EKEKEI_SHOT_DIR"] = dir, ["EKEKEI_SHOT_TICKS"] = "100" });
            var dump = new TargetDump(TargetDumpSettings.Parse(new Hashtable { ["EKEKEI_DUMP_TARGETS"] = dir }), capture);
            dump.CreateResources(services);

            // One read-back stage per target (a copy stage is usable once per queue; BASE and LEVEL share a size).
            Assert.Equal(new (uint, uint)[] { (1312, 1312), (400, 400), (656, 656), (1312, 1312) }, stages.CopyStageSizes);
            Assert.True(dump.Active);
            Assert.True(dump.Idle);

            var rig = new Rig();
            rig.Pipeline.Queue((IRenderQueue)(object)rig.Queue, FrameWithEverything(), 0, 0, new ShockwaveSystem());
            dump.Rendering((IRenderQueue)(object)rig.Queue, rig.Pipeline, []);
            Assert.DoesNotContain(rig.Queue.Calls, c => c.Method == "CopySurfaceData");

            dump.Rendering((IRenderQueue)(object)rig.Queue, rig.Pipeline, [100]);
            var copies = rig.Queue.Calls.Where(c => c.Method == "CopySurfaceData").ToList();
            Assert.Equal(4, copies.Count);
            for (var i = 0; i < 4; i++)
            {
                Assert.Same(stages.Stages[i], copies[i].Args[0]);
            }

            Assert.Equal(new[] { "BASE", "WARP", "ECHO", "LEVEL" }, copies.Select(c => rig.Role(c.Args[1])).ToArray());
            Assert.Equal("CopySurfaceData", rig.Queue.Calls[^1].Method);
            // Awaiting the four pngs: EKEKEI_SHOT_EXIT waits for them.
            Assert.False(dump.Idle);
            Assert.Equal("BASE_tick_100.png", TargetDump.FileName("BASE", 100));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public void TargetDump_WithoutFrameCapture_CreatesNothing()
    {
        var (services, stages) = FakeServices.Create();
        var dump = new TargetDump(
            TargetDumpSettings.Parse(new Hashtable { ["EKEKEI_DUMP_TARGETS"] = "/tmp/never-created" }),
            CaptureSettings.Parse(new Hashtable { ["EKEKEI_SHOT_TICKS"] = "100" }));

        dump.CreateResources(services);

        Assert.Empty(stages.CopyStageSizes);
        Assert.False(dump.Active);
    }

    /// <summary>One level triangle, one wall triangle, one echo two-tri request; no shockwave.</summary>
    private static DrawList FrameWithEverything()
    {
        var draw = new DrawList();
        draw.AddLevelTriangle(0f, 0f, 10f, 0f, 0f, 10f, EkCore.DepthFloor, 1.0, 1.0, 1.0, 1.0);
        draw.AddWallTri(0f, 0f, 10f, 0f, 0f, 10f, EkCore.DepthWallTri, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);
        draw.AddEchoFloorTwoTris(0, 0, 1, 10, 0, 1, 0, 10, 1, 10, 10, 1, 10, 0, 1, 0, 10, 1);
        return draw;
    }

    /// <summary>A pipeline over fakes, with each fake named for the recorded call strings.</summary>
    private sealed class Rig
    {
        private readonly Dictionary<object, string> _roles = new(ReferenceEqualityComparer.Instance);

        public Rig()
        {
            var baseTarget = Named<IRenderTarget>("BASE");
            var warp = Named<IRenderTarget>("WARP");
            var echo = Named<IRenderTarget>("ECHO");
            var level = Named<IRenderTarget>("LEVEL");
            var shock = Named<ITexture>("shockTex");
            Level = new WorldTriStage(WorldTriProgram.LevelTriangles, 16);
            Shock = new WorldTriStage(WorldTriProgram.ShockQuads, 16);
            Echo = new WorldTriStage(WorldTriProgram.Echo, 16);
            Wall = new WorldTriStage(WorldTriProgram.WallTriangles, 16);
            Pipeline = new RenderPipeline(
                baseTarget, warp, echo, level, shock,
                Level, Named<ICustomVeldridStage>("level"),
                Shock, Named<ICustomVeldridStage>("shock"),
                Echo, Named<ICustomVeldridStage>("echo"),
                Wall, Named<ICustomVeldridStage>("wall"),
                Named<ICustomShaderStage>("combine"));
        }

        public RecordingRenderQueue Queue { get; } = RecordingRenderQueue.Create();

        public RenderPipeline Pipeline { get; }

        public WorldTriStage Level { get; }

        public WorldTriStage Shock { get; }

        public WorldTriStage Echo { get; }

        public WorldTriStage Wall { get; }

        public string[] Run(DrawList draw, ShockwaveSystem? sw = null, double cameraX = 15.0, double cameraY = 15.0)
        {
            Pipeline.Queue((IRenderQueue)(object)Queue, draw, cameraX, cameraY, sw ?? new ShockwaveSystem());
            return Queue.Calls.Select(c => c.Method + "(" + string.Join(",", c.Args.Select(Role)) + ")").ToArray();
        }

        public string Role(object? arg) => arg switch
        {
            null => "-",
            Colour c => string.Create(CultureInfo.InvariantCulture, $"{c.R},{c.G},{c.B},{c.A}"),
            _ when _roles.TryGetValue(arg, out var name) => name,
            _ => arg.ToString() ?? "?",
        };

        private T Named<T>(string name)
            where T : class
        {
            var fake = PlainProxy.Create<T>();
            _roles[fake] = name;
            return fake;
        }
    }
}
