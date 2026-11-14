using System.Numerics;
using System.Runtime.InteropServices;
using Yak2D;

namespace YakFit;

/// <summary>The command line: exactly <c>--backend gl</c> or <c>--backend vulkan</c>.</summary>
public static class FitArguments
{
    public const string Usage = "usage: YakFit --backend gl|vulkan";

    public static bool TryParse(string[] args, out GraphicsApi api, out string error)
    {
        api = GraphicsApi.SystemDefault;
        error = string.Empty;
        if (args.Length != 2 || args[0] != "--backend")
        {
            error = "expected exactly: --backend gl|vulkan";
            return false;
        }

        switch (args[1])
        {
            case "gl":
                api = GraphicsApi.OpenGL;
                return true;
            case "vulkan":
                api = GraphicsApi.Vulkan;
                return true;
            default:
                error = $"unknown backend '{args[1]}' (gl or vulkan)";
                return false;
        }
    }
}

/// <summary>Two vec4s, std140: the data block of both CustomShader stages (Fold2, PingPong).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ShaderParams
{
    public const uint SizeInBytes = 32;

    public Vector4 A;

    public Vector4 B;
}

/// <summary>
/// The fit spike. On one frame a few frames in it queues the four cases into offscreen targets, reads every target
/// back with CreateSurfaceCopyDataStage, compares each against <see cref="CpuReference"/>, prints one line per case
/// and quits. <see cref="ExitCode"/> is 0 only when the requested backend ran and every case passed.
/// </summary>
public sealed class FitApp : IApplication
{
    private const string Case1Draw = "1-draw";
    private const string Case1Veldrid = "1-veldrid";
    private const string Case2 = "2";
    private const string Case3Frame0 = "3-frame0";
    private const string Case3Frame1 = "3-frame1";
    private const string Case4 = "4";

    // Frames rendered before the cases are queued (start-up), and the frames to wait for the readbacks after that.
    private const int RenderFrame = 3;
    private const int TimeoutFrames = 600;

    private const string Fold2BlockName = "Fold2";
    private const string PingPongBlockName = "PingPong";

    private static readonly string[] ReadbackKeys = { Case1Draw, Case1Veldrid, Case2, Case3Frame0, Case3Frame1, Case4 };

