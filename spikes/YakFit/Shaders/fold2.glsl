#version 450

// YakFit Case 2: a 2-input full-screen CustomShader stage created with BlendState.Override and useSpirvCompile true.
// CPU twin: YakFit.CpuReference.RenderFold2 (constants: FitScenes.Fold*). It folds three things the yak2d CustomShader
// stage cannot do in fixed state into the shader:
//  - the WebGL blend of the result over the pass's known clear (0, 0, 0, 1) (e_graphics.js:465 blendFunc SRC_ALPHA,
//    ONE_MINUS_SRC_ALPHA on all four channels): rgb * a, a * a + 1 - a;
//  - CLAMP_TO_EDGE (every e_graphics.js target, :876-879): yak2d binds CustomShader inputs with a Wrap sampler only;
//  - MIRRORED_REPEAT with MAG NEAREST for the noise texture (e_graphics.js:790-795).
// Bindings as the yak2d CustomShader resource layout (runny combine.glsl): description n is set n; a texture has the
// texture at binding 0 (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>); the data block is binding 0.
// yak2d inserts "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP 0|1" after the #version line on this path (CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_Level;
layout(set = 0, binding = 1) uniform sampler Sampler_Level;

layout(set = 1, binding = 0) uniform texture2D Texture_Noise;
layout(set = 1, binding = 1) uniform sampler Sampler_Noise;

// std140; field names and order as the C# struct YakFit.ShaderParams (32 bytes).
layout(set = 2, binding = 0) uniform Fold2
{
    vec4 Sizes;   // (level width, level height, noise width, noise height) in texels
    vec4 Unused;
};

layout(location = 0) in vec2 FTex;
layout(location = 0) out vec4 fragColor;

// FTex is in this backend's texture-row convention; the uvs below are worked out top-down (v = 0 at the image's top
// row, as the CPU reference and the readback are) and turned back just before sampling. The flip is its own inverse.
vec2 RowsConvention(vec2 uv)
{
#if YAK2D_TEXTURE_ROWS_BOTTOM_UP
    uv.y = 1.0 - uv.y;
#endif
    return uv;
}

// CLAMP_TO_EDGE: keep the sample point inside the outer texel centres.
vec2 ClampToEdge(vec2 uv, vec2 size)
{
    return clamp(uv, vec2(0.5) / size, vec2(1.0) - vec2(0.5) / size);
}

// GL MIRRORED_REPEAT on the NEAREST texel index: period 2n, i then 2n - 1 - i (CpuReference.MirroredTexel).
float MirroredTexel(float coordinate, float n)
{
    float i = floor(coordinate * n);
    float m = mod(i, 2.0 * n);
    return m < n ? m : 2.0 * n - 1.0 - m;
}

void main()
{
    vec2 t = RowsConvention(FTex);

    // Level: LINEAR + CLAMP_TO_EDGE at t * 1.5 - 0.25 (FitScenes.FoldLevelScale / FoldLevelOffset).
    vec2 uvLevel = ClampToEdge(t * 1.5 - vec2(0.25), Sizes.xy);
    vec4 level = texture(sampler2D(Texture_Level, Sampler_Level), RowsConvention(uvLevel));

    // Noise: MIRRORED_REPEAT + NEAREST at t * 3 - 1 (FitScenes.FoldNoiseScale / FoldNoiseOffset), sampled at the chosen
    // texel's centre so the Wrap sampler and its filter cannot change the texel.
    vec2 uvNoise = t * 3.0 - vec2(1.0);
    vec2 texel = vec2(MirroredTexel(uvNoise.x, Sizes.z), MirroredTexel(uvNoise.y, Sizes.w));
    vec2 centre = (texel + vec2(0.5)) / Sizes.zw;
    float noise = texture(sampler2D(Texture_Noise, Sampler_Noise), RowsConvention(centre)).r;

    vec4 src = vec4(level.rgb, noise);

    // BlendState.Override writes this as is: the WebGL blend of src over (0, 0, 0, 1).
    fragColor = vec4(src.rgb * src.a, src.a * src.a + 1.0 - src.a);
}
