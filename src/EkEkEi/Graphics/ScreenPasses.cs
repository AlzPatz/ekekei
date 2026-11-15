using System.Numerics;
using System.Runtime.InteropServices;
using Yak2D;

namespace EkEkEi.Graphics;

/// <summary>
/// The ALT shader's uniform block <c>Alt</c> (<c>Shaders/altBlend.glsl</c>): one vec4, std140, 16 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AltUniforms
{
    /// <summary>The block's size in bytes; ScreenPassesTests checks it against Marshal.SizeOf.</summary>
    public const int SizeInBytes = 16;

    /// <summary>(uShift.x, uShift.y, 0, 0), GL bottom-up uv (<see cref="ScreenPassMath.AltShift"/>).</summary>
    public Vector4 Shift;

    public static AltUniforms From(AltStep step) =>
        new() { Shift = new Vector4((float)step.ShiftX, (float)step.ShiftY, 0f, 0f) };
}

/// <summary>
/// The post-process shader's uniform block <c>Pp</c> (<c>Shaders/postProcess.glsl</c>): one vec4, std140, 16 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PpUniforms
{
    /// <summary>The block's size in bytes; ScreenPassesTests checks it against Marshal.SizeOf.</summary>
    public const int SizeInBytes = 16;

    /// <summary>(params.time = pp_time, params.blur = <see cref="ScreenPassMath.Blur"/>, 0, 0) (e_graphics.js:1599-1600).</summary>
    public Vector4 Params;

    public static PpUniforms From(double ppTime) =>
        new() { Params = new Vector4((float)ppTime, (float)ScreenPassMath.Blur, 0f, 0f) };
}

/// <summary>
/// Passes 5-7 of the original <c>graphicsObject.render</c> (<c>legacy/altplayground.xyz/js/engine/e_graphics.js:1312-1333</c>),
/// after <see cref="RenderPipeline"/>'s passes 1-4b: the ALT feedback blend (<c>render_BlendLastLevelFrameWithNew</c>,
/// :1522-1554) into the ping-pong ALT[2], the warp view section (<c>render_WarpViewSection</c>, :1556-1590) into OFFS,
/// and the post-process (<c>render_PostProcess</c>, :1592-1618) into the 800×800 game picture. Each pass is a 2-input
/// full-screen CustomShader with BlendState.Override and the blend folded into the shader (spikes/YakFit/FIT.md rows
/// 5-7, "Stage per pass"). CPU twin: <see cref="ScreenPassMath"/>; the ping-pong clock: <see cref="AltFeedback"/>.
/// </summary>
public sealed class ScreenPasses
{
    /// <summary>The ALT blend CustomShader, embedded as Shaders/altBlend.glsl.</summary>
    public const string AltShaderName = "altBlend";

    /// <summary>The warp view section CustomShader, embedded as Shaders/warpView.glsl.</summary>
    public const string WarpShaderName = "warpView";

    /// <summary>The post-process CustomShader, embedded as Shaders/postProcess.glsl.</summary>
    public const string PostShaderName = "postProcess";

    /// <summary>The ALT shader's data block name.</summary>
    public const string AltBlockName = "Alt";

    /// <summary>The post-process shader's data block name.</summary>
    public const string PpBlockName = "Pp";

