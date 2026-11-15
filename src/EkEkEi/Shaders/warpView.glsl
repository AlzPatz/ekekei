#version 450

// Pass 6, OFFS warp view section (render_WarpViewSection, e_graphics.js:1556-1590; fx/quadWarpEffect.vert,
// fx/warpEffect.frag): a 2-input full-screen CustomShader stage (BlendState.Override, useSpirvCompile true) drawing the
// ALT half written this frame (Alt) displaced by the shockwave map (Warp) into OFFS 800² (FIT.md row 6). CPU twin:
// EkEkEi.Graphics.ScreenPassMath.ViewUv, WarpShift, Fold. The original's vertexBuffer_QuadWarpEffect (:1065-1081)
// carries two uvs; the CustomShader stage has only FTex, so both are computed from it: warp uv = FTex (0..1), view uv =
// x0 + FTex * (x1 - x0) with x0 = 256/1312 (scale_renderSurfaceBorder / r_width). It folds into the shader:
//  - the WebGL blend (e_graphics.js:465) of the fragment over the pass's (0, 0, 0, 1) clear (:1564):
//    rgb * a, a * a + 1 - a (ScreenPassMath.Fold, FIT.md item 3);
//  - CLAMP_TO_EDGE (every target): yak2d binds CustomShader inputs with a Wrap sampler only, and the displaced view uv
//    may step past the 256-px border (ScreenPassMath.ClampToEdge).
// Bindings as the yak2d CustomShader resource layout: description n is set n; a texture has the texture at binding 0
// (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>). yak2d inserts "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP
// 0|1" after the #version line on this path (Yak2D CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_Alt;
layout(set = 0, binding = 1) uniform sampler Sampler_Alt;

layout(set = 1, binding = 0) uniform texture2D Texture_Warp;
layout(set = 1, binding = 1) uniform sampler Sampler_Warp;

layout(location = 0) in vec2 FTex;
layout(location = 0) out vec4 fragColor;

// warpFactor (e_graphics.js:233, ScreenPassMath.WarpFactor).
const float WarpFactor = 0.02;

// The view window in ALT uv: x0 = 256/1312 (e_graphics.js:1065), span x1 - x0 = 800/1312 (ScreenPassMath.ViewBorderUv,
// ViewSpanUv). Symmetric, so the same in GL and top-down uv.
const float ViewBorderUv = 256.0 / 1312.0;
const float ViewSpanUv = 800.0 / 1312.0;

// FTex is in this backend's texture-row convention; the uvs are worked out top-down (v = 0 at the image's top row, as
// the readback is) and turned back just before sampling. The flip is its own inverse.
vec2 RowsConvention(vec2 uv)
{
#if YAK2D_TEXTURE_ROWS_BOTTOM_UP
    uv.y = 1.0 - uv.y;
#endif
    return uv;
}

// CLAMP_TO_EDGE: keep the sample point inside the outer texel centres (ScreenPassMath.ClampToEdge).
vec2 ClampToEdge(vec2 uv, vec2 size)
{
    return clamp(uv, vec2(0.5) / size, vec2(1.0) - vec2(0.5) / size);
}

void main()
{
    vec2 t = RowsConvention(FTex);
    vec2 altSize = vec2(textureSize(sampler2D(Texture_Alt, Sampler_Alt), 0));
    vec2 warpSize = vec2(textureSize(sampler2D(Texture_Warp, Sampler_Warp), 0));

    // warpEffect.frag:14-16: shift = (WARP.gb - 0.5) * 2 * warpFactor, GL bottom-up; top-down its y is negated
    // (ScreenPassMath.WarpShift). WARP (400²) is read over the whole target at the output uv.
    vec2 g = texture(sampler2D(Texture_Warp, Sampler_Warp), RowsConvention(ClampToEdge(t, warpSize))).gb;
    vec2 shift = (g - vec2(0.5)) * 2.0 * WarpFactor;

    // warpEffect.frag:17: ALT at the view uv plus the shift (ScreenPassMath.ViewUv).
    vec2 view = vec2(ViewBorderUv) + (t * ViewSpanUv) + vec2(shift.x, -shift.y);
    vec4 c = texture(sampler2D(Texture_Alt, Sampler_Alt), RowsConvention(ClampToEdge(view, altSize)));

    // BlendState.Override writes the WebGL blend of the clamped fragment over (0, 0, 0, 1).
    c = clamp(c, 0.0, 1.0);
    fragColor = vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a);
}
