//Debug Triangle World.vert
//Vertex shader for primative shape rendering
uniform mat4 uCameraMatrix;
attribute vec3 aPosition; 
attribute vec4 aColour; 

varying vec4 vColour; 

void main(void) {
	vColour = aColour;
	vec4 pos = vec4(aPosition.x, aPosition.y, -aPosition.z + 0.1, 1.0); //Ortho needs a minus, something off somewhere else, but mirrored in sprite too so we can leave
	gl_Position = uCameraMatrix * pos;
}