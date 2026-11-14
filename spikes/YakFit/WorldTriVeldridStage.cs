using System.Numerics;
using System.Text;
using NeoVeldrid;
using NeoVeldrid.Sdl2;
using NeoVeldrid.SPIRV;
using NeoVeldrid.Utilities;
using Yak2D;

namespace YakFit;

/// <summary>Which of the two original programs a <see cref="WorldTriVeldridStage"/> draws.</summary>
public enum VeldridProgram
{
    /// <summary>Case 1: levelGeometry.vert / debugtriworld: per-vertex-coloured world triangles, depth LESS.</summary>
    WorldTriangles,

    /// <summary>Case 4: shockwave.vert / shockwave.frag: textured world quads with per-vertex intensity, depth off.</summary>
    ShockQuads,
}

/// <summary>
/// A yak2d CustomVeldrid stage that reproduces the original WebGL fixed state where the yak2d draw stage cannot:
/// depth test LESS (yak2d draw pipelines use LessEqual, Yak2D.Graphics/Pipelines/PipelineFactory.cs:54) with depth
/// writes, blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA) on colour AND alpha (yak2d's BlendState.Alpha gives
/// a = Sa + Da(1 − Sa)), and no face culling (e_graphics.js:462-466). The camera matrix is the gl-matrix one
/// (<see cref="CpuReference.OrthoCameraMatrix"/>), applied exactly as the original vertex shaders do; the backend
/// differences (clip-space depth range and y direction, texture row order) are corrected after it.
/// Shaders are GLSL 450 compiled at run time by NeoVeldrid.SPIRV (CreateFromSpirv), as yak2d's SPIR-V custom shaders are.
/// </summary>
public sealed class WorldTriVeldridStage : CustomVeldridBase
{
    // Uniform block "Camera": mat4 Mvp (64 bytes) + vec4 Flags (16 bytes), std140.
    private const uint CameraBlockSizeInBytes = 80;

    private const string WorldTriangleVertexShader = @"#version 450
// levelGeometry.vert / debugtriworld.vert
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;    // gl-matrix ortho * rotateZ * translate, column major as uniformMatrix4fv uploads it (e_graphics.js:1408)
    vec4 Flags;  // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
};
layout(location = 0) in vec3 Position;
layout(location = 1) in vec4 Colour;
layout(location = 0) out vec4 fsin_Colour;
void main()
{
    fsin_Colour = Colour;
    vec4 p = Mvp * vec4(Position.x, Position.y, -Position.z, 1.0); // levelGeometry.vert:11: z = -depth
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }               // GL clip z [-w, w] to this backend's [0, w]
    if (Flags.y > 0.5) { p.y = -p.y; }                             // keep NDC +y at the readback's top row
    gl_Position = p;
}";

    private const string WorldTriangleFragmentShader = @"#version 450
layout(location = 0) in vec4 fsin_Colour;
layout(location = 0) out vec4 fsout_Colour;
void main()
{
    fsout_Colour = fsin_Colour;
}";

    private const string ShockVertexShader = @"#version 450
// shockwave.vert
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;
    vec4 Flags;  // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
};
layout(location = 0) in vec2 Position;
layout(location = 1) in vec2 TexCoord;
layout(location = 2) in float Intensity;
layout(location = 0) out vec2 fsin_TexCoord;
layout(location = 1) out float fsin_Intensity;
void main()
{
    // aTexCoord is GL bottom-up (v = 1 is the image's top row, UNPACK_FLIP_Y, e_graphics.js:459). Where this backend
    // stores rows top-down, flip it (the same correction as YAK2D_TEXTURE_ROWS_BOTTOM_UP, done by hand here).
    vec2 uv = TexCoord;
    if (Flags.z < 0.5) { uv.y = 1.0 - uv.y; }
    fsin_TexCoord = uv;
    fsin_Intensity = Intensity;
    vec4 p = Mvp * vec4(Position.x, Position.y, 0.0, 1.0);         // shockwave.vert:15
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }
    if (Flags.y > 0.5) { p.y = -p.y; }
    gl_Position = p;
}";

    private const string ShockFragmentShader = @"#version 450
