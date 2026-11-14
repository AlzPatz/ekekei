function rayCastResult()
{
	this.point = new vec2(0.0, 0.0);
	this.distance = 0.0;
	this.fraction = 0.0;
	this.pIndex = 0;
	this.vIndex = 0;
}

function rayCastResult_Echo()
{
	this.type; //0 = Nothing in view, clipped | 1 = Clipped | 2 = No hit unobstructed
	this.point = new vec2(0.0, 0.0);
	this.distance = 0.0;
	this.fraction = 0.0;
	this.pIndex = 0;
	this.vIndex = 0;
}

function geometryObject()
{	
	this.tempResult = new rayCastResult();
}

geometryObject.prototype.calcLineIntersect = function (s0, e0, s1, e1, out_point) {
	var D = ((s0.x - e0.x) * (s1.y - e1.y)) -
			((s0.y - e0.y) * (s1.x - e1.x));

	if(D == 0.0)
		return false; //Do not intercept

	D = 1.0 / D;

	out_point.x = D * (((s1.x-e1.x)*((s0.x*e0.y)-(s0.y*e0.x))) - 
					   ((s0.x-e0.x)*((s1.x*e1.y)-(s1.y*e1.x))));
	out_point.y = D * (((s1.y-e1.y)*((s0.x*e0.y)-(s0.y*e0.x))) - 
					   ((s0.y-e0.y)*((s1.x*e1.y)-(s1.y*e1.x))));
	return true;
}

geometryObject.prototype.rayCast_LineSegment = function(pos, unit, start, end, rayResult) {
	//https://rootllama.wordpress.com/2014/06/20/ray-line-segment-intersection-test-in-2d/
	var v1 = new vec2(pos.x - start.x, pos.y - start.y);
	var v2 = new vec2(end.x - start.x, end.y - start.y);
	var v3 = new vec2(-unit.y, unit.x);
	var t1 =  ((v2.x * v1.y) - (v2.y * v1.x)) / ((v2.x * v3.x) + (v2.y * v3.y));
	var t2 = ((v1.x * v3.x) + (v1.y * v3.y)) / ((v2.x * v3.x) + (v2.y * v3.y));

	if(t1 >= 0.0 && t2 >= 0.0 && t2 <= 1.0) {
		rayResult.point.x = pos.x + (unit.x * t1);
		rayResult.point.y = pos.y + (unit.y * t1);
		rayResult.distance = t1;
		rayResult.fraction = t2;
		return true;
	}
	return false;
}

geometryObject.prototype.rayCast_Polygon = function(pos, unit, poly, rayResult) {
	for(var v = 0;  v < poly.num; v++) {
		if(poly.edge_normals[v].dot(unit) <= 0.0) {
			var n = v + 1;
			if(n > poly.num -1) 
				n -= poly.num;
				if(this.rayCast_LineSegment(pos, unit, poly.verts[v], poly.verts[n], rayResult)) {
					rayResult.vIndex = v;
					return true;
				}
		}
	}
	 
	return false;
}

geometryObject.prototype.rayCast_NearestPolygonOfSet = function(pos, unit, num, polys, rayResult) {
	var set = false;
	for(var p = 0 ; p < num; p++) {
		var rResult = new rayCastResult();
		if(this.rayCast_Polygon(pos, unit, map.polys[polys[p]], rResult)) {
			if(!set || rResult.distance < rayResult.distance) {
				rayResult.point.x = rResult.point.x;
				rayResult.point.y = rResult.point.y;
				rayResult.distance = rResult.distance;
				rayResult.fraction = rResult.fraction;
				rayResult.vIndex = rResult.vIndex;
				rayResult.pIndex = polys[p];
				set = true;
			}
		}
	}
	return set;
}

