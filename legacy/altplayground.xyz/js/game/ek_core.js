function ekCore(){
    //Configuration Variables
    this.draw_floor = true;
    this.draw_walls = false;
    this.depth_floor = 0.9;
    this.depth_wall = 0.8;
    this.col_floor = new col4(1.0, 1.0, 1.0, 1.0);
    this.col_wall = new col4(0.8, 0.8, 0.9, 1.0);
    this.col_test = new col4(1.0, 0.0, 0.0, 1.0);
    this.wall_render_height = 1000.0;
    this.wall_edge_skewed = true;

    this.lineOfSight_numSegments = 360;
    this.lineOfSight_distance = 375;

    this.max_num_filtered_wall_segments = 1024;
    this.num_filtered_wall_segments = 0;
    this.filteredWallSeg_s0_x = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_s0_y = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_s1_x = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_s1_y = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_e0_x = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_e0_y = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_e1_x = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_e1_y = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_s_f = new Float32Array(this.max_num_filtered_wall_segments);
    this.filteredWallSeg_e_f = new Float32Array(this.max_num_filtered_wall_segments);
}

ekCore.prototype.initialise = function() {
    this.player = new playerObject();
    this.player.reset();
    this.screen_aabb;
    this.rayCastDriver = new rayCastDriverObject(this);
    this.echoSystem = new echoSystemObject(this);
}

ekCore.prototype.update = function() {
    this.checkInput();
    this.updateCamera();
    this.checkForPolysInArea();
    this.echoSystem.update();
    this.runRayCastScan();
    this.drawVisibleLevel();
    this.drawCharacter();
    if(this.wall_edge_skewed) {
        this.createSkewedWallSegments();
    }
    this.doTestStuff();
    if(debug) {
        this.updateDebug();
    }
}

ekCore.prototype.checkInput = function() {
    //Temp - Keyboard
    if(input.inputListOfKeysDown[87]) {
                    //UP
                    this.player.tryMovePos(new vec2(0.0, 1.0));
    }
    if(input.inputListOfKeysDown[83]) {
                    //DOWN             
                    this.player.tryMovePos(new vec2(0.0, -1.0)); 
    }
    if(input.inputListOfKeysDown[65]) {
                    //LEFT
                    this.player.tryMovePos(new vec2(-1.0, 0.0));
    }
    if(input.inputListOfKeysDown[68]) {
                    //RIGHT
                    this.player.tryMovePos(new vec2(1.0, 0.0));
    }
}

ekCore.prototype.updateCamera = function() {
    graphics.camera_x = this.player.pos.x;
    graphics.camera_y = this.player.pos.y;
}

ekCore.prototype.checkForPolysInArea = function() {
    var min = new vec2(graphics.camera_x - (graphics.r_halfwidth * graphics.camera_one_over_zoom), graphics.camera_y - (graphics.r_halfheight * graphics.camera_one_over_zoom));
    var max = new vec2(graphics.camera_x + (graphics.r_halfwidth * graphics.camera_one_over_zoom), graphics.camera_y + (graphics.r_halfheight * graphics.camera_one_over_zoom));
    this.screen_aabb = new aabbObject().init_limits(min, max);
    map.tree.locatePolysInArea(this.screen_aabb);     
}

ekCore.prototype.runRayCastScan = function() {
    this.rayCastDriver.scanArea(this.player.pos, this.lineOfSight_distance, this.lineOfSight_numSegments, this.wall_edge_skewed);
}

ekCore.prototype.drawVisibleLevel = function() {
    this.rayCastDriver.submitLevelRenderRequests();
}

ekCore.prototype.drawCharacter = function() {
    this.player.submitRenderRequests();
}

