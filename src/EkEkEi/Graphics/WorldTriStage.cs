using System.Numerics;
using NeoVeldrid;
using NeoVeldrid.Sdl2;
using NeoVeldrid.SPIRV;
using NeoVeldrid.Utilities;
using Yak2D;

namespace EkEkEi.Graphics;

/// <summary>Which original program a <see cref="WorldTriStage"/> draws.</summary>
public enum WorldTriProgram
{
    /// <summary>Pass 1 (BASE): levelGeometry.vert/.frag, per-vertex colour, z = −depth, depth LESS with writes.</summary>
    LevelTriangles,

    /// <summary>Pass 4b (walls): debugtriworld.vert/.frag, per-vertex colour, z = −depth + 0.1, depth LESS with writes.</summary>
    WallTriangles,

    /// <summary>Pass 3 (ECHO): echo.vert/.frag, position + intensity, z = −0.5, colour uColour·i, depth LESS with writes.</summary>
    Echo,

    /// <summary>Pass 2 (WARP): shockwave.vert/.frag, textured world quads with per-vertex intensity, depth off.</summary>
    ShockQuads,
}

/// <summary>
/// A yak2d CustomVeldrid stage for the triangle passes, adapted from <c>spikes/YakFit/WorldTriVeldridStage.cs</c> (FIT.md
/// "Stage per pass": CustomVeldrid for passes 1, 2, 3 and 4b). It keeps the spike's pipeline exactly: depth test LESS with
/// writes (the yak2d draw stage's LessEqual lets a later equal-depth triangle win, FIT.md item 1), WebGL's
/// <c>blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA)</c> on colour AND alpha (Q-W3, FIT.md item 2), no face culling
/// (e_graphics.js:462-466), the gl-matrix camera matrix applied as the original vertex shaders do, then the backend's
/// clip-depth range and clip-y direction corrected. Unlike the spike, the vertices and camera matrix change every frame:
/// <see cref="SetFrame"/> (from Rendering) copies them, and <see cref="Render"/> uploads them with
/// <c>CommandList.UpdateBuffer</c> before drawing. A frame with no vertices draws nothing. One instance per pass: each
/// holds one frame's data, so two queued uses of the same instance in one frame would draw the second's data twice.
/// Shaders are GLSL 450 embedded under Shaders/ and compiled at run time by NeoVeldrid.SPIRV (CreateFromSpirv).
/// </summary>
public sealed class WorldTriStage : CustomVeldridBase
{
    // Uniform block "Camera": mat4 Mvp (64 bytes) + vec4 Flags (16) + vec4 UColour (16), std140.
    private const uint CameraBlockSizeInBytes = 96;
    private const int CameraBlockFloats = (int)CameraBlockSizeInBytes / sizeof(float);

    private readonly float[] _matrix = new float[16];
    private float[] _vertices;
    private int _vertexCount;

    private DisposeCollectorResourceFactory? _factory;
    private DeviceBuffer? _vertexBuffer;
    private uint _vertexBufferSizeInBytes;
    private DeviceBuffer? _cameraBuffer;
    private readonly float[] _cameraBlock = new float[CameraBlockFloats];
    private ResourceLayout[]? _resourceLayouts;
    private ResourceSet? _cameraSet;
    private Shader[]? _shaders;
    private Pipeline? _pipeline;

    /// <param name="program">The original program this stage draws.</param>
    /// <param name="initialVertexCapacity">Vertices the GPU buffer holds before it has to grow (the JS array caps).</param>
    public WorldTriStage(WorldTriProgram program, int initialVertexCapacity)
    {
        Program = program;
        FloatsPerVertex = program switch
        {
            WorldTriProgram.LevelTriangles or WorldTriProgram.WallTriangles => TrianglePassMath.WorldFloatsPerVertex,
            WorldTriProgram.Echo => TrianglePassMath.EchoFloatsPerVertex,
            _ => TrianglePassMath.ShockFloatsPerVertex,
        };
        InitialVertexCapacity = Math.Max(3, initialVertexCapacity);
        _vertices = new float[InitialVertexCapacity * FloatsPerVertex];
    }

    public WorldTriProgram Program { get; }

    public int FloatsPerVertex { get; }

    public int InitialVertexCapacity { get; }

    /// <summary>The vertex count of the last <see cref="SetFrame"/> (0: the stage draws nothing).</summary>
    public int VertexCount => _vertexCount;

    /// <summary>A copy of the vertices of the last <see cref="SetFrame"/> (<see cref="VertexCount"/> × <see cref="FloatsPerVertex"/> floats).</summary>
    public float[] FrameVertices => _vertices[..(_vertexCount * FloatsPerVertex)];

    /// <summary>A copy of the camera matrix of the last <see cref="SetFrame"/>.</summary>
    public float[] Matrix => (float[])_matrix.Clone();

