//echo.frag
//Fragment Shader for coloured primative rendering
#ifdef GL_ES
precision highp float;
#endif

uniform vec4 uColour;
varying float vIntensity;

void main(void) {
	gl_FragColor = uColour * vIntensity;
}