ekCore.prototype.createSkewedWallSegments = function() {
    this.num_filtered_wall_segments = 0;

    var echo_f0;
    var echo_f1;
    var echo_s0;
    var echo_s1;
    var view_f0;
    var view_f1;
    var view_n0_x;
    var view_n0_x;
    var view_n1_y;
    var view_n1_y;

    var poly;
    var edge0;
    var edge1;
 
    var calc_v_width;
    var calc_e_width;
    var calc_s_width;
    var calc_v_f0; //These 4 fracs are not edge frac values, just frac of the segments
    var calc_v_f1;
    var calc_e_f0;
    var calc_e_f1;
    var calc_l;

    var res_f0;
    var res_f1;
    var res_s0;
    var res_s1;
    var res_n0_x;
    var res_n0_y;
    var res_n1_x;
    var res_n1_y;

    var p0_x;
    var p0_y;
    var p1_x;
    var p1_y;

    for(var seg_echo = 0; seg_echo < this.echoSystem.num_wall_segments; seg_echo++) {
        for(var seg_view = 0; seg_view < this.rayCastDriver.num_edgePolys; seg_view++) {
            if( this.rayCastDriver.edgePolys_pIndex[seg_view] == this.echoSystem.seg_pIndex[seg_echo] &&
                this.rayCastDriver.edgePolys_vIndex[seg_view] == this.echoSystem.seg_vIndex[seg_echo]  ) {
                
                if(this.num_filtered_wall_segments >= this.max_num_filtered_wall_segments) {
                    console.log ("WARNING: Max Filtered Wall Segments Hit, Skipping...");
                    continue;
                }

                //Store to make this less verbose
                poly = this.rayCastDriver.edgePolys_pIndex[seg_view];
                edge0 = this.rayCastDriver.edgePolys_vIndex[seg_view];
                edge1 = edge0 + 1;
                if(edge1 >= map.polys[poly].num) {
                    edge1 = 0;
                }

                //We need each segment to be of its lowest fraction along the edge for the 0 version. Hence we use these temporary variables
                if(this.echoSystem.seg_sFrac[seg_echo] < this.echoSystem.seg_eFrac[seg_echo]) {
                    echo_f0 = this.echoSystem.seg_sFrac[seg_echo];
                    echo_f1 = this.echoSystem.seg_eFrac[seg_echo];
                    echo_s0 = this.echoSystem.seg_sStrength[seg_echo];
                    echo_s1 = this.echoSystem.seg_eStrength[seg_echo];
                }
                else {
                    //Swap the order
                    echo_f1 = this.echoSystem.seg_sFrac[seg_echo];
                    echo_f0 = this.echoSystem.seg_eFrac[seg_echo];
                    echo_s1 = this.echoSystem.seg_sStrength[seg_echo];
                    echo_s0 = this.echoSystem.seg_eStrength[seg_echo];
                }

                //Same again for those coming from the view raycast system
                if(this.rayCastDriver.edgePolys_f0[seg_view] < this.rayCastDriver.edgePolys_f1[seg_view]) {
                    view_f0 = this.rayCastDriver.edgePolys_f0[seg_view];  
                    view_f1 = this.rayCastDriver.edgePolys_f1[seg_view];
                    view_n0_x = this.rayCastDriver.edgePolys_n0_x[seg_view]; 
                    view_n0_y = this.rayCastDriver.edgePolys_n0_y[seg_view]; 
                    view_n1_x = this.rayCastDriver.edgePolys_n1_x[seg_view]; 
                    view_n1_y = this.rayCastDriver.edgePolys_n1_y[seg_view]; 
                }
                else {
                     //Swap the order
                    view_f1 = this.rayCastDriver.edgePolys_f0[seg_view];  
                    view_f0= this.rayCastDriver.edgePolys_f1[seg_view];
                    view_n1_x = this.rayCastDriver.edgePolys_n0_x[seg_view]; 
                    view_n1_y = this.rayCastDriver.edgePolys_n0_y[seg_view]; 
                    view_n0_x = this.rayCastDriver.edgePolys_n1_x[seg_view]; 
                    view_n0_y = this.rayCastDriver.edgePolys_n1_y[seg_view]; 
                }

                //Now test, trim and save our filtered wall segments

                //Check if the two segments overlap in 1D
                if(!(echo_f1 >= view_f0 && view_f1 >= echo_f0)) {
                    continue; //Inverted and then kick on loop to save bracket overload
                }

                calc_v_width = view_f1 - view_f0;
                calc_e_width = echo_f1 - echo_f0;

                if(echo_f0 >= view_f0) {
                    res_f0 = echo_f0;
                    calc_v_f0 = (echo_f0 - view_f0) / calc_v_width;
                    calc_e_f0 = 0.0;
                } 
                else {
                    res_f0 = view_f0;
                    calc_v_f0 = 0.0;
                    calc_e_f0 = (view_f0 - echo_f0) / calc_e_width;
                }

                if(echo_f1 <= view_f1) {
                    res_f1 = echo_f1;
                    calc_v_f1 = 1.0 - ((view_f1 - echo_f1) / calc_v_width);
                    calc_e_f1 = 1.0;
                }
                else {
                    res_f1 = view_f1;
                    calc_v_f1 = 1.0;
                    calc_e_f1 = 1.0 - ((echo_f1 - view_f1) / calc_e_width);
                }

                calc_s_width = echo_s1 - echo_s0;
                res_s0 = echo_s0 + (calc_e_f0 * calc_s_width);
                res_s1 = echo_s0 + (calc_e_f1 * calc_s_width);

                res_n0_x =  (calc_v_f0 * view_n1_x) + ((1.0 - calc_v_f0) * view_n0_x);
                res_n0_y =  (calc_v_f0 * view_n1_y) + ((1.0 - calc_v_f0) * view_n0_y);

                calc_l = Math.sqrt((res_n0_x * res_n0_x) + (res_n0_y * res_n0_y));
                res_n0_x /= calc_l;
                res_n0_y /= calc_l;

                res_n1_x =  (calc_v_f1 * view_n1_x) + ((1.0 - calc_v_f1) * view_n0_x);
                res_n1_y =  (calc_v_f1 * view_n1_y) + ((1.0 - calc_v_f1) * view_n0_y);

                calc_l = Math.sqrt((res_n1_x * res_n1_x) + (res_n1_y * res_n1_y));
                res_n1_x /= calc_l;
                res_n1_y /= calc_l;


                p0_x = map.polys[poly].verts[edge0].x + (res_f0 * (map.polys[poly].verts[edge1].x - map.polys[poly].verts[edge0].x));
                p0_y = map.polys[poly].verts[edge0].y + (res_f0 * (map.polys[poly].verts[edge1].y - map.polys[poly].verts[edge0].y));
                p1_x = map.polys[poly].verts[edge0].x + (res_f1 * (map.polys[poly].verts[edge1].x - map.polys[poly].verts[edge0].x));
                p1_y = map.polys[poly].verts[edge0].y + (res_f1 * (map.polys[poly].verts[edge1].y - map.polys[poly].verts[edge0].y));

                //Store em up
                this.filteredWallSeg_s0_x[this.num_filtered_wall_segments] = p0_x;
                this.filteredWallSeg_s0_y[this.num_filtered_wall_segments] = p0_y;
                this.filteredWallSeg_s1_x[this.num_filtered_wall_segments] = p0_x + (res_n0_x * this.wall_render_height);
                this.filteredWallSeg_s1_y[this.num_filtered_wall_segments] = p0_y + (res_n0_y * this.wall_render_height);
                this.filteredWallSeg_e0_x[this.num_filtered_wall_segments] = p1_x;
                this.filteredWallSeg_e0_y[this.num_filtered_wall_segments] = p1_y;
                this.filteredWallSeg_e1_x[this.num_filtered_wall_segments] = p1_x + (res_n1_x * this.wall_render_height);
                this.filteredWallSeg_e1_y[this.num_filtered_wall_segments] = p1_y + (res_n1_y * this.wall_render_height);
                this.filteredWallSeg_s_f[this.num_filtered_wall_segments] = res_s0;
                this.filteredWallSeg_e_f[this.num_filtered_wall_segments] = res_s1;
                this.num_filtered_wall_segments++;
            }
        }
    }
}