    private static readonly ShaderUniformDescription[] Fold2Uniforms =
    {
        new ShaderUniformDescription { Name = "Level", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Noise", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = Fold2BlockName, UniformType = ShaderUniformType.Data, SizeInBytes = ShaderParams.SizeInBytes },
    };

    private static readonly ShaderUniformDescription[] PingPongUniforms =
    {
        new ShaderUniformDescription { Name = "New", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Old", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = PingPongBlockName, UniformType = ShaderUniformType.Data, SizeInBytes = ShaderParams.SizeInBytes },
    };

    private readonly GraphicsApi _requested;
    private readonly object _gate = new();
    private readonly Dictionary<string, RgbaImage> _readbacks = new();
    private readonly Dictionary<string, ISurfaceCopyStage> _copies = new();
    private readonly float[] _worldMatrix = CpuReference.OrthoCameraMatrix(FitScenes.WorldHalf, FitScenes.WorldHalf, FitScenes.Camera);

    private GraphicsApi _actual = GraphicsApi.SystemDefault;
    private int _renderFrames;
    private bool _finished;

    private IRenderTarget _case1DrawTarget = null!;
    private IRenderTarget _case1VeldridTarget = null!;
    private IRenderTarget _case2Target = null!;
    private IRenderTarget _alt0 = null!;
    private IRenderTarget _alt1 = null!;
    private IRenderTarget _case4Target = null!;

    private ITexture _levelTexture = null!;
    private ITexture _noiseTexture = null!;
    private ITexture _newWithBlock = null!;
    private ITexture _newBlank = null!;
    private ITexture _shockTexture = null!;

    private IDrawStage _drawStage = null!;
    private ICamera2D _worldCamera = null!;
    private WorldTriVeldridStage _worldTriangles = null!;
    private ICustomVeldridStage _worldTrianglesStage = null!;
    private WorldTriVeldridStage _shockQuads = null!;
    private ICustomVeldridStage _shockQuadsStage = null!;
    private ICustomShaderStage _fold2 = null!;
    private ICustomShaderStage _pingPong = null!;

    public FitApp(GraphicsApi requested)
    {
        _requested = requested;
    }

    /// <summary>0 when every case passed on the requested backend; 1 otherwise (including a run that never finished).</summary>
    public int ExitCode { get; private set; } = 1;

    public StartupConfig Configure()
    {
        var config = StartupConfig.Default(800, 800, "YakFit", false);
        config.PreferredGraphicsApi = _requested;
        config.AvoidVulkanWherePossible = false;
        return config;
    }

    public void OnStartup()
    {
    }

    public void ProcessMessage(FrameworkMessage msg, IServices yak)
    {
    }

    public bool CreateResources(IServices yak)
    {
        _actual = yak.Backend.GraphicsApi;
        var surfaces = yak.Surfaces;
        var stages = yak.Stages;

        // Every original target is RGBA8 + DEPTH16, LINEAR, CLAMP_TO_EDGE (e_graphics.js:870-1005). yak2d targets carry
        // an R16_UNorm depth attachment; LINEAR is SamplerType.Linear; clamping is done in the shaders.
        _case1DrawTarget = surfaces.CreateRenderTarget(FitScenes.WorldSize, FitScenes.WorldSize, false, SamplerType.Linear, 1);
        _case1VeldridTarget = surfaces.CreateRenderTarget(FitScenes.WorldSize, FitScenes.WorldSize, false, SamplerType.Linear, 1);
        _case2Target = surfaces.CreateRenderTarget(FitScenes.FoldSize, FitScenes.FoldSize, false, SamplerType.Linear, 1);
        _alt0 = surfaces.CreateRenderTarget(FitScenes.AltSize, FitScenes.AltSize, false, SamplerType.Linear, 1);
        _alt1 = surfaces.CreateRenderTarget(FitScenes.AltSize, FitScenes.AltSize, false, SamplerType.Linear, 1);
        _case4Target = surfaces.CreateRenderTarget(FitScenes.WarpSize, FitScenes.WarpSize, false, SamplerType.Linear, 1);

        // Procedural textures, row 0 = top, handed to CreateRgbaFromData with no row flip: 1.3.0 mirrors them on GL.
        _levelTexture = CreateTexture(surfaces, FitScenes.LevelTextureSize, CpuReference.GradientTexture(FitScenes.LevelTextureSize, FitScenes.LevelTextureSize), SamplerType.Linear);
        _noiseTexture = CreateTexture(surfaces, FitScenes.NoiseTextureSize, CpuReference.NoiseTexture(FitScenes.NoiseTextureSize, FitScenes.NoiseTextureSize, FitScenes.NoiseSeed), SamplerType.PointMagLinearMin);
        _newWithBlock = CreateTexture(surfaces, FitScenes.AltSize, BlockBytes(withBlock: true), SamplerType.Linear);
        _newBlank = CreateTexture(surfaces, FitScenes.AltSize, BlockBytes(withBlock: false), SamplerType.Linear);
        // shock.png: MAG NEAREST / MIN LINEAR (e_graphics.js:802-803).
        _shockTexture = CreateTexture(surfaces, FitScenes.ShockTextureSize, CpuReference.ShockStandIn(FitScenes.ShockTextureSize), SamplerType.PointMagLinearMin);

        // Case 1a: the yak2d draw stage with its closest blend state, the world camera's virtual resolution = target.
        _drawStage = stages.CreateDrawStage(true, BlendState.Alpha);
        _worldCamera = yak.Cameras.CreateCamera2D(FitScenes.WorldSize, FitScenes.WorldSize, 1f);
        yak.Cameras.SetCamera2DFocusAndZoom(_worldCamera, FitScenes.Camera, 1f);

        // Case 1b and Case 4: CustomVeldrid stages with the original fixed state.
        _worldTriangles = WorldTriVeldridStage.ForWorldTriangles(FitScenes.WorldTriangles, _worldMatrix);
        _worldTrianglesStage = stages.CreateCustomVeldridStage(_worldTriangles);
        _shockQuads = WorldTriVeldridStage.ForShockQuads(FitScenes.ShockQuads, _worldMatrix);
        _shockQuadsStage = stages.CreateCustomVeldridStage(_shockQuads);

        // Cases 2 and 3: SPIR-V CustomShader stages, BlendState.Override (the blend is folded into the shader).
        _fold2 = stages.CreateCustomShaderStage("fold2", AssetSourceEnum.Embedded, Fold2Uniforms, BlendState.Override, true);
        _pingPong = stages.CreateCustomShaderStage("pingpong", AssetSourceEnum.Embedded, PingPongUniforms, BlendState.Override, true);
        stages.SetCustomShaderUniformValues(_fold2, Fold2BlockName, new ShaderParams
        {
            A = new Vector4(FitScenes.LevelTextureSize, FitScenes.LevelTextureSize, FitScenes.NoiseTextureSize, FitScenes.NoiseTextureSize),
        });
        var shift = FitScenes.AltShiftGl;
        stages.SetCustomShaderUniformValues(_pingPong, PingPongBlockName, new ShaderParams
        {
            A = new Vector4(shift.X, shift.Y, 0f, 0f),
            B = new Vector4(FitScenes.AltSize, FitScenes.AltSize, 0f, 0f),
        });

        // One readback stage per target: a copy stage may be used once per render queue.
        AddCopy(stages, Case1Draw, FitScenes.WorldSize);
        AddCopy(stages, Case1Veldrid, FitScenes.WorldSize);
        AddCopy(stages, Case2, FitScenes.FoldSize);
        AddCopy(stages, Case3Frame0, FitScenes.AltSize);
        AddCopy(stages, Case3Frame1, FitScenes.AltSize);
        AddCopy(stages, Case4, FitScenes.WarpSize);
        return true;
    }

    public bool Update(IServices yak, float secondsSinceLastUpdate)
    {
        if (_finished)
        {
            return false;
        }

        Dictionary<string, RgbaImage> readbacks;
        lock (_gate)
        {
            if (_readbacks.Count < ReadbackKeys.Length)
            {
                if (_renderFrames > RenderFrame + TimeoutFrames)
                {
                    var missing = ReadbackKeys.Where(k => !_readbacks.ContainsKey(k));
                    Console.WriteLine($"FAIL readbacks missing after {TimeoutFrames} frames: {string.Join(", ", missing)}");
                    Finish(false);
                    return false;
                }

                return true;
            }

            readbacks = new Dictionary<string, RgbaImage>(_readbacks);
        }

        Finish(Evaluate(readbacks));
        return false;
    }

    public void PreDrawing(IServices yak, float secondsSinceLastDraw, float secondsSinceLastupdate)
    {
    }

    public void Drawing(IDrawing draw, IFps fps, IInput input, ICoordinateTransforms transforms, float secondsSinceLastDraw, float secondsSinceLastUpdate)
    {
        if (_renderFrames != RenderFrame)
        {
            return;
        }

        // Case 1a: the same triangles, in the same order, as yak2d draw requests (one per triangle, one layer).
        foreach (var tri in FitScenes.WorldTriangles)
        {
            draw.Draw(_drawStage, new DrawRequest
            {
                CoordinateSpace = CoordinateSpace.World,
                FillType = FillType.Coloured,
                Vertices = new[] { ToVertex(tri.V0), ToVertex(tri.V1), ToVertex(tri.V2) },
                Indices = new[] { 0, 1, 2 },
                Colour = new Colour(1f, 1f, 1f, 1f),
                Texture0 = null,
                Texture1 = null,
                TextureWrap0 = TextureCoordinateMode.None,
                TextureWrap1 = TextureCoordinateMode.None,
                Depth = tri.Depth,
                Layer = 0,
            });
        }
    }

    public void Rendering(IRenderQueue q, IRenderTarget windowRenderTarget)
    {
        if (_renderFrames == RenderFrame)
        {
            QueueCases(q);
        }

        _renderFrames++;
    }

    public void Shutdown()
    {
    }

    private static Vertex2D ToVertex(WorldVertex v) => new()
    {
        Position = new Vector2(v.X, v.Y),
        TexCoord0 = Vector2.Zero,
        TexCoord1 = Vector2.Zero,
        TexWeighting = 1f,
        Colour = new Colour(v.Colour.X, v.Colour.Y, v.Colour.Z, v.Colour.W),
    };

    private static Colour ToColour(Vector4 c) => new(c.X, c.Y, c.Z, c.W);

    private static ITexture CreateTexture(ISurfaces surfaces, int size, byte[] rgba, SamplerType sampler) =>
        surfaces.CreateRgbaFromData((uint)size, (uint)size, RgbaImage.FromRgbaBytes(size, size, rgba).Pixels, sampler, false);

    private static byte[] BlockBytes(bool withBlock) => CpuReference.BlockTexture(
        FitScenes.AltSize, FitScenes.AltSize, FitScenes.BlockX, FitScenes.BlockY,
        withBlock ? FitScenes.BlockWidth : 0, withBlock ? FitScenes.BlockHeight : 0,
        FitScenes.BlockColour, FitScenes.BlockBackground);

    private void AddCopy(IStages stages, string key, int size)
    {
        _copies[key] = stages.CreateSurfaceCopyDataStage((uint)size, (uint)size, data => Store(key, data));
    }

    private void Store(string key, TextureData data)
    {
        // The callback may come from the render thread.
        var image = new RgbaImage((int)data.Width, (int)data.Height, data.Pixels);
        lock (_gate)
        {
            _readbacks[key] = image;
        }
    }

    private void QueueCases(IRenderQueue q)
    {
        // Case 1a: yak2d draw stage (LessEqual, BlendState.Alpha).
        q.ClearColour(_case1DrawTarget, ToColour(FitScenes.WorldClear));
        q.ClearDepth(_case1DrawTarget);
        q.Draw(_drawStage, _worldCamera, _case1DrawTarget);

        // Case 1b: CustomVeldrid (Less, SRC_ALPHA/ONE_MINUS_SRC_ALPHA on colour and alpha, no culling).
        q.ClearColour(_case1VeldridTarget, ToColour(FitScenes.WorldClear));
        q.ClearDepth(_case1VeldridTarget);
        q.CustomVeldrid(_worldTrianglesStage, null, null, null, null, _case1VeldridTarget);

        // Case 2: the 2-input full-screen shader; unused slots null.
        q.CustomShader(_fold2, _levelTexture, _noiseTexture, null, null, _case2Target);

        // Case 3: two ALT steps. Step 0 reads alt1 (cleared) and writes alt0; step 1 reads alt0 and writes alt1. Input
        // and output are never the same surface, as RenderQueue.CustomShader requires.
        q.ClearColour(_alt1, ToColour(FitScenes.AltClear));
        q.CustomShader(_pingPong, _newWithBlock, _alt1, null, null, _alt0);
        q.CustomShader(_pingPong, _newBlank, _alt0, null, null, _alt1);

        // Case 4: shock quads into WARP cleared to (0, .5, .5, 1), depth off.
        q.ClearColour(_case4Target, ToColour(FitScenes.WarpClear));
        q.CustomVeldrid(_shockQuadsStage, _shockTexture, null, null, null, _case4Target);

        q.CopySurfaceData(_copies[Case1Draw], _case1DrawTarget);
        q.CopySurfaceData(_copies[Case1Veldrid], _case1VeldridTarget);
        q.CopySurfaceData(_copies[Case2], _case2Target);
        q.CopySurfaceData(_copies[Case3Frame0], _alt0);
        q.CopySurfaceData(_copies[Case3Frame1], _alt1);
        q.CopySurfaceData(_copies[Case4], _case4Target);
    }

    /// <summary>Compares every readback with its reference, prints the report, returns true when all passed.</summary>
    private bool Evaluate(IReadOnlyDictionary<string, RgbaImage> rb)
    {
        var flags = _worldTriangles.BackendFlags;
        Console.WriteLine($"YakFit requested={_requested} actual={_actual} " +
                          $"veldrid(depth01={flags.X}, clipYInverted={flags.Y}, rowsBottomUp={flags.Z})");
        var pass = true;
        if (_actual != _requested)
        {
            Console.WriteLine($"FAIL backend: requested {_requested}, yak2d chose {_actual}");
            pass = false;
        }

        // Case 1.
        var world = CpuReference.RenderWorldTriangles(FitScenes.WorldTriangles, FitScenes.WorldSize, FitScenes.WorldSize, _worldMatrix, FitScenes.WorldClear);
        pass &= Report("CASE 1 draw-stage", world.Image, rb[Case1Draw], world.Care);
        ReportOverlap("CASE 1 draw-stage", world, rb[Case1Draw]);
        pass &= Report("CASE 1 custom-veldrid", world.Image, rb[Case1Veldrid], world.Care);
        ReportOverlap("CASE 1 custom-veldrid", world, rb[Case1Veldrid]);

        // Case 2.
        var level = RgbaImage.FromRgbaBytes(FitScenes.LevelTextureSize, FitScenes.LevelTextureSize, CpuReference.GradientTexture(FitScenes.LevelTextureSize, FitScenes.LevelTextureSize));
        var noise = RgbaImage.FromRgbaBytes(FitScenes.NoiseTextureSize, FitScenes.NoiseTextureSize, CpuReference.NoiseTexture(FitScenes.NoiseTextureSize, FitScenes.NoiseTextureSize, FitScenes.NoiseSeed));
        var fold = CpuReference.RenderFold2(level, noise, FitScenes.FoldSize, FitScenes.FoldSize);
        pass &= Report("CASE 2 fold2-customshader", fold, rb[Case2], null);

        // Case 3.
        var shift = FitScenes.AltShiftGl;
        var newWithBlock = RgbaImage.FromRgbaBytes(FitScenes.AltSize, FitScenes.AltSize, BlockBytes(withBlock: true));
        var newBlank = RgbaImage.FromRgbaBytes(FitScenes.AltSize, FitScenes.AltSize, BlockBytes(withBlock: false));
        var step0 = CpuReference.PingPongStep(newWithBlock, RgbaImage.Filled(FitScenes.AltSize, FitScenes.AltSize, FitScenes.AltClear), shift);
        var step1 = CpuReference.PingPongStep(newBlank, step0, shift);
        pass &= Report("CASE 3 ping-pong frame0", step0, rb[Case3Frame0], null);
        pass &= Report("CASE 3 ping-pong frame1", step1, rb[Case3Frame1], null);
        pass &= ReportDisplacement(rb[Case3Frame0], rb[Case3Frame1], shift);

        // Case 4.
        var shock = RgbaImage.FromRgbaBytes(FitScenes.ShockTextureSize, FitScenes.ShockTextureSize, CpuReference.ShockStandIn(FitScenes.ShockTextureSize));
        var warp = CpuReference.RenderShockQuads(FitScenes.ShockQuads, shock, FitScenes.WarpSize, FitScenes.WarpSize, _worldMatrix, FitScenes.WarpClear);
        pass &= Report("CASE 4 shock-quads-customveldrid", warp.Image, rb[Case4], warp.Care);

        Console.WriteLine(pass ? "RESULT PASS" : "RESULT FAIL");
        return pass;
    }

    private static bool Report(string label, RgbaImage expected, RgbaImage actual, bool[]? care)
    {
        var r = CpuReference.Compare(expected, actual, care);
        var worst = string.Empty;
        if (r.WorstIndex >= 0)
        {
            var x = r.WorstIndex % expected.Width;
            var y = r.WorstIndex / expected.Width;
            worst = $" worst=({x},{y}) expected={Format(expected.Pixels[r.WorstIndex])} actual={Format(actual.Pixels[r.WorstIndex])}";
        }

        Console.WriteLine($"{label} {(r.Pass ? "PASS" : "FAIL")} maxErr={r.MaxError:F5} ({r.MaxError * 255f:F2}/255) " +
                          $"compared={r.Compared} skipped={r.Skipped}{worst}");
        return r.Pass;
    }

    // Which triangle kept the equal-depth overlap (a pixel covered by triangles 0 and 1 only), judged on rgb only so the
    // two alpha models cannot hide the answer. Informational: the full compare above is what passes or fails.
    private static void ReportOverlap(string label, WorldTriangleResult world, RgbaImage actual)
    {
        if (world.ProbeIndex < 0)
        {
            Console.WriteLine($"{label} equal-depth overlap: no probe pixel");
            return;
        }

        var measured = actual.Pixels[world.ProbeIndex];
        var first = world.Image.Pixels[world.ProbeIndex];
        var verdict = CpuReference.WithinTolerance(RgbError(measured, first)) ? "first triangle kept (LESS, first wins)"
            : CpuReference.WithinTolerance(RgbError(measured, world.LaterWinsAtProbe)) ? "later triangle drawn over it (later wins)"
            : "neither triangle's expected colour";
        var x = world.ProbeIndex % actual.Width;
        var y = world.ProbeIndex / actual.Width;
        Console.WriteLine($"{label} equal-depth overlap at ({x},{y}): {verdict}; measured={Format(measured)} " +
                          $"firstWins={Format(first)} laterWins={Format(world.LaterWinsAtProbe)}");
    }

    private static bool ReportDisplacement(RgbaImage frame0, RgbaImage frame1, Vector2 shiftGl)
    {
        var expected = CpuReference.ExpectedDisplacementTopDown(shiftGl, new Vector2(FitScenes.AltSize));
        var c0 = CpuReference.Centroid(frame0, FitScenes.IsBlockPixel);
        var c1 = CpuReference.Centroid(frame1, FitScenes.IsBlockPixel);
        if (c0 is not { } a || c1 is not { } b)
        {
            Console.WriteLine("CASE 3 ping-pong shift FAIL block not found in a readback");
            return false;
        }

        var measured = b - a;
        // Same sign on both axes and within half a pixel of the CPU-expected move.
        var ok = MathF.Sign(measured.X) == MathF.Sign(expected.X) && MathF.Sign(measured.Y) == MathF.Sign(expected.Y)
                 && MathF.Abs(measured.X - expected.X) <= 0.5f && MathF.Abs(measured.Y - expected.Y) <= 0.5f;
        Console.WriteLine($"CASE 3 ping-pong shift {(ok ? "PASS" : "FAIL")} measured=({measured.X:F2},{measured.Y:F2}) " +
                          $"expected=({expected.X:F2},{expected.Y:F2}) px per step (x right, y down; camera moved " +
                          $"{FitScenes.AltCameraDelta.X},{FitScenes.AltCameraDelta.Y} world units, +y up)");
        return ok;
    }

    private static float RgbError(Vector4 a, Vector4 b)
    {
        var d = Vector4.Abs(a - b);
        return MathF.Max(d.X, MathF.Max(d.Y, d.Z));
    }

    private static string Format(Vector4 c) => $"({c.X * 255f:F0},{c.Y * 255f:F0},{c.Z * 255f:F0},{c.W * 255f:F0})";

    private void Finish(bool pass)
    {
        _finished = true;
        ExitCode = pass ? 0 : 1;
        Environment.ExitCode = ExitCode;
    }
}
