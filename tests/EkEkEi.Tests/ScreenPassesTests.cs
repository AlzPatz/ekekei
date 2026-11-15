using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Yak2D;
using EkEkEi.Game;
using EkEkEi.Graphics;
using EkEkEi.Scenes;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// <see cref="ScreenPasses"/> (passes 5-7) and its ping-pong clock <see cref="AltFeedback"/> with yak2d replaced by the
/// recording fakes of CaptureWiringTests (<see cref="RecordingRenderQueue"/>, <see cref="PlainProxy"/>) and
/// <see cref="RecordingYak"/> below; the shader sources; the app's main-screen gate; <see cref="NoiseSettings"/>. No GPU.
/// </summary>
public class ScreenPassesTests
{
    [Fact]
    public void FirstFrame_ClearsAltRead_ThenAltWarpPost_InRenderOrder()
    {
        var rig = new Rig();

        var calls = rig.Render(tick: 95, camX: 15.0, camY: 15.0);

        Assert.Equal(new[]
        {
            "ClearColour(ALT1,0,0,0,0)",
            "CustomShader(alt,LEVEL,ALT1,-,-,ALT0)",
            "CustomShader(warp,ALT0,WARP,-,-,OFFS)",
            "CustomShader(post,OFFS,noise,-,-,outRT)",
        }, calls);
    }

    [Fact]
    public void LaterFrames_DoNotClear_AndSwapTheAltHalves()
    {
        var rig = new Rig();
        rig.Render(95, 15.0, 15.0);

        var calls = rig.Render(96, 15.0, 15.0);

        Assert.Equal(new[]
        {
            "CustomShader(alt,LEVEL,ALT0,-,-,ALT1)",
            "CustomShader(warp,ALT1,WARP,-,-,OFFS)",
            "CustomShader(post,OFFS,noise,-,-,outRT)",
        }, calls);
    }

    [Fact]
    public void OverFourRenders_AltPrevAndCurAreNeverTheSameSurface_AndAlternate_AndOffsReadsTheAltWrittenThatFrame()
    {
        var rig = new Rig();
        var writes = new List<IRenderTarget>();

        for (var tick = 95; tick < 99; tick++)
        {
            var start = rig.Queue.Calls.Count;
            rig.Render(tick, 15.0 + tick, 15.0);
            var frame = rig.Queue.Calls.Skip(start).Where(c => c.Method == "CustomShader").ToList();
            Assert.Equal(3, frame.Count);

            var alt = frame[0];
            Assert.Same(rig.AltStage, alt.Args[0]);
            var read = (IRenderTarget)alt.Args[2]!;
            var write = (IRenderTarget)alt.Args[5]!;
            Assert.NotSame(read, write);
            Assert.Contains(read, rig.AltTargets);
            Assert.Contains(write, rig.AltTargets);
            Assert.Same(rig.Level, alt.Args[1]);

            // OFFS reads the ALT half written this frame.
            var warp = frame[1];
            Assert.Same(rig.WarpStage, warp.Args[0]);
            Assert.Same(write, warp.Args[1]);
            Assert.Same(rig.Offs, warp.Args[5]);
            Assert.Same(rig.Offs, frame[2].Args[1]);

            // yak2d's CheckForDuplicatedSurfaces: no surface twice in one CustomShader call.
            foreach (var call in frame)
            {
                var surfaces = call.Args.Skip(1).Where(a => a is not null).ToList();
                Assert.Equal(surfaces.Count, surfaces.Distinct(ReferenceEqualityComparer.Instance).Count());
            }

            writes.Add(write);
        }

        Assert.Equal(new[] { rig.Alt0, rig.Alt1, rig.Alt0, rig.Alt1 }, writes);
    }

