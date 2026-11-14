/*

function drawRequest(texture_name,
					 pos_x,
					 pos_y,
					 width,
					 height,
					 rotation,
					 depth,
					 colour_r,
					 colour_g,
					 colour_b,
					 colour_a,
					 src_rect_x0,
					 src_rect_y0,
					 src_rect_x1,
					 src_rect_y1
					) {
		this.tex = texture_name;
		this.x = pos_x;
		this.y = pos_y;
		this.w = width;
		this.h = height;
		this.d = depth;
		this.rot = rotation;
		this.col_r = colour_r;
		this.col_g = colour_g;
		this.col_b = colour_b;
		this.col_a = colour_a;
		this.x0 = src_rect_x0;
		this.y0 = src_rect_y0;
		this.x1 = src_rect_x1;
		this.y1 = src_rect_y1;
	}
	
function drawStringRequest(font_name, pos_x, pos_y, justify, size, depth, colour_r, colour_g, colour_b, colour_a) { 
	this.font = font_name;
	this.x = pos_x;
	this.y = pos_y;
	this.justify = justify;
	this.size = size;
	this.d = depth;
	this.r = colour_r;
	this.g = colour_g;
	this.b = colour_b;
	this.a = colour_a;
}

function drawRequestDebugTriangle(v0, v1, v2, depth, a, r, g, b) {
	this.v0 = v0;
	this.v1 = v1;
	this.v2 = v2;
	this.depth = depth;
	this.a = a;
	this.r = r;
	this.g = g;
	this.b = b;
	//console.log("DRAWTRI: " + this.v0 + "," + this.v1 + "," + this.v2 + "," + this.depth + "," + this.a + "," + this.r + "," + this.b + "," + this.g);
}

*/
function drawLevelTriangleRequest(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col) {
	this.v0_x = v0_x;
	this.v0_y = v0_y;
	this.v1_x = v1_x;
	this.v1_y = v1_y;
	this.v2_x = v2_x;
	this.v2_y = v2_y;
	this.depth = depth;
	this.a = col.a;
	this.r = col.r;
	this.g = col.g;
	this.b = col.b;
}

function drawDebugTriWorldRequest(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col0_a, col0_r, col0_g, col0_b, col1_a, col1_r, col1_g, col1_b, col2_a, col2_r, col2_g, col2_b) {
	this.v0_x = v0_x;
	this.v0_y = v0_y;
	this.v1_x = v1_x;
	this.v1_y = v1_y;
	this.v2_x = v2_x;
	this.v2_y = v2_y;
	this.depth = depth;
	this.a0 = col0_a;
	this.r0 = col0_r;
	this.g0 = col0_g;
	this.b0 = col0_b;
	this.a1 = col1_a;
	this.r1 = col1_r;
	this.g1 = col1_g;
	this.b1 = col1_b;
	this.a2 = col2_a;
	this.r2 = col2_r;
	this.g2 = col2_g;
	this.b2 = col2_b;
}
