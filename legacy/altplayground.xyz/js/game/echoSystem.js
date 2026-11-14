
//EchoSystem.js
function echoSystemObject(ekcore) {
	//TODO some sort of check if echo is off the extended wider render area. cancel the updates
	//or atleast cancel the drawing as may come into play once the distance of the echo grows
	this.ekCore = ekcore;

	this.speedOfSound = 700.0;
	
	//Echo Variables
	//---------------------------------------------------------------
	this.maxNumEchos = 20;
	this.numActiveEchos = 0;
	this.echo_Active = new Int16Array(this.maxNumEchos);
	for(var e = 0; e < this.maxNumEchos; e++) {
		this.echo_Active[e] = -1;
	}
	this.echo_Pos_x = new Float32Array(this.maxNumEchos);
	this.echo_Pos_y = new Float32Array(this.maxNumEchos);
	this.echo_Strength = new Float32Array(this.maxNumEchos);
	this.echo_Distance = new Float32Array(this.maxNumEchos);
	this.echo_Thickness = new Float32Array(this.maxNumEchos);

	this.echo_CurrentDistance = new Float32Array(this.maxNumEchos);
	this.echo_CurrentFraction = new Float32Array(this.maxNumEchos);
	this.echo_CurrentStrength = new Float32Array(this.maxNumEchos);
	//---------------------------------------------------------------
	
	//Scan Working Variables
	//---------------------------------------------------------------
	this.num_divisions = 360;
	this.angle;
	this.aDelta = (2.0 * Math.PI) / this.num_divisions;
	this.result = new rayCastResult_Echo();
	this.tpos = new vec2(0.0,0.0);
	this.tunit = new vec2(0.0,0.0);
	
	this.rcTemp_Processed = new Int16Array(this.num_divisions);
	this.rcTemp_Angle = new Float32Array(this.num_divisions);
	this.rcTemp_UnitX = new Float32Array(this.num_divisions);
	this.rcTemp_UnitY = new Float32Array(this.num_divisions);
	this.rcTemp_Type = new Int16Array(this.num_divisions);
	this.rcTemp_MinX = new Float32Array(this.num_divisions);
	this.rcTemp_MinY = new Float32Array(this.num_divisions);
	this.rcTemp_MaxX = new Float32Array(this.num_divisions);
	this.rcTemp_MaxY = new Float32Array(this.num_divisions);
	this.rcTemp_StrengthAtMax = new Float32Array(this.num_divisions);
	this.rcTemp_pIndex = new Int16Array(this.num_divisions);
	this.rcTemp_vIndex = new Int16Array(this.num_divisions);
	this.rcTemp_Fraction = new Float32Array(this.num_divisions);

	this.num_refine_steps = 4;
	this.refine_result = new rayCastResult_Echo();
	this.refine_unit = new vec2(0.0, 0.0);

	this.temp_set;
	this.temp_t;
	this.temp_px;
	this.temp_py;
	this.temp_minX;
	this.temp_minY;
	this.temp_maxX;
	this.temp_maxY;
	this.temp_angle;
	this.temp_strengthAtMax;
	this.temp_fraction;
	this.temp_pIndex;
	this.temp_vIndex;
	//---------------------------------------------------------------
	
	//Wall Segment Storing Data
	//---------------------------------------------------------------
	this.max_num_wall_segments = 1024;
	this.num_wall_segments;
	this.seg_pIndex = new Int16Array(this.max_num_wall_segments);
	this.seg_vIndex = new Int16Array(this.max_num_wall_segments);
	this.seg_sFrac = new Float32Array(this.max_num_wall_segments);
	this.seg_eFrac = new Float32Array(this.max_num_wall_segments);
	this.seg_sStrength = new Float32Array(this.max_num_wall_segments);
	this.seg_eStrength = new Float32Array(this.max_num_wall_segments);
	//---------------------------------------------------------------		
	
}

