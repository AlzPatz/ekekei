//warpEffect.frag
//Set floating point precision
precision highp float;

uniform float uWarpFactor;

uniform sampler2D uSamplerLevel;
uniform sampler2D uSamplerWarp;

varying vec2 vTexCoord_Warp;
varying vec2 vTexCoord_View;

void main(void) {
	vec2 shift = texture2D(uSamplerWarp, vTexCoord_Warp).gb;
	shift -= vec2(0.5, 0.5);
	shift *= 2.0 * uWarpFactor;
	gl_FragColor = texture2D(uSamplerLevel, vTexCoord_View + shift);
}