//echoLevelCombine.frag
//Set floating point precision
precision highp float;

uniform sampler2D uSamplerLevel;
uniform sampler2D uSamplerEcho;

varying vec2 vTexCoord;

void main(void) {
	float intensity = texture2D(uSamplerLevel, vTexCoord).g * texture2D(uSamplerEcho, vTexCoord).g;
	gl_FragColor = vec4(intensity, intensity, intensity, intensity);
}