//quadTexture.vert
//Vertex Shader for full screen quad effect 
attribute vec2 aPosition; //already in homogenous NDC space or whatever it is called
attribute vec2 aTexCoord;
varying vec2 vTexCoord;
void main(void) {
	vTexCoord = aTexCoord;
	gl_Position = vec4(aPosition, 0.0, 1.0);
}