geometryObject.prototype.rayCast_NearestPolygonOfSet_ClippedDistance = function(pos, unit, num, polys, rayResult, maxDistance) {
	var set = false;
	for(var p = 0 ; p < num; p++) {
		var rResult = new rayCastResult();
		if(this.rayCast_Polygon(pos, unit, map.polys[polys[p]], rResult)) {
			if((!set || rResult.distance < rayResult.distance) && rResult.distance <= maxDistance) {
				rayResult.point.x = rResult.point.x;
				rayResult.point.y = rResult.point.y;
				rayResult.distance = rResult.distance;
				rayResult.fraction = rResult.fraction;
				rayResult.vIndex = rResult.vIndex;
				rayResult.pIndex = polys[p];
				set = true;
			}
		}
	}
	return set;
}

geometryObject.prototype.rayCast_NearestPolyWithinBand = function(pos, unit, num, polys, minDistance, maxDistance, rayResult) {
	var valid = true;
	rayResult.distance = maxDistance;
	var clippedWithWall = false;
	for(var p = 0 ; p < num; p++) {
		if(this.rayCast_Polygon(pos, unit, map.polys[polys[p]], this.tempResult)) {
			if(this.tempResult.distance < minDistance) {
				valid = false;
				break;
			} 
			if(this.tempResult.distance > rayResult.distance) {
				continue;
			}
			clippedWithWall = true;
			rayResult.point.x = this.tempResult.point.x;
			rayResult.point.y = this.tempResult.point.y;
			rayResult.distance = this.tempResult.distance;
			rayResult.fraction = this.tempResult.fraction;
			rayResult.vIndex = this.tempResult.vIndex;
			rayResult.pIndex = polys[p];
		}
	}
	if(valid) {
		if(clippedWithWall) {
			rayResult.type = 1;
		}
		else {
			rayResult.type = 2;
		}
	}
	else {
		rayResult.type = 0;
	}
}