echoSystemObject.prototype.update = function() {
	var num_removed = 0;
	for(var e = 0; e < this.maxNumEchos; e++) {
		if(this.echo_Active[e] == -1) {
			continue;
		}
		this.echo_CurrentDistance[e] += frameTimer.seconds * this.speedOfSound;
		if(this.echo_CurrentDistance[e] >= this.echo_Distance[e]) {
			this.echo_CurrentDistance[e] = this.echo_Distance[e];
			this.echo_Active[e] = -1;
			num_removed++;
			continue;
		}
		//this.echo_CurrentDistance[e] = 100;

		this.echo_CurrentFraction[e] = this.echo_CurrentDistance[e] / this.echo_Distance[e];
		this.echo_CurrentStrength[e] = (1.0 - this.echo_CurrentFraction[e]) * this.echo_Strength[e];
	}
	this.numActiveEchos -= num_removed;	

	//Reset the wall segment counts
	this.num_wall_segments = 0;

	//Scan Area around each echo and create circular segments
	for(var e = 0; e < this.maxNumEchos; e++) {
		if(this.echo_Active[e] == -1) {
			continue;
		}
		this.scanAroundEcho(e);
	}

}

echoSystemObject.prototype.triggerEcho = function(x, y, strength, distance, thickness) {
	if(this.numActiveEchos >= this.maxNumEchos) {
		return;
	}
	var index = 0;
	while(this.echo_Active[index] == 1) {
		index++;
	}
	this.echo_Active[index] = 1;
	this.echo_Pos_x[index] = x;
	this.echo_Pos_y[index] = y;
	this.echo_Strength[index] = strength;
	this.echo_Distance[index] = distance;
	this.echo_Thickness[index] = thickness;

	this.echo_CurrentDistance[index] = 0.0;
	this.echo_CurrentFraction[index] = 0.0;
	this.echo_CurrentStrength[index] = strength;
	this.numActiveEchos++;
}

