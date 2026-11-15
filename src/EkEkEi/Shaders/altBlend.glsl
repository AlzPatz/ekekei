#version 450

// Pass 5, ALT feedback (render_BlendLastLevelFrameWithNew, e_graphics.js:1522-1554; fx/quadTexture.vert,
// fx/levelBlend.frag): a 2-input full-screen CustomShader stage (BlendState.Override, useSpirvCompile true) drawing LEVEL
// (New) and the other ALT half (Old, never the target itself) into ALT[cur], as spikes/YakFit/Shaders/pingpong.glsl
// (FIT.md row 5, Case 3 PASS). CPU twin: EkEkEi.Graphics.ScreenPassMath.AltBlend. It folds into the shader:
//  - the WebGL blend (e_graphics.js:465) of the clamped fragment over the pass's (0, 0, 0, 1) clear (:1530):
//    rgb * a, a * a + 1 - a (ScreenPassMath.Fold, FIT.md item 3);
//  - CLAMP_TO_EDGE (every target, :876-879): yak2d binds CustomShader inputs with a Wrap sampler only
//    (ScreenPassMath.ClampToEdge).
// Bindings as the yak2d CustomShader resource layout: description n is set n; a texture has the texture at binding 0
// (Texture_<Name>) and its sampler at binding 1 (Sampler_<Name>); the data block is binding 0. yak2d inserts
// "#define YAK2D_TEXTURE_ROWS_BOTTOM_UP 0|1" after the #version line on this path (Yak2D CHANGELOG 1.3.0).

layout(set = 0, binding = 0) uniform texture2D Texture_New;
layout(set = 0, binding = 1) uniform sampler Sampler_New;

layout(set = 1, binding = 0) uniform texture2D Texture_Old;
layout(set = 1, binding = 1) uniform sampler Sampler_Old;

// std140; field names and order as the C# struct EkEkEi.Graphics.AltUniforms (16 bytes).
layout(set = 2, binding = 0) uniform Alt
{
    vec4 Shift;   // (uShift.x, uShift.y, 0, 0): e_graphics.js:1534-1535, GL bottom-up uv (ScreenPassMath.AltShift)
};

layout(location = 0) in vec2 FTex;
layout(location = 0) out vec4 fragColor;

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
    vec2 newSize = vec2(textureSize(sampler2D(Texture_New, Sampler_New), 0));
    vec2 oldSize = vec2(textureSize(sampler2D(Texture_Old, Sampler_Old), 0));
    vec4 newColour = texture(sampler2D(Texture_New, Sampler_New), RowsConvention(ClampToEdge(t, newSize)));

    // levelBlend.frag:13, coord = vTexCoord + uShift; uShift is GL bottom-up, so top-down its y is negated.
    vec2 coord = t + vec2(Shift.x, -Shift.y);

    // levelBlend.frag:16-19, the off-edge test on the unclamped coord (ScreenPassMath.IsOffEdge).
    vec4 c;
    if (coord.x < 0.0 || coord.x > 1.0 || coord.y < 0.0 || coord.y > 1.0)
    {
        c = 0.8 * newColour;
    }
    else
    {
        vec4 oldColour = texture(sampler2D(Texture_Old, Sampler_Old), RowsConvention(ClampToEdge(coord, oldSize)));
        c = (0.8 * newColour) + (0.93 * oldColour);
    }

    // The UNORM target clamps the fragment before blending; BlendState.Override writes the WebGL blend over (0, 0, 0, 1).
    c = clamp(c, 0.0, 1.0);
    fragColor = vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a);
}
