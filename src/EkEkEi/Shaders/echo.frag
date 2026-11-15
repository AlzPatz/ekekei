#version 450
// echo.frag (legacy/altplayground.xyz/fx/echo.frag): gl_FragColor = uColour * vIntensity.
layout(location = 0) in float fsin_Intensity;
layout(location = 1) flat in vec4 fsin_UColour;
layout(location = 0) out vec4 fsout_Colour;
void main()
{
    fsout_Colour = fsin_UColour * fsin_Intensity;
}
