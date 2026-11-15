#version 450
// shockwave.frag (legacy/altplayground.xyz/fx/shockwave.frag) as GLSL 450 for WorldTriStage, pass 2 (WARP).
// Texture at binding 0 and sampler at binding 1 of set 1, as every yak2d surface's resource set.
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
    // g and b pulled toward 0.5 by (1 - intensity).
    col.g = (col.g - 0.5) * fsin_Intensity + 0.5;
    col.b = (col.b - 0.5) * fsin_Intensity + 0.5;
    fsout_Colour = col;
}