    /// <summary>LEVEL (t0, New), ALT[read] (t1, Old), then the shift block.</summary>
    public static readonly ShaderUniformDescription[] AltUniformDescriptions =
    {
        new ShaderUniformDescription { Name = "New", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Old", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = AltBlockName, UniformType = ShaderUniformType.Data, SizeInBytes = AltUniforms.SizeInBytes },
    };

    /// <summary>ALT[write] (t0) and WARP (t1).</summary>
    public static readonly ShaderUniformDescription[] WarpUniformDescriptions =
    {
        new ShaderUniformDescription { Name = "Alt", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Warp", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
    };

    /// <summary>OFFS (t0, Game), the noise (t1), then the params block.</summary>
    public static readonly ShaderUniformDescription[] PostUniformDescriptions =
    {
        new ShaderUniformDescription { Name = "Game", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = "Noise", UniformType = ShaderUniformType.Texture, SizeInBytes = 0 },
        new ShaderUniformDescription { Name = PpBlockName, UniformType = ShaderUniformType.Data, SizeInBytes = PpUniforms.SizeInBytes },
    };

    /// <summary>The ALT targets start as zeros (e_graphics.js:937-960, Q17): the first frame's ALT_prev.</summary>
    public static readonly Colour ClearZero = new(0f, 0f, 0f, 0f);

    private readonly IRenderTarget[] _alt;
    private readonly ICustomShaderStage _altStage;
    private readonly ICustomShaderStage _warpStage;
    private readonly ICustomShaderStage _postStage;
    private AltStep? _step;

    /// <summary>
    /// The passes over already created targets and stages (the tests pass fakes). <paramref name="alt0"/> and
    /// <paramref name="alt1"/> must be different surfaces.
    /// </summary>
    public ScreenPasses(
        IRenderTarget alt0, IRenderTarget alt1, IRenderTarget offs,
        ICustomShaderStage altStage, ICustomShaderStage warpStage, ICustomShaderStage postStage)
    {
        if (ReferenceEquals(alt0, alt1))
        {
            throw new ArgumentException("The two ALT targets must be different surfaces.", nameof(alt1));
        }

        _alt = new[] { alt0, alt1 };
        Offs = offs;
        _altStage = altStage;
        _warpStage = warpStage;
        _postStage = postStage;
    }

    /// <summary>ALT[0] and ALT[1], 1312² (e_graphics.js:937-960).</summary>
    public IReadOnlyList<IRenderTarget> Alt => _alt;

    /// <summary>OFFS 800² (e_graphics.js:918-935).</summary>
    public IRenderTarget Offs { get; }

    /// <summary>The ping-pong clock.</summary>
    public AltFeedback Feedback { get; } = new();

    /// <summary>The ALT pass of this frame (set by <see cref="PreDrawing"/>), null before the first.</summary>
    public AltStep? CurrentStep => _step;

    /// <summary>
    /// Creates the targets and stages. ALT and OFFS are RGBA8, LINEAR and CLAMP_TO_EDGE in the original
    /// (e_graphics.js:918-960): SamplerType.Linear, the clamp done in the shaders. None is auto-cleared: ALT must keep
    /// last frame's picture for the feedback.
    /// </summary>
    public static ScreenPasses Create(IServices services)
    {
        var surfaces = services.Surfaces;
        var stages = services.Stages;

        IRenderTarget Target(int size) => surfaces.CreateRenderTarget((uint)size, (uint)size, false, SamplerType.Linear, 1);

        ICustomShaderStage Shader(string name, ShaderUniformDescription[] uniforms) =>
            stages.CreateCustomShaderStage(name, AssetSourceEnum.Embedded, uniforms, BlendState.Override, true);

        return new ScreenPasses(
            Target(ScreenPassMath.AltSize), Target(ScreenPassMath.AltSize), Target(ScreenPassMath.OffsSize),
            Shader(AltShaderName, AltUniformDescriptions),
            Shader(WarpShaderName, WarpUniformDescriptions),
            Shader(PostShaderName, PostUniformDescriptions));
    }

    /// <summary>
    /// The frame's ALT pass for step <paramref name="tick"/> (<c>GameLoop.Tick</c>) with the camera at
    /// (<paramref name="camX"/>, <paramref name="camY"/>) (<see cref="AltFeedback.Next"/>), and both data blocks: the
    /// shift and (pp_time = <paramref name="ppTime"/>, blur).
    /// </summary>
    public void PreDrawing(IStages stages, int tick, double camX, double camY, double ppTime)
    {
        var step = Feedback.Next(tick, camX, camY);
        _step = step;
        stages.SetCustomShaderUniformValues(_altStage, AltBlockName, AltUniforms.From(step));
        stages.SetCustomShaderUniformValues(_postStage, PpBlockName, PpUniforms.From(ppTime));
    }

    /// <summary>
    /// Passes 5-7 in <c>render</c>'s order (e_graphics.js:1312-1318): (first frame only) clear ALT[read] to zeros; ALT
    /// blend LEVEL + ALT[read] → ALT[write]; warp view ALT[write] + WARP → OFFS; post-process OFFS + noise →
    /// <paramref name="outRT"/>. Nothing is queued before the first <see cref="PreDrawing"/>.
    /// </summary>
    public void Queue(IRenderQueue q, IRenderTarget level, IRenderTarget warp, ITexture noise, IRenderTarget outRT)
    {
        if (_step is not { } step)
        {
            return;
        }

        var write = _alt[step.Write];
        var read = _alt[step.Read];

        if (step.ClearReadFirst)
        {
            q.ClearColour(read, ClearZero);
        }

        q.CustomShader(_altStage, level, read, null, null, write);
        q.CustomShader(_warpStage, write, warp, null, null, Offs);
        q.CustomShader(_postStage, Offs, noise, null, null, outRT);
    }
}