ekCore.prototype.updateDebug = function() {
    var doFullWall = true;

    if(!doFullWall || !this.wall_edge_skewed ) {

        //graphics.requestDraw_DebugTriWorld(0, 0, 100, 100, 0,100, 0.9, this.col_test);
        this.s_x;
        this.s_y;
        this.e_x;
        this.e_y;
        this.poly;
        this.n = new vec2(0.0, 0.0);
        this.v0;
        this.v1;
        var v;
        var w;

        var v0_x;
        var v0_y;
        var v1_x;
        var v1_y;
        var v2_x;
        var v2_y;
        var v3_x;
        var v3_y;
        var l;
        var s0;
        var s1;

        for(var s = 0; s < this.echoSystem.num_wall_segments; s++) {
            this.poly = map.polys[this.echoSystem.seg_pIndex[s]];
            v = this.echoSystem.seg_vIndex[s];
            w = v + 1;
            if(w >= this.poly.num) {
                w = 0;
            }
            this.v0 = this.poly.verts[v]
            this.v1 = this.poly.verts[w];
            this.n.x = this.v1.x - this.v0.x;
            this.n.y = this.v1.y - this.v0.y;
            l = this.n.length();
            this.n.normalize();

            v0_x = this.v0.x + (this.echoSystem.seg_sFrac[s] * this.n.x * l) - (1.0 * this.poly.edge_normals[v].x);
            v0_y = this.v0.y + (this.echoSystem.seg_sFrac[s] * this.n.y * l) - (1.0 * this.poly.edge_normals[v].y);
            v1_x = this.v0.x + (this.echoSystem.seg_eFrac[s] * this.n.x * l) - (1.0 * this.poly.edge_normals[v].x);
            v1_y = this.v0.y + (this.echoSystem.seg_eFrac[s] * this.n.y * l) - (1.0 * this.poly.edge_normals[v].y);
            v2_x = this.v0.x + (this.echoSystem.seg_sFrac[s] * this.n.x * l) + (1.0 * this.poly.edge_normals[v].x);
            v2_y = this.v0.y + (this.echoSystem.seg_sFrac[s] * this.n.y * l) + (1.0 * this.poly.edge_normals[v].y);
            v3_x = this.v0.x + (this.echoSystem.seg_eFrac[s] * this.n.x * l) + (1.0 * this.poly.edge_normals[v].x);
            v3_y = this.v0.y + (this.echoSystem.seg_eFrac[s] * this.n.y * l) + (1.0 * this.poly.edge_normals[v].y);

            s0 = this.echoSystem.seg_sStrength[s];
            s1 = this.echoSystem.seg_eStrength[s];

            graphics.requestDraw_DebugTriWorld(v0_x, v0_y, v1_x, v1_y, v3_x, v3_y, 0.9, s0, s0, s0, s0, s1, s1, s1, s1, s1, s1, s1, s1);
            graphics.requestDraw_DebugTriWorld(v0_x, v0_y, v3_x, v3_y, v2_x, v2_y, 0.9, s0, s0, s0, s0, s1, s1, s1, s1, s0, s0, s0, s0);
        }
        return;
    }

    //Get here if we skewed and also drawing our full wall representation
    for(var s = 0; s < this.num_filtered_wall_segments; s++) {
        graphics.requestDraw_DebugTriWorld( this.filteredWallSeg_s0_x[s], 
                                            this.filteredWallSeg_s0_y[s], 
                                            this.filteredWallSeg_s1_x[s], 
                                            this.filteredWallSeg_s1_y[s], 
                                            this.filteredWallSeg_e1_x[s],
                                            this.filteredWallSeg_e1_y[s], 
                                            0.8, 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s]);
        graphics.requestDraw_DebugTriWorld( this.filteredWallSeg_s0_x[s], 
                                            this.filteredWallSeg_s0_y[s], 
                                            this.filteredWallSeg_e1_x[s], 
                                            this.filteredWallSeg_e1_y[s], 
                                            this.filteredWallSeg_e0_x[s], 
                                            this.filteredWallSeg_e0_y[s], 
                                            0.8, 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_s_f[s],  
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_s_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_e_f[s], 
                                            this.filteredWallSeg_s_f[s],  
                                            this.filteredWallSeg_s_f[s],  
                                            this.filteredWallSeg_s_f[s],  
                                            this.filteredWallSeg_s_f[s]);
    }
}

