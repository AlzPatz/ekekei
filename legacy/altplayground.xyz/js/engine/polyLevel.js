function polyLevel(index, num, verts, scaler, innerSize, type)
{
	this.index = index;
	this.type = type;
	this.num = num;
	this.verts = [];
	this.edge_normals = [];
	this.edges = [];

	this.containsParralellEdges = false;
	this.numParralellEdges = 0;
	this.parralellEdges_0 = [];
	this.parralellEdges_1 = [];


	//Check if the points given to us are in clockwise winding order:
	//HiJack this also to work out centre position of the poly
	var sum = 0;
	var sumx = 0;
	var sumy = 0;

	for(var v = 0; v < num; v++) {
		var n = v + 1;
		if (n > num -1)
			n -= num;
		sum += (verts[n].x - verts[v].x) * (verts[n].y - verts[v].y);
		sumx += verts[v].x;
		sumy += verts[v].y;
	}

	//Switch the order
	var vertStore = [];
	if(sum >= 0.0) {

		for(var v = 0; v < num; v++) {
			vertStore[v] = verts[num - v - 1];
		}
		for(var v = 0; v < num; v++) {
			verts[v] = vertStore[v];
		}
	}

	//Calc the centre
	var centrex = sumx / num;
	var centrey = sumy / num;

	//Use the store again, but this time transpose the verts, then shrink them by 10pc
	//Then calculate the edge unit vectors
	var vertInnerUnits = [];
	for(var v = 0; v < num; v++) {
		vertStore[v] = new vec2(0.9 * (verts[v].x - centrex), 0.9 * (verts[v].y - centrey));
		vertInnerUnits[v] = new vec2(vertStore[v].x - (verts[v].x - centrex), vertStore[v].y - (verts[v].y - centrey));
		vertInnerUnits[v].normalize();
	}

	var vertInnerPoints = [];
	for(var v = 0; v < num; v++) {
		//Calculate Inner Points
		var l = v - 1;
		var n = v + 1;
		if(l < 0) {
			l += num;
		}
		if(n >= num) {
			n -= num;
		}

		//Calculate Unite Vectors along this edge and the last
		var this_unit_edge = new vec2(verts[n].x - verts[v].x, verts[n].y - verts[v].y);
		this_unit_edge.normalize();

		var last_unit_edge = new vec2(verts[v].x - verts[l].x, verts[v].y - verts[l].y);
		last_unit_edge.normalize();

		//Calculate Inner Face Vectors
		var dot;

		dot = vertInnerUnits[v].dot(this_unit_edge);
		var this_unit_face = new vec2(0.0, 0.0);
		this_unit_face.x = vertInnerUnits[v].x - (this_unit_edge.x * dot);		
		this_unit_face.y = vertInnerUnits[v].y - (this_unit_edge.y * dot);	
		this_unit_face.normalize();

		//Store..
		this.edge_normals.push(new vec2(-this_unit_face.x, -this_unit_face.y));

		dot = vertInnerUnits[l].dot(last_unit_edge);
		var last_unit_face = new vec2(0.0, 0.0);
		last_unit_face.x = vertInnerUnits[l].x - (last_unit_edge.x * dot);		
		last_unit_face.y = vertInnerUnits[l].y - (last_unit_edge.y * dot);	
		last_unit_face.normalize();

		var scaled_inner_size = innerSize / scaler;

		var s0 = new vec2(verts[l].x + (scaled_inner_size * last_unit_face.x), verts[l].y + (scaled_inner_size * last_unit_face.y));
		var e0 = new vec2(verts[v].x + (scaled_inner_size * last_unit_face.x), verts[v].y + (scaled_inner_size * last_unit_face.y));
		var s1 = new vec2(verts[v].x + (scaled_inner_size * this_unit_face.x), verts[v].y + (scaled_inner_size * this_unit_face.y));
		var e1 = new vec2(verts[n].x + (scaled_inner_size * this_unit_face.x), verts[n].y + (scaled_inner_size * this_unit_face.y));

		vertInnerPoints[v] = new vec2(0.0, 0.0);
		if(!geo.calcLineIntersect(s0, e0, s1, e1, vertInnerPoints[v])) {
			console.log("Intersect Failed - Shouldn't happen");
		}
	}

	for(var v = 0; v < num; v++) {
		var n = v + 1;
		if(n >= num)
			n -= num;
		this.verts.push(new vec2(scaler * verts[v].x, scaler * verts[v].y))
		this.edges.push(new polyEdge(new vec2(scaler * verts[v].x, scaler * verts[v].y), 
									 new vec2(scaler * vertInnerPoints[v].x, scaler * vertInnerPoints[v].y), 
									 new vec2(scaler * verts[n].x, scaler * verts[n].y), 
									 new vec2(scaler * vertInnerPoints[n].x, scaler * vertInnerPoints[n].y)));
	}
	this.AABB = new aabbObject().init_verts(this.verts, this.num);

	//Tag if it has any parrelel edges
	for(var v0 = 0; v0 < num - 1; v0++) {
		for(var v1 = 1; v1 < num; v1++) {
			if((Math.abs(this.edge_normals[v0].x) == Math.abs(this.edge_normals[v1].x)) &&
				(Math.abs(this.edge_normals[v0].y) == Math.abs(this.edge_normals[v1].y))) {
					this.containsParralellEdges = true;
					this.parralellEdges_0.push(v0);
					this.parralellEdges_1.push(v1);
					this.numParralellEdges++;
			}
		}
	}

}