echoSystemObject.prototype.scanAroundEcho = function(e) {
	//Run once for each echo
	
	/*
	function rayCastResult_Echo()
	{
		this.valid = false;
		this.clippedWithWall = false;
		this.point = new vec2(0.0, 0.0);
		this.distance = 0.0;
		this.fraction = 0.0;
		this.pIndex = 0;
		this.vIndex = 0;
	}
	*/
	this.tpos.x = this.echo_Pos_x[e];
	this.tpos.y = this.echo_Pos_y[e]; 
	this.clipped_thickness;
	
	//Take scan point at each delta and mark type
	for(var n = 0; n < this.num_divisions; n++) {
		this.angle = n * this.aDelta;
		this.tunit.x = Math.sin(this.angle);
		this.tunit.y = Math.cos(this.angle);
		this.tminDis = this.echo_CurrentDistance[e] - this.echo_Thickness[e];
		if(this.tminDis < 0.0) {
			this.tminDis = 0.0;
		}
		this.tmaxDis = this.echo_CurrentDistance[e];
		this.clipped_thickness = this.tmaxDis - this.tminDis;
		geo.rayCast_NearestPolyWithinBand(this.tpos, 
										  this.tunit,  
										  map.tree.numFoundPolys, 
										  map.tree.foundPolys, 
										  this.tminDis,
										  this.tmaxDis,
										  this.result);
		
		this.rcTemp_Processed[n] = -1;
		this.rcTemp_Angle[n] = this.angle;
		this.rcTemp_UnitX[n] = this.tunit.x;
		this.rcTemp_UnitY[n] = this.tunit.y;
		this.rcTemp_Type[n] = this.result.type;
		switch(this.rcTemp_Type[n])
		{
			case 0:
				//Means a wall within the min radius of the echo
				this.rcTemp_MinX[n] = -1.0;
				this.rcTemp_MinY[n] = -1.0;
				this.rcTemp_MaxX[n] = -1.0;
				this.rcTemp_MaxY[n] = -1.0;
				this.rcTemp_StrengthAtMax[n] = -1.0;
				this.rcTemp_pIndex[n] = -1;
				this.rcTemp_vIndex[n] = -1;
				this.rcTemp_Fraction[n] = -1.0;
			break;
			case 1:
				//RayCast does intersect wall
				this.rcTemp_MinX[n] = this.tpos.x + (this.tunit.x * this.tminDis);
				this.rcTemp_MinY[n] = this.tpos.y + (this.tunit.y * this.tminDis);
				this.rcTemp_MaxX[n] = this.result.point.x;
				this.rcTemp_MaxY[n] = this.result.point.y;
				this.rcTemp_StrengthAtMax[n] = this.echo_CurrentStrength[e] * 
												((this.result.distance - this.tminDis) / this.clipped_thickness);
				this.rcTemp_pIndex[n] = this.result.pIndex;
				this.rcTemp_vIndex[n] = this.result.vIndex;
				this.rcTemp_Fraction[n] = this.result.fraction;
			break;
			case 2:
				//RayCast does not intersect wall
				this.rcTemp_MinX[n] = this.tpos.x + (this.tunit.x * this.tminDis);
				this.rcTemp_MinY[n] = this.tpos.y + (this.tunit.y * this.tminDis);
				this.rcTemp_MaxX[n] = this.tpos.x + (this.tunit.x * this.tmaxDis);
				this.rcTemp_MaxY[n] = this.tpos.y + (this.tunit.y * this.tmaxDis);
				this.rcTemp_StrengthAtMax[n] = this.echo_CurrentStrength[e];
				this.rcTemp_pIndex[n] = -1;
				this.rcTemp_vIndex[n] = -1;
				this.rcTemp_Fraction[n] = -1.0;
			break;
		}	
	}
	
	//Now we have scanned around the circle, we need to process this data
	//Checking for boundaries between types, as well as polys/indices
	//We need to also generate the edge segment data required
	
	//Startinbg at Index 0, we need to scan backwards for a barrier between 
	//Types / Vertex/Index focus. Note that we don't want to just rotate around indefinitely if type doesn't change
	this.t_index = 0;
	this.i_type = this.rcTemp_Type[this.t_index];
	this.i_pIndex = this.rcTemp_pIndex[this.t_index];
	this.i_vIndex = this.rcTemp_vIndex[this.t_index];
	this.i_index = this.num_divisions -1;
	
	this.i_fullcircle = false;
	while(
			this.rcTemp_Type[this.i_index] == this.i_type && 
			this.rcTemp_pIndex[this.i_index] == this.i_pIndex &&
			this.rcTemp_vIndex[this.i_index] == this.i_vIndex) {
				this.i_index--;
				if(this.i_index == this.t_index) {
					this.i_fullcircle = true;
					break;
				}
			}
	this.t_index = this.i_index + 1;
	if(this.t_index >= this.num_divisions) {
		this.t_index = 0;
	}

	if(this.i_fullcircle) {
		this.t_index = 0;
		//Special Case. Type of raycast result does not change in full circle
		//This must be a full rotation of an invalid or no collision. There is no situation
		//Where a full rotation can occur under the same edge. This means 
		//We are looking at TYPE 0 or TYPE 2 
		if(this.rcTemp_Type[this.t_index] == 0) {
			//TYPE 0 all the way round. Invalid walls too close.
			//No need to do anything
			return;
		}
		if(this.rcTemp_Type[this.t_index] == 1) {
			//Clipped Wall collision all the way around is impossible
			console.log("ERROR: Impossible Result achieved from Echo RayCast. Same Clipped Edge all the way around");
			return;
		}
		//If gets here then must be type 2 all the way around
		//This is no collision with any wall, and no blocks from close walls
		//We basically need to draw the whole ring, with no edge segment datas
		var m;
		for(var n = 0; n < this.num_divisions; n++) {
			m = n + 1;
			if(m >= this.num_divisions) {
				m  = 0;
			}
			//Two Triangles per segment
			graphics.requestDraw_EchoFloorTwoTris( 	this.rcTemp_MinX[n],
												this.rcTemp_MinY[n],
												0.0,
												this.rcTemp_MaxX[n],
												this.rcTemp_MaxY[n],
												this.rcTemp_StrengthAtMax[n],
												this.rcTemp_MaxX[m],
												this.rcTemp_MaxY[m],
												this.rcTemp_StrengthAtMax[m],
												this.rcTemp_MinX[n],
												this.rcTemp_MinY[n],
												0.0,
												this.rcTemp_MaxX[m],
												this.rcTemp_MaxY[m],
												this.rcTemp_StrengthAtMax[m],
												this.rcTemp_MinX[m],
												this.rcTemp_MinY[m],
												0.0,
												this.ekCore.depth_echo_floor
												);
		}
		return;
	}
		
	//Once we get here this means this is a normal case, where we are
	//starting from an this.t_index that is the first of a certain
	//Type of collision
	
	var process_start_index = this.t_index;
	var n0 = process_start_index;
	var nX; //The final of same type (CAN BE THE SAME AS n0)
	var n1; //The one after 
	var t0; //The type of this one
	var t1; //The type of the next
	var p0;
	var p1;
	var v0;
	var v1;

	var first_min_x;
	var first_min_y;
	var first_min_i;
	var first_max_x;
	var first_max_y;
	var first_max_i;

	var last_min_x;
	var last_min_y;
	var last_min_i;
	var last_max_x;
	var last_max_y;
	var last_max_i;

	this.cc = 0;
	do {
		//First find the end of the type/edge/shape segment
		t0 = this.rcTemp_Type[n0];
		v0 = this.rcTemp_vIndex[n0];
		p0 = this.rcTemp_pIndex[n0];
		n1 = n0;
		do {
			n1++;
			if(n1 >= this.num_divisions) {
				n1 = 0;
			}
		} while (this.rcTemp_Type[n1] == t0 && this.rcTemp_vIndex[n1] == v0 && this.rcTemp_pIndex[n1] == p0);
		t1 = this.rcTemp_Type[n1];
		v1 = this.rcTemp_vIndex[n1];
		p1 = this.rcTemp_pIndex[n1];

		nX = n1 - 1; //Remember this could mean that nX == n0
		if(nX < 0) 
		{
			nX = this.num_divisions -1;
		}
		//OK so we have our type, our ajoining type. Let's refine 
		//The ends (where not already processed). Refinement means they
		//Move to the extremeties of the join, but remain the same type
		
		//Refine Starting Node
		var t_angle;
		var t_delta = 0.5 * this.aDelta;
		if(this.rcTemp_Processed[n0] == -1) {
			this.refine_rcTempPoints(n0, e);
		}
		
		//Refine Trailing Node
		if(this.rcTemp_Processed[n1] == -1) {
			this.refine_rcTempPoints(n1, e);
		}
		
		//Create a Temp End 'Node' on current type
		this.createTempFinalNode(nX, e);

		//Process Current Group of Nodes of current types
		//Create both floor renderable triangles but the correct
		//edge segment data for use later on
		switch(t0) {
			case 0:
				//This is where the echo has passed through walls. There is nothing to do here
			break;
			case 1:
				//RayCast intersects with a wall. This the most complex case where there
				//are both custom shaped floor triangles and edge segment data. 
				//We only do the floor segment part here and fall through to hit the drawing of the floor triangles
				
				/*
				Identifying Echo Wall Collision Segments
				pIndex
				vIndex
				StartFrac
				EndFrac
				Strength
				[Order Start and End in increasing Frac ?? NOT CURRENTLY...]
				
				this.num_wall_segments;
				this.seg_pIndex = new Int16Array(this.max_num_wall_segments);
				this.seg_vIndex = new Int16Array(this.max_num_wall_segments);
				this.seg_sFrac = new Float32Array(this.max_num_wall_segments);
				this.seg_eFrac = new Float32Array(this.max_num_wall_segments);
				this.seg_sStrength = new Float32Array(this.max_num_wall_segments);
				this.seg_eStrength = new Float32Array(this.max_num_wall_segments);
				*/
				
				var nn;
				for (var nc = n0; nc!= n1; nc++) {
					if(nc >= this.num_divisions) {
						nc = 0;
						if(nc == n1) {
							//If we shift up over the boundary and if n1 == 0, then we miss it. so we capture here
							break;
						}
					}
					nn = nc + 1;
					if(nn >= this.num_divisions) {
						nn = 0;
					}
					if(nc == nX) {
						this.seg_pIndex[this.num_wall_segments] = this.rcTemp_pIndex[nc];
						this.seg_vIndex[this.num_wall_segments] = this.rcTemp_vIndex[nc];
						this.seg_sFrac[this.num_wall_segments] = this.rcTemp_Fraction[nc];
						this.seg_eFrac[this.num_wall_segments] = this.temp_fraction;
						this.seg_sStrength[this.num_wall_segments] = this.rcTemp_StrengthAtMax[nc];
						this.seg_eStrength[this.num_wall_segments] = this.temp_strengthAtMax;
					}
					else  {
						this.seg_pIndex[this.num_wall_segments] = this.rcTemp_pIndex[nc];
						this.seg_vIndex[this.num_wall_segments] = this.rcTemp_vIndex[nc];
						this.seg_sFrac[this.num_wall_segments] = this.rcTemp_Fraction[nc];
						this.seg_eFrac[this.num_wall_segments] = this.rcTemp_Fraction[nn];
						this.seg_sStrength[this.num_wall_segments] = this.rcTemp_StrengthAtMax[nc];
						this.seg_eStrength[this.num_wall_segments] = this.rcTemp_StrengthAtMax[nn];
					}
					this.num_wall_segments++;
				}				
												
			//IMPORTANT !!!!!!!!!::::::::::::!!!!!!!!!!!!::::::::::::
			//FALL THROUGH TO USE THE SAME FLOOR TRI PART
			case 2:
				//Raycast does not intersect anything, the simple arc case
				var nn;
				for(var nc = n0; nc != n1;  nc++) {
					if(nc >= this.num_divisions) {
						nc = 0;
						if(nc == n1) {
							//If we shift up over the boundary and if n1 == 0, then we miss it. so we capture here
						break;
						}
					}
					if(nc == nX) {
						//Capture if we are at the final node of this segment - Final 
						graphics.requestDraw_EchoFloorTwoTris(
												this.rcTemp_MinX[nc],
												this.rcTemp_MinY[nc],
												0.0,
												this.rcTemp_MaxX[nc],
												this.rcTemp_MaxY[nc],
												this.rcTemp_StrengthAtMax[nc],
												this.temp_maxX,
												this.temp_maxY,
												this.temp_strengthAtMax,
												this.rcTemp_MinX[nc],
												this.rcTemp_MinY[nc],
												0.0,
												this.temp_maxX,
												this.temp_maxY,
												this.temp_strengthAtMax,
												this.temp_minX,
												this.temp_minY,
												0.0,
												this.ekCore.depth_echo_floor
												);
						//Stitch to next
						switch(this.rcTemp_Type[n1]) {
							case 0:
								//Do nothing, next segment is the invalid as walls too close
							break;
							case 1: 
							case 2:
								//Same approach for either un hindered echo or partial intersect
								graphics.requestDraw_EchoFloorTwoTris(
												this.temp_minX,
												this.temp_minY,
												0.0,
												this.temp_maxX,
												this.temp_maxY,
												this.temp_strengthAtMax,
												this.rcTemp_MaxX[n1],
												this.rcTemp_MaxY[n1],
												this.rcTemp_StrengthAtMax[n1],
												this.temp_minX,
												this.temp_minY,
												0.0,
												this.rcTemp_MaxX[n1],
												this.rcTemp_MaxY[n1],
												this.rcTemp_StrengthAtMax[n1],
												this.rcTemp_MinX[n1],
												this.rcTemp_MinY[n1],
												0.0,
												this.ekCore.depth_echo_floor
												);
							break;
						}
					}
					else{
						//Standard node
						nn = nc + 1;
						if(nn >= this.num_divisions) {
							nn = 0;						
						}
						graphics.requestDraw_EchoFloorTwoTris( 	
												this.rcTemp_MinX[nc],
												this.rcTemp_MinY[nc],
												0.0,
												this.rcTemp_MaxX[nc],
												this.rcTemp_MaxY[nc],
												this.rcTemp_StrengthAtMax[nc],
												this.rcTemp_MaxX[nn],
												this.rcTemp_MaxY[nn],
												this.rcTemp_StrengthAtMax[nn],
												this.rcTemp_MinX[nc],
												this.rcTemp_MinY[nc],
												0.0,
												this.rcTemp_MaxX[nn],
												this.rcTemp_MaxY[nn],
												this.rcTemp_StrengthAtMax[nn],
												this.rcTemp_MinX[nn],
												this.rcTemp_MinY[nn],
												0.0,
												this.ekCore.depth_echo_floor
												);
					}
				}
			break;
		}
			
		n0 = n1;
	} while(n0 != process_start_index);
}

