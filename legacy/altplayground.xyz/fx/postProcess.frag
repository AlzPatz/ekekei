//postProcess.frag

//Set floating point precision
precision highp float;

/*
Saturation / HDR Colour
Blur / Fuzz?
Blue/Colour leach
Vignette
Shudder / cracks / static
Sepia/grascale ?
*/

const vec2 divx = vec2(1.0 / 800.0, 0.0);
const vec2 divy = vec2(0.0, 1.0 / 800.0);

const float multi_one = 1.0 / 8.0;
const float multi_two = 1.0 / 16.0;

struct parameters {
	float time;
	float blur;
};
uniform parameters params;

uniform sampler2D uSamplerGame;
uniform sampler2D uSamplerNoise;

varying vec2 vTexCoord;

//Set floating point precision
#ifdef GL_ES
		precision highp float;
#endif

void main(void) {
	//Generate Static
	vec2 vStaticCoord = vTexCoord + (200.0 * params.time * vec2(0.7, 0.3) * vTexCoord);
	float rndr = texture2D(uSamplerNoise, vStaticCoord).r;
	vStaticCoord += vec2(0.8 * rndr, 0.1 * rndr);
	float rndg = texture2D(uSamplerNoise, vStaticCoord).r;
	float rndf = texture2D(uSamplerNoise, vec2(rndr, rndg)).r;
	vec4 noise_colour = vec4(rndf, rndf, rndf, 1.0);

	vec4 col = vec4(0.0, 0.0, 0.0, 0.0);
	float multi = multi_one * params.blur;

	//Stage One Blur	
	col += texture2D(uSamplerGame, vTexCoord + divx);
	col += texture2D(uSamplerGame, vTexCoord - divx);
	col += texture2D(uSamplerGame, vTexCoord + divy);
	col += texture2D(uSamplerGame, vTexCoord - divy);
	col += texture2D(uSamplerGame, vTexCoord + divx + divy);
	col += texture2D(uSamplerGame, vTexCoord + divx - divy);
	col += texture2D(uSamplerGame, vTexCoord - divx + divy);
	col += texture2D(uSamplerGame, vTexCoord - divx - divy);
	col *= multi;

	gl_FragColor = 0.8 * ((0.6 * col) + (0.4 * noise_colour));
}