// shockwave.frag
layout(set = 1, binding = 0) uniform texture2D Texture_Shock;
layout(set = 1, binding = 1) uniform sampler Sampler_Shock;
layout(location = 0) in vec2 fsin_TexCoord;
layout(location = 1) in float fsin_Intensity;
layout(location = 0) out vec4 fsout_Colour;
void main()
{
    // CLAMP_TO_EDGE by hand (e_graphics.js:804-805): the surface's resource set carries yak2d's Wrap sampler.
    vec2 size = vec2(textureSize(sampler2D(Texture_Shock, Sampler_Shock), 0));
    vec2 uv = clamp(fsin_TexCoord, vec2(0.5) / size, vec2(1.0) - vec2(0.5) / size);
    vec4 col = texture(sampler2D(Texture_Shock, Sampler_Shock), uv);
    col.g = (col.g - 0.5) * fsin_Intensity + 0.5;
    col.b = (col.b - 0.5) * fsin_Intensity + 0.5;
    fsout_Colour = col;
}";

    private readonly VeldridProgram _program;
    private readonly float[] _cameraMatrix;
    private readonly float[] _vertexData;
    private readonly uint _vertexCount;
    private readonly uint _vertexStrideInBytes;

    private DisposeCollectorResourceFactory? _factory;
    private DeviceBuffer? _vertexBuffer;
    private DeviceBuffer? _cameraBuffer;
    private ResourceLayout[]? _resourceLayouts;
    private ResourceSet? _cameraSet;
    private Shader[]? _shaders;
    private Pipeline? _pipeline;

    private WorldTriVeldridStage(VeldridProgram program, float[] cameraMatrix, float[] vertexData, uint vertexCount,
                                 uint vertexStrideInBytes)
    {
        if (cameraMatrix.Length != 16)
        {
            throw new ArgumentException("the camera matrix must be a column-major 4x4", nameof(cameraMatrix));
        }

        _program = program;
        _cameraMatrix = cameraMatrix;
        _vertexData = vertexData;
        _vertexCount = vertexCount;
        _vertexStrideInBytes = vertexStrideInBytes;
    }

    /// <summary>
    /// Case 1. Triangles are drawn in list order, each vertex as (x, y, depth, r, g, b, a). Queue it with a cleared
    /// colour and depth target and no input textures.
    /// </summary>
    public static WorldTriVeldridStage ForWorldTriangles(IReadOnlyList<WorldTriangle> triangles, float[] cameraMatrix)
    {
        var data = new List<float>(triangles.Count * 3 * 7);
        foreach (var tri in triangles)
        {
            foreach (var v in new[] { tri.V0, tri.V1, tri.V2 })
            {
                data.AddRange(new[] { v.X, v.Y, tri.Depth, v.Colour.X, v.Colour.Y, v.Colour.Z, v.Colour.W });
            }
        }

        return new WorldTriVeldridStage(VeldridProgram.WorldTriangles, cameraMatrix, data.ToArray(),
                                        (uint)(triangles.Count * 3), 7 * sizeof(float));
    }

    /// <summary>
    /// Case 4. Quads are drawn in list order as two triangles each (<see cref="ShockQuad.TriangleVertices"/>), each
    /// vertex as (x, y, u, v, intensity). Queue it with the shock texture as tex0 and a colour-cleared target.
    /// </summary>
    public static WorldTriVeldridStage ForShockQuads(IReadOnlyList<ShockQuad> quads, float[] cameraMatrix)
    {
        var data = new List<float>(quads.Count * 6 * 5);
        foreach (var quad in quads)
        {
            foreach (var v in quad.TriangleVertices())
            {
                data.AddRange(new[] { v.X, v.Y, v.U, v.V, v.Intensity });
            }
        }

        return new WorldTriVeldridStage(VeldridProgram.ShockQuads, cameraMatrix, data.ToArray(),
                                        (uint)(quads.Count * 6), 5 * sizeof(float));
    }

    /// <summary>The flags the vertex shader reads, for the report: (depth 0..1, clip y inverted, rows bottom-up).</summary>
    public Vector3 BackendFlags { get; private set; }

    public override void Initialise(GraphicsDevice device, Sdl2Window window, DisposeCollectorResourceFactory factory)
    {
        _factory = factory;

        _vertexBuffer = factory.CreateBuffer(new BufferDescription((uint)(_vertexData.Length * sizeof(float)), BufferUsage.VertexBuffer));
        device.UpdateBuffer(_vertexBuffer, 0, _vertexData);

        var rowsBottomUp = device.BackendType == GraphicsBackend.OpenGL || device.BackendType == GraphicsBackend.OpenGLES;
        BackendFlags = new Vector3(device.IsDepthRangeZeroToOne ? 1f : 0f, device.IsClipSpaceYInverted ? 1f : 0f, rowsBottomUp ? 1f : 0f);

        var cameraBlock = new float[CameraBlockSizeInBytes / sizeof(float)];
        Array.Copy(_cameraMatrix, cameraBlock, 16);
        cameraBlock[16] = BackendFlags.X;
        cameraBlock[17] = BackendFlags.Y;
        cameraBlock[18] = BackendFlags.Z;
        _cameraBuffer = factory.CreateBuffer(new BufferDescription(CameraBlockSizeInBytes, BufferUsage.UniformBuffer));
        device.UpdateBuffer(_cameraBuffer, 0, cameraBlock);

        var cameraLayout = factory.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("Camera", ResourceKind.UniformBuffer, ShaderStages.Vertex)));
        _cameraSet = factory.CreateResourceSet(new ResourceSetDescription(cameraLayout, _cameraBuffer));

        string vertexSource;
        string fragmentSource;
        if (_program == VeldridProgram.WorldTriangles)
        {
            _resourceLayouts = new[] { cameraLayout };
            vertexSource = WorldTriangleVertexShader;
            fragmentSource = WorldTriangleFragmentShader;
        }
        else
        {
            // Same element kinds and order as every yak2d surface's resource set (texture at binding 0, sampler at
            // binding 1, GpuSurfaceFactory.GenerateCachedTextureLayout); the names are the ones the shader declares,
            // which NeoVeldrid's OpenGL backend binds by.
            var textureLayout = factory.CreateResourceLayout(new ResourceLayoutDescription(
                new ResourceLayoutElementDescription("Texture_Shock", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
                new ResourceLayoutElementDescription("Sampler_Shock", ResourceKind.Sampler, ShaderStages.Fragment)));
            _resourceLayouts = new[] { cameraLayout, textureLayout };
            vertexSource = ShockVertexShader;
            fragmentSource = ShockFragmentShader;
        }

        _shaders = factory.CreateFromSpirv(
            new ShaderDescription(ShaderStages.Vertex, Encoding.UTF8.GetBytes(vertexSource), "main"),
            new ShaderDescription(ShaderStages.Fragment, Encoding.UTF8.GetBytes(fragmentSource), "main"));
    }

    public override void Render(CommandList cl, GraphicsDevice device, ResourceSet texture0, ResourceSet texture1,
                                ResourceSet texture2, ResourceSet texture3, Framebuffer framebufferTarget)
    {
        if (framebufferTarget == null || _factory == null || _shaders == null || _resourceLayouts == null)
        {
            return;
        }

        // Built on first use, for the target's own attachments (RGBA colour + R16_UNorm depth for a yak2d render target).
        _pipeline ??= CreatePipeline(framebufferTarget.OutputDescription);

        cl.SetFramebuffer(framebufferTarget);
        cl.SetFullViewports();
        cl.SetPipeline(_pipeline);
        cl.SetVertexBuffer(0, _vertexBuffer);
        cl.SetGraphicsResourceSet(0, _cameraSet);
        if (_program == VeldridProgram.ShockQuads)
        {
            cl.SetGraphicsResourceSet(1, texture0);
        }

        cl.Draw(_vertexCount);
    }

    public override void Update(float timeStepSeconds, InputSnapshot inputSnapshot)
    {
    }

    public override void DisposeOfResources()
    {
        // Everything was made with yak2d's DisposeCollectorResourceFactory, which disposes it.
    }

    private Pipeline CreatePipeline(OutputDescription outputs)
    {
        // e_graphics.js:465: blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA) sets the same factors for colour and alpha.
        var webGlAlphaBlend = new BlendStateDescription(
            RgbaFloat.Black,
            new BlendAttachmentDescription(
                true,
                BlendFactor.SourceAlpha,
                BlendFactor.InverseSourceAlpha,
                BlendFunction.Add,
                BlendFactor.SourceAlpha,
                BlendFactor.InverseSourceAlpha,
                BlendFunction.Add));

        VertexLayoutDescription vertexLayout;
        DepthStencilStateDescription depth;
        if (_program == VeldridProgram.WorldTriangles)
        {
            vertexLayout = new VertexLayoutDescription(
                _vertexStrideInBytes,
                new VertexElementDescription("Position", VertexElementFormat.Float3, VertexElementSemantic.TextureCoordinate),
                new VertexElementDescription("Colour", VertexElementFormat.Float4, VertexElementSemantic.TextureCoordinate));

            // e_graphics.js:462 DEPTH_TEST on, depthFunc never set: WebGL's default LESS, depth writes on.
            depth = new DepthStencilStateDescription(true, true, ComparisonKind.Less);
        }
        else
        {
            vertexLayout = new VertexLayoutDescription(
                _vertexStrideInBytes,
                new VertexElementDescription("Position", VertexElementFormat.Float2, VertexElementSemantic.TextureCoordinate),
                new VertexElementDescription("TexCoord", VertexElementFormat.Float2, VertexElementSemantic.TextureCoordinate),
                new VertexElementDescription("Intensity", VertexElementFormat.Float1, VertexElementSemantic.TextureCoordinate));

            // e_graphics.js:1302: DEPTH_TEST off for render_WarpMap.
            depth = DepthStencilStateDescription.Disabled;
        }

        var description = new GraphicsPipelineDescription
        {
            BlendState = webGlAlphaBlend,
            DepthStencilState = depth,
            // e_graphics.js:466: CULL_FACE off.
            RasterizerState = new RasterizerStateDescription(FaceCullMode.None, PolygonFillMode.Solid, FrontFace.Clockwise, true, false),
            PrimitiveTopology = PrimitiveTopology.TriangleList,
            ResourceLayouts = _resourceLayouts!,
            ShaderSet = new ShaderSetDescription(new[] { vertexLayout }, _shaders!),
            Outputs = outputs,
        };

        return _factory!.CreateGraphicsPipeline(description);
    }
}
