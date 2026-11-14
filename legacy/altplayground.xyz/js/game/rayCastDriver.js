function rayCastDriverObject(ekcore){
    this.ekCore = ekcore;
	this.unit = new vec2(0.0, 0.0);
	this.inner_unit = new vec2(0.0, 0.0);
	this.refine_unit = new vec2(0.0, 0.0);
	this.pos = new vec2(0.0, 0.0);
	this.result = new rayCastResult();
	this.inner_result = new rayCastResult();
	this.refine_result = new rayCastResult();
    this.t_result = new rayCastResult();
	this.numDivs;
	this.scanDelta;
	this.numRefineSteps = 4;
    this.edgeRefineFactor = 0.99;
    this.twoPi = 2.0 * Math.PI;

    this.max_divisions = 360;
    this.aBuffer = 24;
    this.aSize = this.max_divisions + this.aBuffer;
    this.lineOfSightTriangles_v0_x = new Float32Array(this.aSize);
    this.lineOfSightTriangles_v0_y = new Float32Array(this.aSize);
    this.lineOfSightTriangles_v1_x = new Float32Array(this.aSize);
    this.lineOfSightTriangles_v1_y = new Float32Array(this.aSize);
    this.lineOfSightTriangles_v2_x = new Float32Array(this.aSize);
    this.lineOfSightTriangles_v2_y = new Float32Array(this.aSize);
    this.num_lineOfSightTriangles;

    //Skew refinement
    this.maxdelta = 4.0;
    this.maxdeltasq = this.maxdelta * this.maxdelta;

    this.edgePolys_skewed = true; //Although set on each scanArea call()
    this.edgePolys_p0_x = new Float32Array(this.aSize);
    this.edgePolys_p0_y = new Float32Array(this.aSize);
    this.edgePolys_p1_x = new Float32Array(this.aSize);
    this.edgePolys_p1_y = new Float32Array(this.aSize);
    this.edgePolys_n0_x = new Float32Array(this.aSize);
    this.edgePolys_n0_y = new Float32Array(this.aSize);
    this.edgePolys_n1_x = new Float32Array(this.aSize);
    this.edgePolys_n1_y = new Float32Array(this.aSize);
    this.edgePolys_f_x = new Float32Array(this.aSize);
    this.edgePolys_f_y = new Float32Array(this.aSize);
    this.edgePolys_f0 = new Float32Array(this.aSize);
    this.edgePolys_f1 = new Float32Array(this.aSize);
    this.edgePolys_pIndex = new Int32Array(this.aSize);
    this.edgePolys_vIndex = new Int32Array(this.aSize);
    this.num_edgePolys;    

    this.stitchPoints_x = new Float32Array(this.aSize);
    this.stitchPoints_y = new Float32Array(this.aSize);
    this.num_stitchPoints;

    this.blankArchPoints_x = new Float32Array(this.aSize);
    this.blankArchPoints_y = new Float32Array(this.aSize);
    this.num_blankArchPoints;
    //Additional working 
    this.t_n;
    this.t_hitNewBlank;
    this.t_unit;
    this.e_norm_A = new vec2();
    this.e_norm_B = new vec2();
}

rayCastDriverObject.prototype.scanArea = function(pos, radius, num_divisions, edge_skewed) {
    this.edgePolys_skewed = edge_skewed;
	this.pos = pos;
	this.complete = false;
	this.angle = 0.0;
	this.hit = false;
	this.num = map.tree.numFoundPolys;
	this.polys = map.tree.foundPolys;
	this.radius = radius;
	this.numDivs = num_divisions;
    this.num_lineOfSightTriangles = 0;
    this.num_edgePolys = 0;
    this.num_stitchPoints = 0;
    if(this.numDivs > this.max_divisions) {
        this.numDivs = this.max_divisions;
    }
	this.scanDelta = this.twoPi * (1.0 / num_divisions); 

	while(!this.complete) {
		if(this.angle >= this.twoPi) {
            this.angle = this.twoPi;
            this.complete = true;  
        }

        this.unit.x = Math.sin(this.angle);
        this.unit.y = Math.cos(this.angle);
        this.hit = geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.unit, this.num, this.polys, this.result, this.radius);
        if(!this.complete)
        {
            if(this.hit) {
                this.scanToEndOfPolyEdge(this.result);
            }
            else {
                this.scanToEndOfBlank(this.result);
            }   
        }
	}
    this.stitchTogetherLineOfSightPolygons();
    this.refineEdgePolys();
}