    [Fact]
    public void ReRenderAtTheSameTick_RepeatsTheIndicesAndShift_WithoutFlipping()
    {
        var rig = new Rig();
        rig.Render(95, 15.0, 15.0);
        var first = rig.Render(96, 19.0, 13.0);
        var firstShift = rig.LastAltShift();
        var ping = rig.Passes.Feedback.Ping;

        // k = 0: the same step rendered again (the camera is the same step's).
        var again = rig.Render(96, 19.0, 13.0);

        Assert.Equal(first, again);
        Assert.Equal(firstShift, rig.LastAltShift());
        Assert.Equal(ping, rig.Passes.Feedback.Ping);

        // The next step flips.
        var next = rig.Render(97, 19.0, 13.0);
        Assert.Equal("CustomShader(alt,LEVEL,ALT1,-,-,ALT0)", next[0]);
    }

    [Fact]
    public void ReRenderOfTheFirstStep_DoesNotClearAgain()
    {
        var rig = new Rig();
        rig.Render(95, 15.0, 15.0);

        var again = rig.Render(95, 15.0, 15.0);

        Assert.Equal(new[]
        {
            "CustomShader(alt,LEVEL,ALT1,-,-,ALT0)",
            "CustomShader(warp,ALT0,WARP,-,-,OFFS)",
            "CustomShader(post,OFFS,noise,-,-,outRT)",
        }, again);
        Assert.Single(rig.Queue.Calls, c => c.Method == "ClearColour");
    }

    [Fact]
    public void AltShift_UsesTheRenderSideCameraLast_StartingAtZero()
    {
        var rig = new Rig();

        rig.Render(95, 15.0, 15.0);
        // camera_last starts at (0, 0) (e_graphics.js:103-104).
        Assert.Equal(new Vector4((float)(15.0 / 1312.0), (float)(15.0 / 1312.0), 0f, 0f), rig.LastAltShift());

        rig.Render(96, 19.0, 15.0);
        Assert.Equal(new Vector4((float)(4.0 / 1312.0), 0f, 0f, 0f), rig.LastAltShift());

        rig.Render(97, 19.0, 11.0);
        Assert.Equal(new Vector4(0f, (float)(-4.0 / 1312.0), 0f, 0f), rig.LastAltShift());
        Assert.Equal((19.0, 11.0), rig.Passes.Feedback.CameraLast);
    }

    [Fact]
    public void PpBlock_IsPpTimeAndBlur()
    {
        var rig = new Rig();

        rig.Render(95, 15.0, 15.0, ppTime: 0.15833333333333338);

        var pp = rig.Yak.Calls.Last(c => c.Method == "SetCustomShaderUniformValues" && Equals(c.Args[1], ScreenPasses.PpBlockName));
        Assert.Same(rig.PostStage, pp.Args[0]);
        Assert.Equal(new Vector4((float)0.15833333333333338, 0.6f, 0f, 0f), ((PpUniforms)pp.Args[2]!).Params);
    }

    [Fact]
    public void AltFeedback_AdvancesOncePerStep_ClearsOnlyFirst_AndAStallAdvancesOnce()
    {
        var clock = new AltFeedback();
        Assert.Equal(0, clock.Ping);
        Assert.Equal((0.0, 0.0), clock.CameraLast);

        var s0 = clock.Next(95, 15.0, 15.0);
        Assert.Equal(new AltStep(0, 1, 15.0 / 1312.0, 15.0 / 1312.0, true), s0);
        Assert.Equal(1, clock.Ping);

        var repeat = clock.Next(95, 15.0, 15.0);
        Assert.Equal(s0 with { ClearReadFirst = false }, repeat);
        Assert.Equal(1, clock.Ping);

        var s1 = clock.Next(96, 15.0, 15.0);
        Assert.Equal(new AltStep(1, 0, 0.0, 0.0, false), s1);

        // A stall of two steps (k = 2) still advances once.
        var s2 = clock.Next(98, 23.0, 15.0);
        Assert.Equal(new AltStep(0, 1, 8.0 / 1312.0, 0.0, false), s2);
        Assert.Equal(1, clock.Ping);
        Assert.Equal((23.0, 15.0), clock.CameraLast);
    }