echoSystemObject.prototype.refine_rcTempPoints = function(n, e) {
	var t_angle;
	var t_delta = 0.5 * this.aDelta;
	t_angle = this.rcTemp_Angle[n];
	t_angle -= t_delta;
	var t = this.rcTemp_Type[n];
	for(var s = 0; s < this.num_refine_steps; s++) {
		this.refine_unit.x = Math.sin(t_angle);
		this.refine_unit.y = Math.cos(t_angle);
		geo.rayCast_NearestPolyWithinBand(this.tpos, 
								  this.refine_unit,  
								  map.tree.numFoundPolys, 
								  map.tree.foundPolys, 
								  this.tminDis,
								  this.tmaxDis,
								  this.refine_result);
		t_delta *= 0.5;
		if(t == this.refine_result.type &&
			this.rcTemp_pIndex[n] == this.refine_result.pIndex &&
			this.rcTemp_vIndex[n] == this.refine_result.vIndex) {
			//On the same type / edge
			t_angle -= t_delta;

			this.rcTemp_Angle[n] = t_angle;
			this.rcTemp_UnitX[n] = this.refine_unit.x;
			this.rcTemp_UnitY[n] = this.refine_unit.y;
		
			switch(t)
			{
				case 0:
					//Nothing to update anyway...
				break;
				case 1:
					//RayCast does intersect wall
					this.rcTemp_MinX[n] = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.rcTemp_MinY[n] = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.rcTemp_MaxX[n] = this.refine_result.point.x;
					this.rcTemp_MaxY[n] = this.refine_result.point.y;
					this.rcTemp_StrengthAtMax[n] = this.echo_CurrentStrength[e] * 
													((this.refine_result.distance - this.tminDis) / this.clipped_thickness);
					this.rcTemp_Fraction[n] = this.refine_result.fraction;
				break;
				case 2:
					//RayCast does not intersect wall
					this.rcTemp_MinX[n] = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.rcTemp_MinY[n] = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.rcTemp_MaxX[n] = this.tpos.x + (this.refine_unit.x * this.tmaxDis);
					this.rcTemp_MaxY[n] = this.tpos.y + (this.refine_unit.y * this.tmaxDis);
				break;
			}	
		}
		else {
			//On a different type / edge
			t_angle += t_delta;
		}

	}
	this.rcTemp_Processed[n] = 1;
}