rayCastDriverObject.prototype.scanToEndOfPolyEdge = function(result) {
    this.inner_angle = this.angle;
    this.cont = false;
    this.endhit = false;
    while(!this.cont) {
        this.inner_angle += this.scanDelta;
        if(this.inner_angle >= this.twoPi) {
            this.inner_angle = this.twoPi;
            this.endhit = true;
        }
        this.inner_unit = new vec2(Math.sin(this.inner_angle), Math.cos(this.inner_angle));
        if(geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.inner_unit, this.num, this.polys, this.inner_result, this.radius)){
            if(result.pIndex == this.inner_result.pIndex && result.vIndex == this.inner_result.vIndex) {
                if(this.endhit) {
                    //Have Hit Same Poly. It is also the end of the circular rotation
                    this.cont = true;
                    this.complete = true;
                    this.createLineOfSightPoly(result, this.inner_result);
                }
                else {
                    //Have Hit Same Poly. It is not the end of the circular rotation    
                    //::::Ain't Gotsta Do A Ting::::    
                }
            }
            else {  
                //Have Hit a Different Poly or Edge
                this.cont = true;
                this.angle = this.inner_angle;
                if(this.endhit) {
                    this.complete = true;
                }
                this.refineIntersection(result, this.inner_result);
                this.createLineOfSightPoly(result, this.inner_result);
            }
        }
        else {
            //Have Hit a Blank Area
            this.cont = true;
            this.angle = this.inner_angle;
            if(this.endhit) {
                this.complete = true;
            }
            this.refineIntersection(result, this.inner_result);
            this.createLineOfSightPoly(result, this.inner_result);
        }
    }
}

rayCastDriverObject.prototype.refineIntersection = function(rPolyA, rPolyB) {
    this.angle_1 = this.angle;
    this.angle_0 = this.angle_1 - this.scanDelta;
    //Grab an end point guaranteed to be on the edge of a shape
    this.refine_unit = new vec2(Math.sin(this.angle_0), Math.cos(this.angle_0));
    if(!geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.refine_unit, this.num, this.polys, rPolyB, this.radius)) {
        console.log("Should not get here");
    }
    for(var t = 0; t < this.numRefineSteps; t++) {
        this.angle_m = 0.5 * (this.angle_0 + this.angle_1);
        this.refine_unit = new vec2(Math.sin(this.angle_m), Math.cos(this.angle_m));
        if(geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.refine_unit, this.num, this.polys, this.refine_result, this.radius)) {
            if(this.refine_result.pIndex == rPolyA.pIndex && this.refine_result.vIndex == rPolyA.vIndex) {
                //Hit on the rPolyA Edge
                this.angle_0 = this.angle_m;
                rPolyB.distance = this.refine_result.distance;
                rPolyB.point.x = this.refine_result.point.x;
                rPolyB.point.y = this.refine_result.point.y;
                rPolyB.fraction = this.refine_result.fraction;
                rPolyB.pIndex = this.refine_result.pIndex;
                rPolyB.vIndex = this.refine_result.vIndex;
            }
            else {
                //Hit on a different Edge (could be rPolyB, buit now we don't care)
                this.angle_1  = this.angle_m;
                this.angle = this.angle_1;
            }
        }
        else {
            //Hit blank
            this.angle_1  = this.angle_m;
            this.angle = this.angle_1;
        }
    }
}