geometryObject.prototype.testCollision_CirclePoly = function(pos_c, rad_c, poly_verts, poly_edge_normals, num_verts, containsParralell, 
															  num_parralell, p_edges_0, p_edges_1, contact_points, contact_depths, contact_normals) {
	
	
	//Still broken a bit but fine for now

	var failed = false; //If we find any SAT test that shows a gap, then we can drop out of the rest
	var hit = false; //Only triggered in the vertex hit

	var radSq = rad_c * rad_c;
	var delta = new vec2(0.0, 0.0);
	var lenSq;

	//Vertex Test
	var p;
	var vertNormal = new vec2(0.0, 0.0);
	var deltaNormal = new vec2(0.0, 0.0);
	var contactNormal = new vec2(0.0, 0.0);
	var cDepth;

	//SAT Test
	var smallestDepth = -1.0;
	var smallestVertex = -1;
	var smallestNormal = new vec2(0.0, 0.0);
	var result;
	var unit;
	var smallestIsEdge = false;

	var closestVert = -1;
	var closestDis = 0.0;
	var closeDelta = new vec2(0.0, 0.0);

	for(var v = 0; v < num_verts; v++) {
		p = v - 1;
		if(p < 0)
			p = num_verts - 1;

		//Test Vertex Inside Circle

		vertNormal.x = poly_edge_normals[v].x + poly_edge_normals[p].x;
		vertNormal.y = poly_edge_normals[v].y + poly_edge_normals[p].y;
		vertNormal.normalize();

		poly_verts[v].subtract(pos_c, delta);
		lenSq = delta.lengthSquared();

		// if(lenSq < radSq) {
		// 	hit = true;
		// 	deltaNormal.x = delta.x;
		// 	deltaNormal.y = delta.y;
		// 	deltaNormal.normalize();

		// 	if(vertNormal.dot(deltaNormal) <= 0.0) {
		// 		cDepth = rad_c - delta.length();
		// 		contactNormal.x = -deltaNormal.x;
		// 		contactNormal.y = -deltaNormal.y;
		// 	}
		// 	else {
		// 		cDepth = (2.0 * rad_c) - delta.length();
		// 		contactNormal.x = deltaNormal.x;
		// 		contactNormal.y = deltaNormal.y;
		// 	}

		// 	contact_points.push(new vec2(poly_verts[v].x, poly_verts[v].y));
		// 	contact_normals.push(contactNormal);
		// 	contact_depths.push(cDepth);
		// }

		//Test Collision using SAT
		result = this.SAT_CirclePoly(pos_c, rad_c, num_verts, poly_verts, poly_edge_normals[v]);
		if(result <= 0.0) {
			failed = true;
		}
		else {
			if(smallestVertex == -1 || result < smallestDepth) {
				smallestIsEdge = true;
				smallestDepth = result;
				smallestVertex = v;
				smallestNormal.x = poly_edge_normals[v].x;
				smallestNormal.y = poly_edge_normals[v].y;
			}
		}

		if(closestVert == -1) {
			closestVert = v;
			closeDelta.x = pos_c.x - poly_verts[v].x;
			closeDelta.y = pos_c.y - poly_verts[v].y;
			closestDis = closeDelta.lengthSquared();
		}
		else {
			closeDelta.x = pos_c.x - poly_verts[v].x;
			closeDelta.y = pos_c.y - poly_verts[v].y;
			if( closeDelta.lengthSquared() < closestDis) {
				closestVert = v;
				closestDis = closeDelta.lengthSquared();
			}
		}

		//Drop the loop if we failed
		if(failed)
			break;
	}

	if(!failed) {
		unit = new vec2(pos_c.x - poly_verts[closestVert].y, pos_c.y - poly_verts[closestVert].y);
		unit.normalize();
		result = this.SAT_CirclePoly(pos_c, rad_c, num_verts, poly_verts, unit);
		if(result <= 0.0) {
			failed = true;
		}
		else {
			if(smallestVertex == -1 || result < smallestDepth) {
				smallestIsEdge = false;
				smallestDepth = result;
				smallestVertex = v;
				smallestNormal.x = unit.x;
				smallestNormal.y = unit.y;
			}
		}
	}

	if(!failed && smallestVertex != -1 && smallestDepth > 0.0) {
		//SAT Hit

		if(containsParralell && smallestIsEdge) {
					var opp;
					var n_orr;
					var n_opp;
					var mid_orr = new vec2(0.0, 0.0);
					var mid_opp = new vec2(0.0, 0.0);
					var d_orr = new vec2(0.0, 0.0);
					var d_opp = new vec2(0.0, 0.0);
					for(var e = 0; e < num_parralell; e++) {
						if(smallestVertex == p_edges_0[e] || smallestVertex == p_edges_1[e]) {
							if(smallestVertex == p_edges_0[e])
								opp = p_edges_1[e];
							else 
								opp = p_edges_0[e];
							
							n_orr = smallestVertex + 1;
							if(n_orr >= num_verts)
								n_orr -= num_verts;

							n_opp = opp + 1;
							if(n_opp >= num_verts)
								n_opp -= num_verts;

							mid_orr.x = poly_verts[smallestVertex].x;
							mid_orr.y = poly_verts[smallestVertex].y;

							mid_orr.x += 0.5 * (poly_verts[n_orr].x - poly_verts[smallestVertex].x);
							mid_orr.y += 0.5 * (poly_verts[n_orr].y - poly_verts[smallestVertex].y);

							mid_opp.x = poly_verts[opp].x;
							mid_opp.y = poly_verts[opp].y;

							mid_opp.x += 0.5 * (poly_verts[n_opp].x - poly_verts[opp].x);
							mid_opp.y += 0.5 * (poly_verts[n_opp].y - poly_verts[opp].y);

							d_orr.x = pos_c.x - mid_orr.x;
							d_orr.y = pos_c.y - mid_orr.y;

							d_opp.x = pos_c.x - mid_opp.x;
							d_opp.y = pos_c.y - mid_opp.y;

							if(d_orr.lengthSquared() > d_opp.lengthSquared()) {
								smallestVertex = opp;
								smallestNormal.x = poly_edge_normals[smallestVertex].x;
								smallestNormal.y = poly_edge_normals[smallestVertex].y;
							}
						}
					}
				}

				if(smallestIsEdge) {
					var next = smallestVertex + 1;
					if(next > num_verts - 1)
						next -= num_verts;

					if(!this.checkCircleOverlapsLine(smallestNormal, poly_verts[smallestVertex], poly_verts[next], pos_c, rad_c)) {
						var mid = new vec2(0.5 * (poly_verts[smallestVertex].x + poly_verts[next].x), 0.5 * (poly_verts[smallestVertex].y + poly_verts[next].y));
						var del = new vec2(0.0, 0.0);
						pos_c.subtract(mid, del);
						del.normalize();
						if(del.dot(smallestNormal) < 0.0) {
							smallestNormal.x = -smallestNormal.x;
							smallestNormal.y = -smallestNormal.y;
						}
					}
				}

				//Create the contact from the SAT
				contact_normals.push(smallestNormal);
				contact_depths.push(smallestDepth);
				contact_points.push(new vec2(pos_c.x - (smallestNormal.x * (rad_c - smallestDepth)), 
											 pos_c.y - (smallestNormal.y * (rad_c - smallestDepth))));
				
			}

			return (!failed) && (hit || (smallestVertex != -1));
	}