echoSystemObject.prototype.createTempFinalNode = function(n, e) {
	this.temp_set = false; //If not sent then later on we simply use nX for this bit
	this.temp_t = this.rcTemp_Type[n];
	this.temp_minX;
	this.temp_minY;
	this.temp_maxX;
	this.temp_maxY;
	this.temp_angle;
	this.temp_strengthAtMax;
	this.temp_fraction;
	this.temp_pIndex = this.rcTemp_pIndex;
	this.temp_vIndex = this.rcTemp_vIndex;
	this.temp_unitX;
	this.temp_unitY;
	
	var t_angle;
	var t_delta = 0.5 * this.aDelta;
	t_angle = this.rcTemp_Angle[n];

	//Need to set the temp nodes details
	this.refine_unit.x = Math.sin(t_angle);
	this.refine_unit.y = Math.cos(t_angle);
	geo.rayCast_NearestPolyWithinBand(this.tpos, 
							  this.refine_unit,  
							  map.tree.numFoundPolys, 
							  map.tree.foundPolys, 
							  this.tminDis,
							  this.tmaxDis,
							  this.refine_result);
	switch(this.temp_t)
			{
				case 0:
					//Nothing to update anyway...
				break;
				case 1:
					//RayCast does not intersect wall
					this.temp_minX = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.temp_minY = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.temp_maxX = this.refine_result.point.x;
					this.temp_maxY = this.refine_result.point.y;
					this.temp_strengthAtMax = this.echo_CurrentStrength[e] * 
													((this.refine_result.distance - this.tminDis) / this.clipped_thickness);
					this.temp_fraction = this.refine_result.fraction;
				break;
				case 2:
					//RayCast does not intersect wall
					this.temp_minX = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.temp_minY = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.temp_maxX = this.tpos.x + (this.refine_unit.x * this.tmaxDis);
					this.temp_maxY = this.tpos.y + (this.refine_unit.y * this.tmaxDis);
					this.temp_strengthAtMax = this.echo_CurrentStrength[e];
				break;
			}	

	t_angle += t_delta;
	
	for(var s = 0; s < this.num_refine_steps; s++) {
		this.refine_unit.x = Math.sin(t_angle);
		this.refine_unit.y = Math.cos(t_angle);
		geo.rayCast_NearestPolyWithinBand(this.tpos, 
								  this.refine_unit,  
								  map.tree.numFoundPolys, 
								  map.tree.foundPolys, 
								  this.tminDis,
								  this.tmaxDis,
								  this.refine_result);
		t_delta *= 0.5;
		if(this.temp_t == this.refine_result.type &&
			this.rcTemp_pIndex[n] == this.refine_result.pIndex &&
			this.rcTemp_vIndex[n] == this.refine_result.vIndex) {
			//On the same type / edge
			t_angle += t_delta;

			this.temp_angle = t_angle;
			this.temp_unitX = this.refine_unit.x;
			this.temp_unitY = this.refine_unit.y;
		
			switch(this.temp_t)
			{
				case 0:
					//Nothing to update anyway...
				break;
				case 1:
					//RayCast does not intersect wall
					this.temp_minX = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.temp_minY = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.temp_maxX = this.refine_result.point.x;
					this.temp_maxY = this.refine_result.point.y;
					this.temp_strengthAtMax = this.echo_CurrentStrength[e] * 
													((this.refine_result.distance - this.tminDis) / this.clipped_thickness);
					this.temp_fraction = this.refine_result.fraction;
				break;
				case 2:
					//RayCast does not intersect wall
					this.temp_minX = this.tpos.x + (this.refine_unit.x * this.tminDis);
					this.temp_minY = this.tpos.y + (this.refine_unit.y * this.tminDis);
					this.temp_maxX = this.tpos.x + (this.refine_unit.x * this.tmaxDis);
					this.temp_maxY = this.tpos.y + (this.refine_unit.y * this.tmaxDis);
					this.temp_strengthAtMax = this.echo_CurrentStrength[e];
				break;
			}	
		}
		else {
			//On a different type / edge
			t_angle -= t_delta;
		}

	}	
}