rayCastDriverObject.prototype.createLineOfSightPoly = function(rPolyA, rPolyB) {
    //The results are confirmed to be the two ends of a section of the same poly
    if(rPolyA.fraction < rPolyB.fraction) {
        this.checkSnapStart(rPolyA);
        this.checkSnapEnd(rPolyB);
    }
    else {
        this.checkSnapStart(rPolyB);
        this.checkSnapEnd(rPolyA);
    }

    this.lineOfSightTriangles_v0_x[this.num_lineOfSightTriangles] = this.pos.x;
    this.lineOfSightTriangles_v0_y[this.num_lineOfSightTriangles] = this.pos.y;
    this.lineOfSightTriangles_v1_x[this.num_lineOfSightTriangles] = rPolyA.point.x;
    this.lineOfSightTriangles_v1_y[this.num_lineOfSightTriangles] = rPolyA.point.y;
    this.lineOfSightTriangles_v2_x[this.num_lineOfSightTriangles] = rPolyB.point.x;
    this.lineOfSightTriangles_v2_y[this.num_lineOfSightTriangles] = rPolyB.point.y;
    this.num_lineOfSightTriangles++;

    if(this.edgePolys_skewed) {
        this.e_norm_A.x = rPolyA.point.x - this.pos.x;
        this.e_norm_A.y = rPolyA.point.y - this.pos.y;
        this.e_norm_A.normalize();
        this.e_norm_B.x = rPolyB.point.x - this.pos.x;
        this.e_norm_B.y = rPolyB.point.y - this.pos.y;
        this.e_norm_B.normalize();

        this.edgePolys_p0_x[this.num_edgePolys] = rPolyA.point.x;
        this.edgePolys_p0_y[this.num_edgePolys] = rPolyA.point.y;
        this.edgePolys_p1_x[this.num_edgePolys] = rPolyB.point.x;        
        this.edgePolys_p1_y[this.num_edgePolys] = rPolyB.point.y;
        this.edgePolys_n0_x[this.num_edgePolys] = this.e_norm_A.x;
        this.edgePolys_n0_y[this.num_edgePolys] = this.e_norm_A.y;
        this.edgePolys_n1_x[this.num_edgePolys] = this.e_norm_B.x;
        this.edgePolys_n1_y[this.num_edgePolys] = this.e_norm_B.y;
        this.edgePolys_f0[this.num_edgePolys] = rPolyA.fraction;
        this.edgePolys_f1[this.num_edgePolys] = rPolyB.fraction;
        this.edgePolys_f_x[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].x;
        this.edgePolys_f_y[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].y;
        this.edgePolys_pIndex[this.num_edgePolys] = rPolyA.pIndex;
        this.edgePolys_vIndex[this.num_edgePolys] = rPolyA.vIndex;
        this.num_edgePolys++;
    }
    else {
        this.edgePolys_p0_x[this.num_edgePolys] = rPolyA.point.x;
        this.edgePolys_p0_y[this.num_edgePolys] = rPolyA.point.y;
        this.edgePolys_p1_x[this.num_edgePolys] = rPolyB.point.x;        
        this.edgePolys_p1_y[this.num_edgePolys] = rPolyB.point.y;
        this.edgePolys_n0_x[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].x;
        this.edgePolys_n0_y[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].y;
        this.edgePolys_n1_x[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].x;
        this.edgePolys_n1_y[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].y;
        this.edgePolys_f0[this.num_edgePolys] = rPolyA.fraction;
        this.edgePolys_f1[this.num_edgePolys] = rPolyB.fraction;
        this.edgePolys_f_x[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].x;
        this.edgePolys_f_y[this.num_edgePolys] = -map.polys[rPolyA.pIndex].edge_normals[rPolyA.vIndex].y;
        this.edgePolys_pIndex[this.num_edgePolys] = rPolyA.pIndex;
        this.edgePolys_vIndex[this.num_edgePolys] = rPolyA.vIndex;
        this.num_edgePolys++;
    }

    this.stitchPoints_x[this.num_stitchPoints] = rPolyA.point.x;
    this.stitchPoints_y[this.num_stitchPoints] = rPolyA.point.y;
    this.num_stitchPoints++;
    this.stitchPoints_x[this.num_stitchPoints] = rPolyB.point.x;
    this.stitchPoints_y[this.num_stitchPoints] = rPolyB.point.y;
    this.num_stitchPoints++;
}

