//shockwave.frag
//Fragment Shader for 'shockwave' rendering
#ifdef GL_ES
precision highp float;
#endif

uniform sampler2D uSampler;

varying vec2 vTexCoord;
varying float vIntensity;

void main(void) {
	vec4 col = texture2D(uSampler, vTexCoord);
	col.g -= 0.5;
	col.b -= 0.5;
	col.g *= vIntensity;
	col.b *= vIntensity;
	col.g += 0.5;
	col.b += 0.5;
	gl_FragColor = col;
}