ekCore.prototype.doTestStuff = function() {
    
    if(!this.ttimer) {
        this.ttimer = 0;
    }

    this.ttimer += frameTimer.seconds;
    if(this.ttimer > 0.7) {
        this.ttimer = 0;
        this.echoSystem.triggerEcho(this.player.pos.x, this.player.pos.y, 1.0, 1500.0, 150.0);
        graphics.triggerShockWave(this.player.pos.x, this.player.pos.y, 1.0, 2000.0, 0.7, 1.0);
    } 

/*
    var rnd = Math.random();
    if(rnd < 0.08) {
        var x = (Math.random() * graphics.r_width) + this.player.pos.x - (0.5 * graphics.r_width);
        var y = (Math.random() * graphics.r_height) + this.player.pos.x - (0.5 * graphics.r_height);
        var strength = Math.random();
        var distance = 100 + (900 * Math.random());

        //Check if valid
        var aabb = new aabbObject().init_limits(new vec2(x - 1, y - 1), new vec2(x + 1, y + 1));
        map.tree.locatePolysInArea(aabb);
        var contact_points = [];
        var contact_depths = [];
        var contact_normals = [];
        for(var p = 0; p < map.tree.numFoundPolys; p++) {
            if(geo.testCollision_CirclePoly(new vec2(x, y),
                                            1.0,
                                            map.polys[map.tree.foundPolys[p]].verts,
                                            map.polys[map.tree.foundPolys[p]].edge_normals,
                                            map.polys[map.tree.foundPolys[p]].num,
                                            map.polys[map.tree.foundPolys[p]].containsParralellEdges,
                                            map.polys[map.tree.foundPolys[p]].numParralellEdges,
                                            map.polys[map.tree.foundPolys[p]].parralellEdges_0,
                                            map.polys[map.tree.foundPolys[p]].parralellEdges_1,
                                            contact_points,
                                            contact_depths,
                                            contact_normals)) {
                                    return;
            }
        }

        this.echoSystem.triggerEcho(x, y, 1.0, 500.0, 200.0);
    } 
   */ 
}