rayCastDriverObject.prototype.checkSnapStart = function(result) {
    if(result.fraction < this.scanToleranceToEdge_Min)
    {
        result.fraction = 0.0;
        result.point.x = map.polys[result.pIndex].verts[result.vIndex].x;
        result.point.y = map.polys[result.pIndex].verts[result.vIndex].y;
    }
}

rayCastDriverObject.prototype.checkSnapEnd = function(result) {
    if(result.fraction > this.scanToleranceToEdge_Max)
    {
        result.fraction = 1.0;
        this.t_n = result.vIndex + 1;
        if(this.t_n >= map.polys[result.pIndex].num) {
            this.t_n = 0;
        }
        result.point.x = map.polys[result.pIndex].verts[this.t_n].x;
        result.point.y = map.polys[result.pIndex].verts[this.t_n].y;
    }
}

rayCastDriverObject.prototype.scanToEndOfBlank = function(result) {
    this.inner_angle = this.angle;
    this.cont = false;
    this.num_blankArchPoints = 0;
    this.endhit = false;
    //Add first blank bit
    this.inner_unit = new vec2(Math.sin(this.inner_angle), Math.cos(this.inner_angle));
    this.blankArchPoints_x[this.num_blankArchPoints] = this.pos.x + (this.inner_unit.x * this.radius);
    this.blankArchPoints_y[this.num_blankArchPoints] = this.pos.y + (this.inner_unit.y * this.radius);
    this.num_blankArchPoints++;

    while(!this.cont) {
        this.inner_angle += this.scanDelta;
        if(this.inner_angle >= this.twoPi) {
            this.inner_angle = this.twoPi;
            this.endhit = true;
        }
        this.inner_unit = new vec2(Math.sin(this.inner_angle), Math.cos(this.inner_angle));
        if(geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.inner_unit, this.num , this.polys, this.t_result, this.radius)){
            this.angle = this.inner_angle;
            this.refineIntersection_BlankPoly(result);
            this.createBlankArcPoly();
            this.cont = true;
        }
        else {
            this.blankArchPoints_x[this.num_blankArchPoints] = this.pos.x + (this.inner_unit.x * this.radius);
            this.blankArchPoints_y[this.num_blankArchPoints] = this.pos.y + (this.inner_unit.y * this.radius);
            this.num_blankArchPoints++;
            if(this.endhit) {
                this.createBlankArcPoly();
                this.cont = true;
                this.complete = true;
            }
        }
    }
}

rayCastDriverObject.prototype.refineIntersection_BlankPoly = function(rBlank) {
    this.t_hitNewBlank = false;
    this.angle_1 = this.angle;
    this.angle_0 = this.angle_1 - this.scanDelta;
    for(var t = 0; t < this.numRefineSteps; t++) {
        this.angle_m = 0.5 * (this.angle_0 + this.angle_1);
        this.t_unit = new vec2(Math.sin(this.angle_m), Math.cos(this.angle_m));
        if(geo.rayCast_NearestPolygonOfSet_ClippedDistance(this.pos, this.t_unit, this.num, this.polys, this.t_result, this.radius)) {
            this.angle = this.angle_m;        
            this.angle_1  = this.angle_m;
        }
        else {
            this.t_hitNewBlank = true;
            this.angle_0 = this.angle_m;
        }
    }
    if(this.t_hitNewBlank) {
        this.blankArchPoints_x[this.num_blankArchPoints] = this.pos.x + (this.t_unit.x * this.radius);
        this.blankArchPoints_y[this.num_blankArchPoints] = this.pos.y + (this.t_unit.y * this.radius);
        this.num_blankArchPoints++;
    }
}

