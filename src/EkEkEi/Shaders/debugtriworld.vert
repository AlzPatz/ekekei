#version 450
// debugtriworld.vert (legacy/altplayground.xyz/fx/debugtriworld.vert) as GLSL 450 for WorldTriStage, pass 4b (walls).
// The same as levelGeometry.vert but for the +0.1 on z, so the window depth is depth - 0.1.
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;     // gl-matrix ortho * rotateZ * translate, column major (e_graphics.js:1676)
    vec4 Flags;   // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
    vec4 UColour; // unused here (echo only)
};
layout(location = 0) in vec3 Position;
layout(location = 1) in vec4 Colour;
layout(location = 0) out vec4 fsin_Colour;
void main()
{
    fsin_Colour = Colour;
    vec4 p = Mvp * vec4(Position.x, Position.y, -Position.z + 0.1, 1.0); // debugtriworld.vert:11: z = -depth + 0.1
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }
    if (Flags.y > 0.5) { p.y = -p.y; }
    gl_Position = p;
}