    /// <summary>The colour uniform: uColour = (0, 1, 1, 1) for the echo program (Q2); unused by the others.</summary>
    public static Vector4 UniformColour => TrianglePassMath.EchoUniformColour;

    /// <summary>
    /// The embedded GLSL resources of <paramref name="program"/>, as manifest resource names of the EkEkEi assembly
    /// (EkEkEi.Shaders.&lt;name&gt;.vert / .frag).
    /// </summary>
    public static (string Vertex, string Fragment) ShaderResourceNames(WorldTriProgram program)
    {
        var name = program switch
        {
            WorldTriProgram.LevelTriangles => "levelGeometry",
            WorldTriProgram.WallTriangles => "debugtriworld",
            WorldTriProgram.Echo => "echo",
            _ => "shockwave",
        };
        return ($"EkEkEi.Shaders.{name}.vert", $"EkEkEi.Shaders.{name}.frag");
    }

    /// <summary>
    /// This frame's vertices (<paramref name="vertexCount"/> × <see cref="FloatsPerVertex"/> floats from the start of
    /// <paramref name="vertices"/>) and column-major camera matrix. Copied, so the caller may reuse its arrays.
    /// </summary>
    public void SetFrame(float[] vertices, int vertexCount, float[] matrix)
    {
        if (matrix.Length != 16)
        {
            throw new ArgumentException("the camera matrix must be a column-major 4x4", nameof(matrix));
        }

        var floats = vertexCount * FloatsPerVertex;
        if (vertexCount < 0 || floats > vertices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(vertexCount));
        }

        if (_vertices.Length < floats)
        {
            Array.Resize(ref _vertices, Math.Max(floats, _vertices.Length * 2));
        }