rayCastDriverObject.prototype.createBlankArcPoly = function() {
        for(var n = 0; n < this.num_blankArchPoints - 1; n++) {
                var m = n + 1;
                this.lineOfSightTriangles_v0_x[this.num_lineOfSightTriangles] = this.pos.x;
                this.lineOfSightTriangles_v0_y[this.num_lineOfSightTriangles] = this.pos.y;
                this.lineOfSightTriangles_v1_x[this.num_lineOfSightTriangles] = this.blankArchPoints_x[n];
                this.lineOfSightTriangles_v1_y[this.num_lineOfSightTriangles] = this.blankArchPoints_y[n];
                this.lineOfSightTriangles_v2_x[this.num_lineOfSightTriangles] = this.blankArchPoints_x[m];
                this.lineOfSightTriangles_v2_y[this.num_lineOfSightTriangles] = this.blankArchPoints_y[m];
                this.num_lineOfSightTriangles++;
        }

        this.stitchPoints_x[this.num_stitchPoints] = this.blankArchPoints_x[0];
        this.stitchPoints_y[this.num_stitchPoints] = this.blankArchPoints_y[0];
        this.num_stitchPoints++;
        this.stitchPoints_x[this.num_stitchPoints] = this.blankArchPoints_x[this.num_blankArchPoints - 1];
        this.stitchPoints_y[this.num_stitchPoints] = this.blankArchPoints_y[this.num_blankArchPoints - 1];
        this.num_stitchPoints++;
}

rayCastDriverObject.prototype.stitchTogetherLineOfSightPolygons = function() {
    var m = 0;
    for(var n = 1; n <  this.num_stitchPoints; n+=2) {
        m = n + 1;
        if(m >= this.num_stitchPoints) {
            m = 0;
        }

        this.lineOfSightTriangles_v0_x[this.num_lineOfSightTriangles] = this.pos.x;
        this.lineOfSightTriangles_v0_y[this.num_lineOfSightTriangles] = this.pos.y;
        this.lineOfSightTriangles_v1_x[this.num_lineOfSightTriangles] = this.stitchPoints_x[n];
        this.lineOfSightTriangles_v1_y[this.num_lineOfSightTriangles] = this.stitchPoints_y[n];
        this.lineOfSightTriangles_v2_x[this.num_lineOfSightTriangles] = this.stitchPoints_x[m];
        this.lineOfSightTriangles_v2_y[this.num_lineOfSightTriangles] = this.stitchPoints_y[m];
        this.num_lineOfSightTriangles++;    
    }
}
 
rayCastDriverObject.prototype.refineEdgePolys = function() {
    //Only makes sense if we are doing the skewed quasi-3D wall polys...
    var deltax_0;
    var deltay_0;
    var deltax_1;
    var deltay_1;
    var deltax_2;
    var deltay_2;
    var deltax_3;
    var deltay_3;

    var delta_0;
    var delta_1;
    var delta_2;
    var delta_3;

    if(!this.edgePolys_skewed || !this.ekCore.draw_walls) {
        return;
    }

    var e1;
    var pass;
    for(var e0 = 0; e0 < this.num_edgePolys; e0++) {
        if(this.edgePolys_pIndex[e0] ==  -1) {
            continue;
        }
        e1 = e0 + 1;
        if(e1 >= this.num_edgePolys) {
            e1 = 0;
        }
        pass = true;
        while(this.edgePolys_pIndex[e1] == -1) {
            e1 = e1 + 1;
            if(e1 >= this.num_edgePolys) {
                pass = false;
                break;
            }
        }
        if(!pass) {
            continue;
        }

        deltax_0 = this.edgePolys_p1_x[e1] - this.edgePolys_p0_x[e0];
        deltay_0 = this.edgePolys_p1_y[e1] - this.edgePolys_p0_y[e0];
        deltax_1 = this.edgePolys_p1_x[e0] - this.edgePolys_p0_x[e1];
        deltay_1 = this.edgePolys_p1_y[e0] - this.edgePolys_p0_y[e1];
        deltax_2 = this.edgePolys_p0_x[e1] - this.edgePolys_p0_x[e0];
        deltay_2 = this.edgePolys_p0_y[e1] - this.edgePolys_p0_y[e0];
        deltax_3 = this.edgePolys_p1_x[e0] - this.edgePolys_p1_x[e1];
        deltay_3 = this.edgePolys_p1_y[e0] - this.edgePolys_p1_y[e1];

        delta_0 = (deltax_0 * deltax_0) + (deltay_0 * deltay_0);
        delta_1 = (deltax_1 * deltax_1) + (deltay_1 * deltay_1);
        delta_2 = (deltax_2 * deltax_2) + (deltay_2 * deltay_2);
        delta_3 = (deltax_3 * deltax_3) + (deltay_3 * deltay_3);

        if((delta_0 > this.maxdeltasq) && (delta_1 > this.maxdeltasq) && (delta_2 > this.maxdeltasq) && (delta_3 > this.maxdeltasq)) {
            continue;
        }

        if(this.edgePolys_p1_x[e1] - this.edgePolys_p0_x[e0])

        this.sProduct = (this.edgePolys_f_x[e0] * this.edgePolys_f_x[e1])  + (this.edgePolys_f_y[e0] * this.edgePolys_f_y[e1]);
        /*
        if(this.sProduct < 0.0) {
            this.sProduct = -this.sProduct;
        }
        */

        if(this.sProduct > this.edgeRefineFactor) {
            this.edgePolys_p1_x[e0] = this.edgePolys_p1_x[e1];
            this.edgePolys_p1_y[e0] = this.edgePolys_p1_y[e1];
            this.edgePolys_n1_x[e0] = this.edgePolys_n1_x[e1];
            this.edgePolys_n1_y[e0] = this.edgePolys_n1_y[e1];
            this.edgePolys_f0[e0] = this.edgePolys_f0[e1];
            this.edgePolys_f1[e0] = this.edgePolys_f1[e1];
            this.edgePolys_f_x[e0] = this.edgePolys_f_x[e1];
            this.edgePolys_f_y[e0] = this.edgePolys_f_y[e1];
            this.edgePolys_pIndex[e1] = -1;
        }
    }
}