function polyEdge(o0, i0, o1, i1) 
{
	this.drawVerts = [];
	this.drawVertsWeight = [];

	this.drawVerts.push(o0);
	this.drawVerts.push(o1);
	this.drawVerts.push(i1);
	this.drawVerts.push(o0);
	this.drawVerts.push(i1);
	this.drawVerts.push(i0);

	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(0.0);
	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(0.0);
	this.drawVertsWeight.push(0.0);
}

/*
function polyLevel(index, num, verts, scaler, innerSize, type)
{
	this.index = index;
	this.type = type;
	this.num = num;
	this.verts = [];
	this.edges = [];

	//Check if the points given to us are in clockwise winding order:
	//HiJack this also to work out centre position of the poly
	var sum = 0;
	var sumx = 0;
	var sumy = 0;

	for(var v = 0; v < num; v++) {
		var n = v + 1;
		if (n > num -1)
			n -= num;
		sum += (verts[n].x - verts[v].x) * (verts[n].y - verts[v].y);
		sumx += verts[v].x;
		sumy += verts[v].y;
	}

	//Switch the order
	var vertStore = [];
	if(sum >= 0.0) {

		for(var v = 0; v < num; v++) {
			vertStore[v] = verts[num - v - 1];
		}
		for(var v = 0; v < num; v++) {
			verts[v] = vertStore[v];
		}
	}

	//Calc the centre
	var centrex = sumx / num;
	var centrey = sumy / num;

	//Use the store again, but this time transpose the verts, then shrink them by 10pc
	//Then calculate the edge unit vectors
	var vertInnerUnits = [];
	for(var v = 0; v < num; v++) {
		vertStore[v] = new vec2(0.9 * (verts[v].x - centrex), 0.9 * (verts[v].y - centrey));
		vertInnerUnits[v] = new vec2(vertStore[v].x - (verts[v].x - centrex), vertStore[v].y - (verts[v].y - centrey));
		vertInnerUnits[v].normalize();
	}

	for(var v = 0; v < num; v++) {
		this.verts.push(new vec2(scaler * verts[v].x, scaler * verts[v].y))
		
		var n = v + 1;
		if(n >= num) {
			n -= num;
		}

		var unit_edge = new vec2(verts[n].x - verts[v].x, verts[n].y - verts[v].y);
		unit_edge.normalize();

		//Inner point at this vertex
		var dot = vertInnerUnits[v].dot(unit_edge);
		
		var unit_edgeface = new vec2(0.0, 0.0);
		unit_edgeface.x = vertInnerUnits[v].x - (unit_edge.x * dot);		
		unit_edgeface.y = vertInnerUnits[v].y - (unit_edge.y * dot);	
		unit_edgeface.normalize();

		var scaled_inner_size = innerSize / scaler;

		var comp_of_corner = vertInnerUnits[v].dot(unit_edgeface);
		var disLong = scaled_inner_size / comp_of_corner;

		var i0 = new vec2(0.0, 0.0);
		i0.x = verts[v].x + vertInnerUnits[v].x * disLong;
		i0.y = verts[v].y + vertInnerUnits[v].y * disLong;

		//Inner point at next vertex
		comp_of_corner = vertInnerUnits[n].dot(unit_edgeface);
		disLong = scaled_inner_size / comp_of_corner;

		var i1 = new vec2(0.0, 0.0);
		i1.x = verts[n].x + vertInnerUnits[n].x * disLong;
		i1.y = verts[n].y + vertInnerUnits[n].y * disLong;

		this.edges.push(new polyEdge(new vec2(scaler * verts[v].x, scaler * verts[v].y), 
									 new vec2(scaler * i0.x, scaler * i0.y), 
									 new vec2(scaler * verts[n].x, scaler * verts[n].y), 
									 new vec2(scaler * i1.x, scaler * i1.y)));

		/*
		var b = v -1;
		var n = v + 1;
		var a = v + 2;
		if(b < 0)
			b += num;
		if(n >= num)
			n -= num;
		if(a >= num)
			a -= num;
		this.edges.push(new polyEdge(new vec2(scaler * verts[b].x, scaler * verts[b].y), 
									 new vec2(scaler * verts[v].x, scaler * verts[v].y), 
									 new vec2(scaler * verts[n].x, scaler * verts[n].y), 
									 new vec2(scaler * verts[a].x, scaler * verts[a].y), 
									 innerSize)
						);
		
		*//*
	}
	this.AABB = new aabbObject().init_verts(this.verts, this.num);
}

*/
/*
function polyEdge(vb, v0, v1, va, l) 
{
	//Clockwise Winding Required
	this.v0 = v0;
	this.v1 = v1;
	this.delta = new vec2(0.0, 0.0);
	v1.subtract(v0, this.delta);
	this.len = this.delta.length();

	this.drawVerts = [];
	this.drawVertsWeight = [];

	//Create right Vector
	this.unit = new vec2(this.delta.x, this.delta.y);
	this.unit.normalize();
	this.right = new vec2(-this.unit.y, this.unit.x);

	var bdelta = new vec2(0.0, 0.0);
	v0.subtract(vb, bdelta);
	bdelta.normalize();
	var bright = new vec2(-bdelta.y, bdelta.x);

	var adelta = new vec2(0.0, 0.0);
	va.subtract(v1, adelta);
	adelta.normalize();
	var aright = new vec2(-adelta.y, adelta.x);

	var br = new vec2(0.0, 0.0);
	this.right.add(bright, br);
	br.normalize();

	var ar = new vec2(0.0, 0.0);
	this.right.add(aright, ar);
	ar.normalize();
	
	var p0 = new vec2(v0.x, v1.y);
	var p1 = new vec2(v1.x, v1.y);
	var p2 = new vec2(v1.x + (ar.x * l), v1.y + (ar.y * l));
	var p3 = new vec2(v0.x + (br.x * l), v0.y + (br.y * l));

	this.drawVerts.push(p0);
	this.drawVerts.push(p1);
	this.drawVerts.push(p2);
	this.drawVerts.push(p0);
	this.drawVerts.push(p2);
	this.drawVerts.push(p3);

	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(0.0);
	this.drawVertsWeight.push(1.0);
	this.drawVertsWeight.push(0.0);
	this.drawVertsWeight.push(0.0);
}
*/