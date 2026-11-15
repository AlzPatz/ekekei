#version 450

// echoLevelCombine.frag (legacy/altplayground.xyz/fx/echoLevelCombine.frag) as the intended-look pass 4a
// (render_DrawLevelUnderEchoMap, e_graphics.js:1497-1520) with the Q1 attribute bug fixed: a 2-input full-screen
// CustomShader stage (BlendState.Override, useSpirvCompile true) drawing BASE (t0) and ECHO (t1) into LEVEL. As
// spikes/YakFit/Shaders/fold2.glsl (FIT.md Case 2, PASS). It folds what the yak2d CustomShader stage cannot do in fixed
// state into the shader:
//  - the WebGL blend (e_graphics.js:465, SRC_ALPHA / ONE_MINUS_SRC_ALPHA on all four channels) of the fragment over the
//    pass's clear (0, 0, 0, 1) (:1502 clears with the colour pass 3 left set): rgb * a, a * a + 1 - a;
//  - CLAMP_TO_EDGE (every e_graphics.js target, :876-879): yak2d binds CustomShader inputs with a Wrap sampler only.
// Bindings as the yak2d CustomShader resource layout: description n is set n; a texture has the texture at binding 0
// (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>). yak2d inserts "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP 0|1"
// after the #version line on this path (Yak2D CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_Level;
layout(set = 0, binding = 1) uniform sampler Sampler_Level;

layout(set = 1, binding = 0) uniform texture2D Texture_Echo;
layout(set = 1, binding = 1) uniform sampler Sampler_Echo;

layout(location = 0) in vec2 FTex;
layout(location = 0) out vec4 fragColor;

// FTex is in this backend's texture-row convention; the uv is worked out top-down (v = 0 at the image's top row, as the
// readback is) and turned back just before sampling. The flip is its own inverse.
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

void main()
{
    // quadTexture.vert's vTexCoord spans the whole target, so both inputs are read at the same uv; ECHO (656) is half
    // BASE's size (1312) and is upsampled by its LINEAR sampler.
    vec2 t = RowsConvention(FTex);

    vec2 levelSize = vec2(textureSize(sampler2D(Texture_Level, Sampler_Level), 0));
    vec2 echoSize = vec2(textureSize(sampler2D(Texture_Echo, Sampler_Echo), 0));
    vec4 level = texture(sampler2D(Texture_Level, Sampler_Level), RowsConvention(ClampToEdge(t, levelSize)));
    vec4 echo = texture(sampler2D(Texture_Echo, Sampler_Echo), RowsConvention(ClampToEdge(t, echoSize)));

    // echoLevelCombine.frag:11-12: intensity = BASE.g * ECHO.g, written as (i, i, i, i).
    float i = clamp(level.g * echo.g, 0.0, 1.0);

    // BlendState.Override writes this as is: the WebGL blend of (i, i, i, i) over (0, 0, 0, 1) = (i^2, i^2, i^2, i^2 + 1 - i).
    fragColor = vec4(i * i, i * i, i * i, i * i + 1.0 - i);
}