rayCastDriverObject.prototype.submitLevelRenderRequests = function() {
    if(this.ekCore.draw_floor) {
        //Draw Floor
        for(var t =0; t < this.num_lineOfSightTriangles; t++) {
            graphics.requestDraw_LevelTriangle(this.lineOfSightTriangles_v0_x[t],
                                               this.lineOfSightTriangles_v0_y[t],
                                               this.lineOfSightTriangles_v1_x[t],
                                               this.lineOfSightTriangles_v1_y[t],
                                               this.lineOfSightTriangles_v2_x[t],
                                               this.lineOfSightTriangles_v2_y[t], 
                                               this.ekCore.depth_floor,
                                               this.ekCore.col_floor);
        }

    }

    if(!this.ekCore.draw_walls) {
        return;
    }

    //Draw Walls
    var p2_x, p2_y, p3_x, p3_y;
    for(var e = 0; e < this.num_edgePolys; e++) {
        if(this.edgePolys_pIndex[e] == -1) {
            continue;
        }
        p2_x = this.edgePolys_p0_x[e] + (this.edgePolys_n0_x[e] * this.ekCore.wall_render_height);
        p2_y = this.edgePolys_p0_y[e] + (this.edgePolys_n0_y[e] * this.ekCore.wall_render_height);
        p3_x = this.edgePolys_p1_x[e] + (this.edgePolys_n1_x[e] * this.ekCore.wall_render_height);
        p3_y = this.edgePolys_p1_y[e] + (this.edgePolys_n1_y[e] * this.ekCore.wall_render_height);

        //Triangles: 0,3,1 and 0,2,3

        graphics.requestDraw_LevelTriangle(this.edgePolys_p0_x[e],
                                           this.edgePolys_p0_y[e],
                                           p3_x,
                                           p3_y,
                                           this.edgePolys_p1_x[e],
                                           this.edgePolys_p1_y[e],
                                           this.ekCore.depth_wall,
                                           this.ekCore.col_wall);

        graphics.requestDraw_LevelTriangle(this.edgePolys_p0_x[e],
                                           this.edgePolys_p0_y[e],
                                           p2_x,
                                           p2_y,
                                           p3_x,
                                           p3_y,
                                           this.ekCore.depth_wall,
                                           this.ekCore.col_wall);
    }
}


