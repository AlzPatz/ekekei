//quadWarpEffect.vert
//Vertex Shader for full screen warp effect going from large render area to view area 
attribute vec2 aPosition; //already in homogenous NDC space or whatever it is called
attribute vec2 aTexCoord_View;
attribute vec2 aTexCoord_Warp;
varying vec2 vTexCoord_View;
varying vec2 vTexCoord_Warp;

void main(void) {
	vTexCoord_View = aTexCoord_View;
	vTexCoord_Warp = aTexCoord_Warp;
	gl_Position = vec4(aPosition, 0.0, 1.0);
}