    [Fact]
    public void QueueBeforeAnyPreDrawing_QueuesNothing()
    {
        var rig = new Rig();

        rig.Passes.Queue((IRenderQueue)(object)rig.Queue, rig.Level, rig.Warp, rig.Noise, rig.OutRT);

        Assert.Empty(rig.Queue.Calls);
    }

    [Fact]
    public void Constructor_RefusesTheSameAltSurfaceTwice()
    {
        var alt = PlainProxy.Create<IRenderTarget>();

        Assert.Throws<ArgumentException>(() => new ScreenPasses(
            alt, alt, PlainProxy.Create<IRenderTarget>(),
            PlainProxy.Create<ICustomShaderStage>(), PlainProxy.Create<ICustomShaderStage>(), PlainProxy.Create<ICustomShaderStage>()));
    }

    [Fact]
    public void Create_MakesTwoAlt1312sAndAnOffs800_LinearNotAutoCleared_AndThreeOverrideSpirvEmbeddedShaders()
    {
        var (services, surfaces, stages) = RecordingYak.CreateServices();

        var passes = ScreenPasses.Create(services);

        var targets = surfaces.Calls.Where(c => c.Method == "CreateRenderTarget").ToList();
        Assert.Equal(new (uint, uint)[] { (1312, 1312), (1312, 1312), (800, 800) }, targets.Select(c => ((uint)c.Args[0]!, (uint)c.Args[1]!)).ToArray());
        Assert.All(targets, c =>
        {
            Assert.False((bool)c.Args[2]!);
            Assert.Equal(SamplerType.Linear, (SamplerType)c.Args[3]!);
        });
        Assert.NotSame(passes.Alt[0], passes.Alt[1]);

        var shaders = stages.Calls.Where(c => c.Method == "CreateCustomShaderStage").ToList();
        Assert.Equal(new[] { "altBlend", "warpView", "postProcess" }, shaders.Select(c => (string)c.Args[0]!).ToArray());
        Assert.All(shaders, c =>
        {
            Assert.Equal(AssetSourceEnum.Embedded, (AssetSourceEnum)c.Args[1]!);
            Assert.Equal(BlendState.Override, (BlendState)c.Args[3]!);
            Assert.True((bool)c.Args[4]!);
        });
        Assert.Same(ScreenPasses.AltUniformDescriptions, shaders[0].Args[2]);
        Assert.Same(ScreenPasses.WarpUniformDescriptions, shaders[1].Args[2]);
        Assert.Same(ScreenPasses.PostUniformDescriptions, shaders[2].Args[2]);
    }

    [Fact]
    public void UniformBlocks_AreOneVec4Each()
    {
        Assert.Equal(AltUniforms.SizeInBytes, Marshal.SizeOf<AltUniforms>());
        Assert.Equal(PpUniforms.SizeInBytes, Marshal.SizeOf<PpUniforms>());
        Assert.Equal(16, AltUniforms.SizeInBytes);
        Assert.Equal(16, PpUniforms.SizeInBytes);
        Assert.Equal(new[] { "New", "Old", "Alt" }, ScreenPasses.AltUniformDescriptions.Select(u => u.Name).ToArray());
        Assert.Equal(new[] { "Alt", "Warp" }, ScreenPasses.WarpUniformDescriptions.Select(u => u.Name).ToArray());
        Assert.Equal(new[] { "Game", "Noise", "Pp" }, ScreenPasses.PostUniformDescriptions.Select(u => u.Name).ToArray());
    }