geometryObject.prototype.checkCircleOverlapsLine = function(normal, start, end, pos, rad) {
	var l0 = start.dot(normal);
	var l1 = end.dot(normal);

	var p0 = new vec2(pos.x + (normal.x * rad), pos.y + (normal.y * rad));
	var p1 = new vec2(pos.x - (normal.x * rad), pos.y - (normal.y * rad));

	var s0 = p0.dot(normal);
	var s1 = p1.dot(normal);

	var lmin = l0;
	var lmax = l1;
	if(lmin > lmax) {
		lmin = l1;
		lmax = l0;
	}

	var smin = s0;
	var smax = s1;
	if(smin > smax) {
		smin = s1;
		smax = s0;
	}

	return (lmin >= smin && lmin <= smax) ||
	       (lmax >= smin && lmax <= smax) ||
	       (smin >= lmin && smin <= lmax) ||
	       (smax >= lmin && smax <= lmax);
}

geometryObject.prototype.SAT_CirclePoly = function(pos_c, rad_c, num_verts, poly_verts, tocheck) {
	var first = true;
	var overlap = -1.0;

	var dis;
	var a_max;
	var a_min;
	var b_max;
	var b_min;

	for(var v = 0; v < num_verts; v++) {
		dis = poly_verts[v].dot(tocheck);
		if(first) {
			a_min = dis;
			a_max = dis;
			first = false;
		} 
		else {
			if(dis < a_min)
				a_min = dis;
			if(dis > a_max)
				a_max = dis;
		}
	}
	
	b_max = pos_c.dot(tocheck);
	b_max += rad_c;
	b_min = b_max - (2.0 * rad_c);

	 //Check 1d collision
    if (b_max < a_max && b_max > a_min)
    {
        if (b_min > a_min)
        {
            overlap = b_max - b_min;
        }
        else
        {
            overlap = b_max - a_min;
        }
    }
    else if (b_min > a_min && b_min < a_max)
    {
        if (b_max > a_max)
        {
            overlap = a_max - b_min;
        }
        else
        {
            overlap = b_max - b_min;
        }
    }
    else if (a_max < b_max && a_max > b_min)
    {
        if (a_min > b_min)
        {
            overlap = a_max - a_min;
        }
        else
        {
            f_overlap = a_max - b_min;
        }
    }
    else if (a_min > b_min && a_min < b_max)
    {
        if (a_max > b_max)
        {
            overlap = b_max - a_min;
        }
        else
        {
            overlap = a_max - a_min;
        }
    }

    return overlap; //Returns -1 if there is a space
}
