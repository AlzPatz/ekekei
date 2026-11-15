#version 450
// echo.vert (legacy/altplayground.xyz/fx/echo.vert) as GLSL 450 for WorldTriStage, pass 3 (ECHO).
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;     // gl-matrix ortho * rotateZ * translate, column major (e_graphics.js:1480)
    vec4 Flags;   // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
    vec4 UColour; // uColour = (0, 1, 1, 1): uniform4f(loc, false, 1, 1, 1, 1) shifts the arguments (e_graphics.js:1482, Q2)
};
layout(location = 0) in vec2 Position;
layout(location = 1) in float Intensity;
layout(location = 0) out float fsin_Intensity;
layout(location = 1) flat out vec4 fsin_UColour;
void main()
{
    fsin_Intensity = Intensity;
    fsin_UColour = UColour; // the uniform, handed to the fragment stage unchanged
    vec4 p = Mvp * vec4(Position.x, Position.y, -0.5, 1.0); // echo.vert:12: every vertex at z = -0.5
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }
    if (Flags.y > 0.5) { p.y = -p.y; }
    gl_Position = p;
}