    [Theory]
    [InlineData(ScreenPasses.AltShaderName, "New", "Old")]
    [InlineData(ScreenPasses.WarpShaderName, "Alt", "Warp")]
    [InlineData(ScreenPasses.PostShaderName, "Game", "Noise")]
    public void Shaders_AreEmbedded_WithPerSetBindings_TheRowsDefine_AndTheClamp(string shader, string tex0, string tex1)
    {
        var source = ShaderSource(shader);

        Assert.StartsWith("#version 450", source);
        Assert.Contains($"layout(set = 0, binding = 0) uniform texture2D Texture_{tex0};", source);
        Assert.Contains($"layout(set = 0, binding = 1) uniform sampler Sampler_{tex0};", source);
        Assert.Contains($"layout(set = 1, binding = 0) uniform texture2D Texture_{tex1};", source);
        Assert.Contains($"layout(set = 1, binding = 1) uniform sampler Sampler_{tex1};", source);
        Assert.Contains("#if YAK2D_TEXTURE_ROWS_BOTTOM_UP", source);
        Assert.Contains("vec2 ClampToEdge(vec2 uv, vec2 size)", source);
    }

    [Fact]
    public void Shaders_NegateTheGlShiftsY_AndUseTheOriginalConstants()
    {
        var alt = ShaderSource(ScreenPasses.AltShaderName);
        Assert.Contains("layout(set = 2, binding = 0) uniform Alt", alt);
        Assert.Contains("vec2 coord = t + vec2(Shift.x, -Shift.y);", alt);
        Assert.Contains("c = (0.8 * newColour) + (0.93 * oldColour);", alt);
        Assert.Contains("fragColor = vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a);", alt);

        var warp = ShaderSource(ScreenPasses.WarpShaderName);
        Assert.Contains("const float WarpFactor = 0.02;", warp);
        Assert.Contains("const float ViewBorderUv = 256.0 / 1312.0;", warp);
        Assert.Contains("vec2(shift.x, -shift.y)", warp);
        Assert.Contains("fragColor = vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a);", warp);

        var post = ShaderSource(ScreenPasses.PostShaderName);
        Assert.Contains("layout(set = 2, binding = 0) uniform Pp", post);
        Assert.Contains("vec2 MirrorRepeat(vec2 u)", post);
        Assert.Contains("const float GameSize = 800.0;", post);
        Assert.Contains("col *= blur / 8.0;", post);
        Assert.Contains("fragColor = vec4(c.rgb * c.a, 1.0);", post);
        // Eight taps, no centre tap.
        Assert.Equal(8, CountOf(post, "col += Tap(t, "));
        Assert.DoesNotContain("Tap(t, 0.0, 0.0)", post);
    }

    [Fact]
    public void AppScreenPasses_RunOnlyOnTheMainScreenWithACore()
    {
        var rig = new Rig();
        var pipeline = PipelineOverFakes(rig);
        var (services, _, stages) = RecordingYak.CreateServices();
        var graphics = new GraphicsState();

        var splash = new SplashScene(new MainScene());
        var coreless = new MainScene();
        coreless.Enter();
        foreach (var scene in new IScene[] { splash, coreless })
        {
            EkEkEiApp.PreDrawScreenPasses(services.Stages, scene, rig.Passes, 95, graphics);
            EkEkEiApp.QueueScreenPasses((IRenderQueue)(object)rig.Queue, scene, pipeline, rig.Passes, rig.Noise, rig.OutRT);
        }

        Assert.Empty(rig.Queue.Calls);
        Assert.Empty(stages.Calls);
        Assert.Null(rig.Passes.CurrentStep);
        Assert.Equal(0, rig.Passes.Feedback.Ping);

        var main = new MainScene(() => new EkCore(GeometryTestData.LoadTest03()));
        main.Enter();
        graphics.PpTime = 0.25;
        EkEkEiApp.PreDrawScreenPasses(services.Stages, main, rig.Passes, 95, graphics);
        EkEkEiApp.QueueScreenPasses((IRenderQueue)(object)rig.Queue, main, pipeline, rig.Passes, rig.Noise, rig.OutRT);

        // The pipeline's LEVEL and WARP feed the passes; the post-process writes outRT.
        var shaders = rig.Queue.Calls.Where(c => c.Method == "CustomShader").ToList();
        Assert.Equal(3, shaders.Count);
        Assert.Same(pipeline.Level, shaders[0].Args[1]);
        Assert.Same(pipeline.Warp, shaders[1].Args[2]);
        Assert.Same(rig.OutRT, shaders[2].Args[5]);
        var pp = stages.Calls.Single(c => c.Method == "SetCustomShaderUniformValues" && Equals(c.Args[1], ScreenPasses.PpBlockName));
        Assert.Equal(0.25f, ((PpUniforms)pp.Args[2]!).Params.X);
    }

