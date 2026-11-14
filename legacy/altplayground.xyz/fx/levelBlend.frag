//levelBlend.frag
//Set floating point precision
precision highp float;

uniform vec2 uShift;

uniform sampler2D uSamplerNew;
uniform sampler2D uSamplerOld;

varying vec2 vTexCoord;

void main(void) {
	vec2 coord = vTexCoord + uShift;
	//gl_FragColor = vec4(0.0, 1.0, 0.0, 1.0);
	
	if (coord.x < 0.0 || coord.x > 1.0 || coord.y < 0.0 || coord.y > 1.0 ) 
    	gl_FragColor = 0.8 * texture2D(uSamplerNew, vTexCoord);
    else
		gl_FragColor = (0.8 * texture2D(uSamplerNew, vTexCoord)) + (0.93 * texture2D(uSamplerOld, coord));
}