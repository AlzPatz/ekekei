#version 450

// YakFit Case 3: the ALT pass (render_BlendLastLevelFrameWithNew, e_graphics.js:1522-1554, fx/levelBlend.frag) as a
// 2-input full-screen CustomShader stage with BlendState.Override and useSpirvCompile true. CPU twin:
// YakFit.CpuReference.PingPongStep. New = the LEVEL image, Old = the other ALT target (never the target itself).
// Bindings as the yak2d CustomShader resource layout (runny combine.glsl): description n is set n; a texture has the
// texture at binding 0 (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>); the data block is binding 0.
// yak2d inserts "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP 0|1" after the #version line on this path (CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_New;
layout(set = 0, binding = 1) uniform sampler Sampler_New;

layout(set = 1, binding = 0) uniform texture2D Texture_Old;
layout(set = 1, binding = 1) uniform sampler Sampler_Old;

// std140; field names and order as the C# struct YakFit.ShaderParams (32 bytes).
layout(set = 2, binding = 0) uniform PingPong
{
    vec4 Shift;   // (uShift.x, uShift.y, 0, 0): e_graphics.js:1534-1535, GL bottom-up uv (+y is up)
    vec4 Size;    // (width, height, 0, 0) of New and Old in texels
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

// CLAMP_TO_EDGE: yak2d binds CustomShader inputs with a Wrap sampler only.
vec2 ClampToEdge(vec2 uv, vec2 size)
{
    return clamp(uv, vec2(0.5) / size, vec2(1.0) - vec2(0.5) / size);
}

void main()
{
    vec2 t = RowsConvention(FTex);
    vec4 newColour = texture(sampler2D(Texture_New, Sampler_New), RowsConvention(ClampToEdge(t, Size.xy)));

    // levelBlend.frag:13, coord = vTexCoord + uShift, with uShift in GL bottom-up uv: top-down, its y is negated.
    vec2 coord = t + vec2(Shift.x, -Shift.y);

    vec4 c;
    if (coord.x < 0.0 || coord.x > 1.0 || coord.y < 0.0 || coord.y > 1.0)
    {
        c = 0.8 * newColour;                                                  // levelBlend.frag:16-17
    }
    else
    {
        vec4 oldColour = texture(sampler2D(Texture_Old, Sampler_Old), RowsConvention(ClampToEdge(coord, Size.xy)));
        c = (0.8 * newColour) + (0.93 * oldColour);                           // levelBlend.frag:19
    }

    // The UNORM target clamps the fragment before blending; the original then blends it with SRC_ALPHA,
    // ONE_MINUS_SRC_ALPHA over the ALT target's clear (0, 0, 0, 1) (e_graphics.js:1530). BlendState.Override writes
    // that result directly.
    c = clamp(c, 0.0, 1.0);
    fragColor = vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a);
}
