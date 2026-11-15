#version 450

// Pass 7, post-process (render_PostProcess, e_graphics.js:1592-1618; fx/postprocess.vert, fx/postProcess.frag): a
// 2-input full-screen CustomShader stage (BlendState.Override, useSpirvCompile true) drawing OFFS (Game) and the static
// noise (Noise: noise.png, or a black 1x1 with EKEKEI_NOISE=0) into the 800x800 game picture outRT (FIT.md row 7). CPU
// twin: EkEkEi.Graphics.ScreenPassMath.BlurTapUv, MirrorRepeat, PostProcess, Screen.
//  - 8-tap blur at +-1/800 with no centre tap, times blur/8 (postProcess.frag:15-18, 47-58); each tap is clamped to the
//    edge by hand (CLAMP_TO_EDGE, yak2d binds CustomShader inputs with a Wrap sampler only).
//  - The static (postProcess.frag:38-44) is worked out in GL bottom-up uv, as the original's vTexCoord. noise.png is
//    MIRRORED_REPEAT, MAG NEAREST / MIN LINEAR (e_graphics.js:790-795): each lookup is mirrored by hand
//    (ScreenPassMath.MirrorRepeat), turned top-down and through RowsConvention, and sampled with the texture's own
//    PointMagLinearMin filter. The filter's magnification/minification choice is made from the gradients of the
//    unmirrored uv (textureGrad), as GL's sampler-side mirror does.
//  - out = 0.8 * (0.6 * col + 0.4 * noise) (postProcess.frag:60), clamped by the UNORM target. Q14: the original canvas was
//    premultiplied (e_graphics.js:430), its alpha c.a^2 + 1 - c.a over a black page, so the player saw the stored rgb
//    c.rgb * c.a; the port writes that opaque, (c.rgb * c.a, 1).
// Bindings as the yak2d CustomShader resource layout: description n is set n; a texture has the texture at binding 0
// (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>); the data block is binding 0. yak2d inserts
// "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP 0|1" after the #version line on this path (Yak2D CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_Game;
layout(set = 0, binding = 1) uniform sampler Sampler_Game;

layout(set = 1, binding = 0) uniform texture2D Texture_Noise;
layout(set = 1, binding = 1) uniform sampler Sampler_Noise;

// std140; field names and order as the C# struct EkEkEi.Graphics.PpUniforms (16 bytes).
layout(set = 2, binding = 0) uniform Pp
{
    vec4 Params;   // (params.time = pp_time (GraphicsState.PpTime), params.blur = 0.6 (e_graphics.js:232), 0, 0)
};

layout(location = 0) in vec2 FTex;
layout(location = 0) out vec4 fragColor;

// OFFS: v = 800 (e_graphics.js:369, ScreenPassMath.OffsSize).
const float GameSize = 800.0;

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

// GL MIRRORED_REPEAT on a uv: 1 - |mod(u, 2) - 1| (ScreenPassMath.MirrorRepeat).
vec2 MirrorRepeat(vec2 u)
{
    return vec2(1.0) - abs(mod(u, 2.0) - vec2(1.0));
}

// One noise.png lookup at the GL bottom-up uv gl (unmirrored) with its screen gradients: mirrored, turned top-down, then
// into this backend's row convention. The gradients' y sign follows the flips; only their size picks the filter.
float Noise(vec2 gl, vec2 dx, vec2 dy)
{
    vec2 m = MirrorRepeat(gl);
    vec2 topDown = vec2(m.x, 1.0 - m.y);
    return textureGrad(sampler2D(Texture_Noise, Sampler_Noise), RowsConvention(topDown), dx, dy).r;
}

// One blur tap of OFFS at the top-down uv t offset by (ox, oy) texels, clamped (ScreenPassMath.BlurTapUv).
vec4 Tap(vec2 t, float ox, float oy)
{
    vec2 uv = ClampToEdge(t + vec2(ox, oy) / GameSize, vec2(GameSize));
    return texture(sampler2D(Texture_Game, Sampler_Game), RowsConvention(uv));
}

void main()
{
    vec2 t = RowsConvention(FTex);
    float time = Params.x;
    float blur = Params.y;

    // postProcess.frag:39-44, the static, in GL bottom-up uv (vTexCoord).
    vec2 v = vec2(t.x, 1.0 - t.y);
    vec2 staticCoord = v + (200.0 * time * vec2(0.7, 0.3) * v);
    float rndr = Noise(staticCoord, dFdx(staticCoord), dFdy(staticCoord));
    staticCoord += vec2(0.8 * rndr, 0.1 * rndr);
    float rndg = Noise(staticCoord, dFdx(staticCoord), dFdy(staticCoord));
    vec2 third = vec2(rndr, rndg);
    float rndf = Noise(third, dFdx(third), dFdy(third));
    vec4 noiseColour = vec4(rndf, rndf, rndf, 1.0);

    // postProcess.frag:46-58: the eight taps (no centre tap) times blur/8 (ScreenPassMath.BlurTapOffsets). The set is
    // symmetric in y, so it is the same in GL and top-down uv.
    vec4 col = vec4(0.0);
    col += Tap(t, 1.0, 0.0);
    col += Tap(t, -1.0, 0.0);
    col += Tap(t, 0.0, 1.0);
    col += Tap(t, 0.0, -1.0);
    col += Tap(t, 1.0, 1.0);
    col += Tap(t, 1.0, -1.0);
    col += Tap(t, -1.0, 1.0);
    col += Tap(t, -1.0, -1.0);
    col *= blur / 8.0;

    // postProcess.frag:60, clamped as the UNORM back buffer would (ScreenPassMath.PostProcess).
    vec4 c = clamp(0.8 * ((0.6 * col) + (0.4 * noiseColour)), 0.0, 1.0);

    // Q14: opaque, rgb * a (ScreenPassMath.Screen; a = 0.608 for opaque OFFS).
    fragColor = vec4(c.rgb * c.a, 1.0);
}
