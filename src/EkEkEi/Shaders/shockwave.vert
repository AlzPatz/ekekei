#version 450
// shockwave.vert (legacy/altplayground.xyz/fx/shockwave.vert) as GLSL 450 for WorldTriStage, pass 2 (WARP).
// As spikes/YakFit/WorldTriVeldridStage.cs ShockVertexShader (FIT.md Case 4, PASS).
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;     // the render-area matrix (cameraMatrix_Ortho_Level, e_graphics.js:1439) into the 400 target (Q-W1/Q6)
    vec4 Flags;   // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
    vec4 UColour; // unused here (echo only)
};
layout(location = 0) in vec2 Position;
layout(location = 1) in vec2 TexCoord;
layout(location = 2) in float Intensity;
layout(location = 0) out vec2 fsin_TexCoord;
layout(location = 1) out float fsin_Intensity;
void main()
{
    // aTexCoord is GL bottom-up (v = 1 is the image's top row, UNPACK_FLIP_Y, e_graphics.js:459). Where this backend
    // stores rows top-down, flip it (the same correction as YAK2D_TEXTURE_ROWS_BOTTOM_UP, done by hand: a CustomVeldrid
    // shader does not get the define).
    vec2 uv = TexCoord;
    if (Flags.z < 0.5) { uv.y = 1.0 - uv.y; }
    fsin_TexCoord = uv;
    fsin_Intensity = Intensity;
    vec4 p = Mvp * vec4(Position.x, Position.y, 0.0, 1.0); // shockwave.vert:15
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }
    if (Flags.y > 0.5) { p.y = -p.y; }
    gl_Position = p;
}
