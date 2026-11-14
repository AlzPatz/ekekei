//echo.vert
//Vertex shader for primative shape rendering
uniform mat4 uCameraMatrix;

attribute vec2 aPosition; 
attribute float aIntensity; 

varying float vIntensity; 

void main(void) {
	vIntensity = aIntensity;
	vec4 pos = vec4(aPosition.x, aPosition.y, -0.5, 1.0); //Ortho needs a minus, something off somewhere else, but mirrored in sprite too so we can leave
	gl_Position = uCameraMatrix * pos;
}