    [Fact]
    public void NoiseSettings_OnlyExactlyZeroTurnsTheStaticOff()
    {
        Assert.Equal("EKEKEI_NOISE", NoiseSettings.Key);
        Assert.True(NoiseSettings.Parse(new Hashtable()).Enabled);
        Assert.False(NoiseSettings.Parse(new Hashtable { ["EKEKEI_NOISE"] = "0" }).Enabled);
        Assert.False(NoiseSettings.Parse(new Hashtable { ["EKEKEI_NOISE"] = " 0 " }).Enabled);
        foreach (var value in new[] { "", "1", "00", "off", "false", "0.0" })
        {
            Assert.True(NoiseSettings.Parse(new Hashtable { ["EKEKEI_NOISE"] = value }).Enabled, value);
        }
    }

    [Fact]
    public void Readme_DocumentsEkekeiNoise()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "README.md"));

        Assert.Contains("| `EKEKEI_NOISE` |", readme);
    }

    private static string ShaderSource(string name)
    {
        var assembly = typeof(ScreenPasses).Assembly;
        var resource = $"EkEkEi.Shaders.{name}.glsl";
        Assert.Contains(resource, assembly.GetManifestResourceNames());
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    private static int CountOf(string source, string needle)
    {
        var count = 0;
        for (var i = source.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = source.IndexOf(needle, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>A <see cref="RenderPipeline"/> over fakes whose LEVEL is the rig's.</summary>
    private static RenderPipeline PipelineOverFakes(Rig rig) => new(
        PlainProxy.Create<IRenderTarget>(), rig.Warp, PlainProxy.Create<IRenderTarget>(), rig.Level, PlainProxy.Create<ITexture>(),
        new WorldTriStage(WorldTriProgram.LevelTriangles, 16), PlainProxy.Create<ICustomVeldridStage>(),
        new WorldTriStage(WorldTriProgram.ShockQuads, 16), PlainProxy.Create<ICustomVeldridStage>(),
        new WorldTriStage(WorldTriProgram.Echo, 16), PlainProxy.Create<ICustomVeldridStage>(),
        new WorldTriStage(WorldTriProgram.WallTriangles, 16), PlainProxy.Create<ICustomVeldridStage>(),
        PlainProxy.Create<ICustomShaderStage>());

    /// <summary>The passes over named fakes, rendered with a recording queue and a recording <see cref="IStages"/>.</summary>
    private sealed class Rig
    {
        private readonly Dictionary<object, string> _roles = new(ReferenceEqualityComparer.Instance);
        private readonly IStages _stages;

        public Rig()
        {
            Alt0 = Named<IRenderTarget>("ALT0");
            Alt1 = Named<IRenderTarget>("ALT1");
            Offs = Named<IRenderTarget>("OFFS");
            Level = Named<IRenderTarget>("LEVEL");
            Warp = Named<IRenderTarget>("WARP");
            OutRT = Named<IRenderTarget>("outRT");
            Noise = Named<ITexture>("noise");
            AltStage = Named<ICustomShaderStage>("alt");
            WarpStage = Named<ICustomShaderStage>("warp");
            PostStage = Named<ICustomShaderStage>("post");
            Passes = new ScreenPasses(Alt0, Alt1, Offs, AltStage, WarpStage, PostStage);
            var (stages, recorder) = RecordingYak.Create<IStages>();
            _stages = stages;
            Yak = recorder;
        }

        public RecordingRenderQueue Queue { get; } = RecordingRenderQueue.Create();

        public RecordingYak Yak { get; }

        public ScreenPasses Passes { get; }

        public IRenderTarget Alt0 { get; }

        public IRenderTarget Alt1 { get; }

        public IRenderTarget[] AltTargets => new[] { Alt0, Alt1 };

        public IRenderTarget Offs { get; }

        public IRenderTarget Level { get; }

        public IRenderTarget Warp { get; }

        public IRenderTarget OutRT { get; }

        public ITexture Noise { get; }

        public ICustomShaderStage AltStage { get; }

        public ICustomShaderStage WarpStage { get; }

        public ICustomShaderStage PostStage { get; }

        /// <summary>One frame: PreDrawing then Queue; returns this frame's queue calls as strings.</summary>
        public string[] Render(int tick, double camX, double camY, double ppTime = 0.1)
        {
            var start = Queue.Calls.Count;
            Passes.PreDrawing(_stages, tick, camX, camY, ppTime);
            Passes.Queue((IRenderQueue)(object)Queue, Level, Warp, Noise, OutRT);
            return Queue.Calls.Skip(start).Select(c => c.Method + "(" + string.Join(",", c.Args.Select(Role)) + ")").ToArray();
        }

        /// <summary>The Shift of the last Alt block set.</summary>
        public Vector4 LastAltShift()
        {
            var call = Yak.Calls.Last(c => c.Method == "SetCustomShaderUniformValues" && Equals(c.Args[1], ScreenPasses.AltBlockName));
            Assert.Same(AltStage, call.Args[0]);
            return ((AltUniforms)call.Args[2]!).Shift;
        }

        private string Role(object? arg) => arg switch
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

/// <summary>
/// An interface fake (<see cref="IStages"/>, <see cref="ISurfaces"/>) that records every call's method name and arguments,
/// returns a fresh <see cref="PlainProxy"/> for the surfaces and custom shader stages it is asked to create, and its
/// type's default otherwise.
/// </summary>
public class RecordingYak : DispatchProxy
{
    public List<(string Method, object?[] Args)> Calls { get; } = new();

    public static (T Proxy, RecordingYak Recorder) Create<T>()
        where T : class
    {
        var proxy = DispatchProxy.Create<T, RecordingYak>();
        return (proxy, (RecordingYak)(object)proxy);
    }

    /// <summary>An <see cref="IServices"/> whose Surfaces and Stages are recording fakes.</summary>
    public static (IServices Services, RecordingYak Surfaces, RecordingYak Stages) CreateServices()
    {
        var (surfaces, surfacesRecorder) = Create<ISurfaces>();
        var (stages, stagesRecorder) = Create<IStages>();
        var services = DispatchProxy.Create<IServices, ServicesProxy>();
        var proxy = (ServicesProxy)(object)services;
        proxy.Surfaces = surfaces;
        proxy.Stages = stages;
        return (services, surfacesRecorder, stagesRecorder);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add((targetMethod!.Name, args ?? Array.Empty<object?>()));
        return targetMethod.Name switch
        {
            "CreateRenderTarget" => PlainProxy.Create<IRenderTarget>(),
            "CreateCustomShaderStage" => PlainProxy.Create<ICustomShaderStage>(),
            _ => PlainProxy.Default(targetMethod),
        };
    }

    /// <summary>An <see cref="IServices"/> fake returning the given Surfaces and Stages.</summary>
    public class ServicesProxy : DispatchProxy
    {
        public ISurfaces Surfaces { get; set; } = null!;

        public IStages Stages { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
        {
            "get_Surfaces" => Surfaces,
            "get_Stages" => Stages,
            _ => PlainProxy.Default(targetMethod),
        };
    }
}
