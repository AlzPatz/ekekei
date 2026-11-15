#version 450
// levelGeometry.vert (legacy/altplayground.xyz/fx/levelGeometry.vert) as GLSL 450 for WorldTriStage, pass 1 (BASE).
// Compiled at run time with NeoVeldrid.SPIRV CreateFromSpirv, as spikes/YakFit/WorldTriVeldridStage.cs does.
layout(set = 0, binding = 0) uniform Camera
{
    mat4 Mvp;     // gl-matrix ortho * rotateZ * translate, column major as uniformMatrix4fv uploads it (e_graphics.js:1408)
    vec4 Flags;   // (clip depth range 0..1, clip-space y inverted, texture rows bottom-up, 0)
    vec4 UColour; // unused here (echo only)
};
layout(location = 0) in vec3 Position;
layout(location = 1) in vec4 Colour;
layout(location = 0) out vec4 fsin_Colour;
void main()
{
    fsin_Colour = Colour;
    vec4 p = Mvp * vec4(Position.x, Position.y, -Position.z, 1.0); // levelGeometry.vert:11: z = -depth
    if (Flags.x > 0.5) { p.z = (p.z + p.w) * 0.5; }               // GL clip z [-w, w] to this backend's [0, w]
    if (Flags.y > 0.5) { p.y = -p.y; }                             // keep NDC +y at the readback's top row
    gl_Position = p;
}
