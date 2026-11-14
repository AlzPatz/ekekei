//Debug Triangle World.frag
//Fragment Shader for coloured primative rendering
#ifdef GL_ES
precision highp float;
#endif

varying vec4 vColour;

void main(void) {
	gl_FragColor = vColour;
}