        Array.Copy(vertices, _vertices, floats);
        Array.Copy(matrix, _matrix, 16);
        _vertexCount = vertexCount;
    }

    /// <summary>The flags the vertex shaders read: (depth 0..1, clip y inverted, rows bottom-up).</summary>
    public Vector3 BackendFlags { get; private set; }

    public override void Initialise(GraphicsDevice device, Sdl2Window window, DisposeCollectorResourceFactory factory)
    {
        _factory = factory;

        _vertexBufferSizeInBytes = (uint)(InitialVertexCapacity * FloatsPerVertex * sizeof(float));
        _vertexBuffer = factory.CreateBuffer(new BufferDescription(_vertexBufferSizeInBytes, BufferUsage.VertexBuffer));

        var rowsBottomUp = device.BackendType == GraphicsBackend.OpenGL || device.BackendType == GraphicsBackend.OpenGLES;
        BackendFlags = new Vector3(device.IsDepthRangeZeroToOne ? 1f : 0f, device.IsClipSpaceYInverted ? 1f : 0f, rowsBottomUp ? 1f : 0f);

        _cameraBuffer = factory.CreateBuffer(new BufferDescription(CameraBlockSizeInBytes, BufferUsage.UniformBuffer));
        var cameraLayout = factory.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("Camera", ResourceKind.UniformBuffer, ShaderStages.Vertex)));
        _cameraSet = factory.CreateResourceSet(new ResourceSetDescription(cameraLayout, _cameraBuffer));

        if (Program == WorldTriProgram.ShockQuads)
        {
            // Same element kinds and order as every yak2d surface's resource set (texture at binding 0, sampler at
            // binding 1); the names are the ones the shader declares, which NeoVeldrid's OpenGL backend binds by.
            var textureLayout = factory.CreateResourceLayout(new ResourceLayoutDescription(
                new ResourceLayoutElementDescription("Texture_Shock", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
                new ResourceLayoutElementDescription("Sampler_Shock", ResourceKind.Sampler, ShaderStages.Fragment)));
            _resourceLayouts = new[] { cameraLayout, textureLayout };
        }
        else
        {
            _resourceLayouts = new[] { cameraLayout };
        }

        var (vertexName, fragmentName) = ShaderResourceNames(Program);
        _shaders = factory.CreateFromSpirv(
            new ShaderDescription(ShaderStages.Vertex, ReadResource(vertexName), "main"),
            new ShaderDescription(ShaderStages.Fragment, ReadResource(fragmentName), "main"));
    }

    public override void Render(CommandList cl, GraphicsDevice device, ResourceSet texture0, ResourceSet texture1,
                                ResourceSet texture2, ResourceSet texture3, Framebuffer framebufferTarget)
    {
        if (framebufferTarget == null || _factory == null || _shaders == null || _resourceLayouts == null
            || _vertexBuffer == null || _cameraBuffer == null)
        {
            return;
        }

        // Count 0: nothing is drawn (drawArrays/drawElements with count 0 in the JS).
        if (_vertexCount == 0)
        {
            return;
        }

        // Grow the vertex buffer when this frame's vertices do not fit. The old buffer belongs to yak2d's
        // DisposeCollectorResourceFactory, which disposes it at shutdown; it is not disposed here because an earlier
        // frame's command list may still reference it. The initial capacity covers the JS caps, so this is rare.
        var bytes = (uint)(_vertexCount * FloatsPerVertex * sizeof(float));
        if (bytes > _vertexBufferSizeInBytes)
        {
            _vertexBufferSizeInBytes = Math.Max(bytes, _vertexBufferSizeInBytes * 2);
            _vertexBuffer = _factory.CreateBuffer(new BufferDescription(_vertexBufferSizeInBytes, BufferUsage.VertexBuffer));
        }

        // Uploads first, then the framebuffer and draw (the renderer has already set the target; it is set again so the
        // draw does not depend on the uploads leaving it bound).
        Array.Copy(_matrix, _cameraBlock, 16);
        _cameraBlock[16] = BackendFlags.X;
        _cameraBlock[17] = BackendFlags.Y;
        _cameraBlock[18] = BackendFlags.Z;
        _cameraBlock[19] = 0f;
        var colour = UniformColour;
        _cameraBlock[20] = colour.X;
        _cameraBlock[21] = colour.Y;
        _cameraBlock[22] = colour.Z;
        _cameraBlock[23] = colour.W;
        // CommandList.UpdateBuffer copies the data when it is recorded, so the arrays may change after this call.
        unsafe
        {
            fixed (float* camera = _cameraBlock)
            fixed (float* vertices = _vertices)
            {
                cl.UpdateBuffer(_cameraBuffer, 0, (IntPtr)camera, CameraBlockSizeInBytes);
                cl.UpdateBuffer(_vertexBuffer, 0, (IntPtr)vertices, bytes);
            }
        }

        // Built on first use, for the target's own attachments (RGBA colour + R16_UNorm depth for a yak2d render target).
        _pipeline ??= CreatePipeline(framebufferTarget.OutputDescription);

        cl.SetFramebuffer(framebufferTarget);
        cl.SetFullViewports();
        cl.SetPipeline(_pipeline);
        cl.SetVertexBuffer(0, _vertexBuffer);
        cl.SetGraphicsResourceSet(0, _cameraSet);
        if (Program == WorldTriProgram.ShockQuads)
        {
            cl.SetGraphicsResourceSet(1, texture0);
        }

        cl.Draw((uint)_vertexCount);
    }

    public override void Update(float timeStepSeconds, InputSnapshot inputSnapshot)
    {
    }

    public override void DisposeOfResources()
    {
        // Everything was made with yak2d's DisposeCollectorResourceFactory, which disposes it.
    }

    private static byte[] ReadResource(string name)
    {
        using var stream = typeof(WorldTriStage).Assembly.GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"embedded shader {name} not found");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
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

        var stride = (uint)(FloatsPerVertex * sizeof(float));
        VertexLayoutDescription vertexLayout;
        DepthStencilStateDescription depth;
        switch (Program)
        {
            case WorldTriProgram.LevelTriangles:
            case WorldTriProgram.WallTriangles:
                vertexLayout = new VertexLayoutDescription(
                    stride,
                    new VertexElementDescription("Position", VertexElementFormat.Float3, VertexElementSemantic.TextureCoordinate),
                    new VertexElementDescription("Colour", VertexElementFormat.Float4, VertexElementSemantic.TextureCoordinate));
                // e_graphics.js:462 DEPTH_TEST on, depthFunc never set: WebGL's default LESS, depth writes on.
                depth = new DepthStencilStateDescription(true, true, ComparisonKind.Less);
                break;
            case WorldTriProgram.Echo:
                vertexLayout = new VertexLayoutDescription(
                    stride,
                    new VertexElementDescription("Position", VertexElementFormat.Float2, VertexElementSemantic.TextureCoordinate),
                    new VertexElementDescription("Intensity", VertexElementFormat.Float1, VertexElementSemantic.TextureCoordinate));
                // render_WarpMap re-enables DEPTH_TEST at e_graphics.js:1461: LESS with writes, so equal-depth echo
                // triangles keep the first drawn (Q-W2/Q7).
                depth = new DepthStencilStateDescription(true, true, ComparisonKind.Less);
                break;
            default:
                vertexLayout = new VertexLayoutDescription(
                    stride,
                    new VertexElementDescription("Position", VertexElementFormat.Float2, VertexElementSemantic.TextureCoordinate),
                    new VertexElementDescription("TexCoord", VertexElementFormat.Float2, VertexElementSemantic.TextureCoordinate),
                    new VertexElementDescription("Intensity", VertexElementFormat.Float1, VertexElementSemantic.TextureCoordinate));
                // e_graphics.js:1302: DEPTH_TEST off for render_WarpMap.
                depth = DepthStencilStateDescription.Disabled;
                break;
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
