function playerObject(){
	this.pos = new vec2(0.0, 0.0);
}

playerObject.prototype.reset = function() {
	this.pos = new vec2(15.0, 15.0);
	this.speed = 4.0;
	this.char_radius = 10.0;
	this.num_divs = 32;
    this.col = new col4(1.0, 0.2, 0.4, 1.0);
    this.depth = 0.5;
}

playerObject.prototype.tryMovePos = function(v) {
	v.scaleSelf(this.speed);
    this.pos.addSelf(v);

    var done = false;
    while(!done) {
        //console.log(this.pos.x + "," + this.pos.y);
        done = true;
        var aabb = new aabbObject().init_limits(new vec2(this.pos.x - this.char_radius, this.pos.y - this.char_radius),
                                                                                                         new vec2(this.pos.x + this.char_radius, this.pos.y + this.char_radius));
        map.tree.locatePolysInArea(aabb);

        var contact_points = [];
        var contact_depths = [];
        var contact_normals = [];
        var contact_indices = [];
        var numContacts = 0;
        for(var p = 0; p < map.tree.numFoundPolys; p++) {
            if(geo.testCollision_CirclePoly(this.pos,
                                            this.char_radius,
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
                            contact_indices.push(map.tree.foundPolys[p]);
                            numContacts++;
                            done = false;
                            //p = map.tree.numFoundPolys;
            }
        }
        if(!done) {
            for(var n = 0; n < numContacts; n++) {
            	//console.log("X: "+ contact_points[n].x + ", Y: " + contact_points[n].y);
                /*
                graphics.requestDebugDrawCircle(contact_points[n], 2.0, 8, 0.01, 1.0, 0.0, 0.0, 1.0);
                graphics.requestDebugDrawLine(contact_points[n],
                                             new vec2(contact_points[n].x - (contact_normals[n].x * contact_depths[n]),
                                                      contact_points[n].y - (contact_normals[n].y * contact_depths[n])),
                                                      2.0, 0.04, 1.0, 0.0, 0.0, 1.0);                                                         
                */
            }
            //Solve the smallest contact first

            if(numContacts > 0) {
                var smallest = 0;
                for(var v = 1; v < numContacts; v++) {
                    if(contact_depths[v] > contact_depths[smallest])
                        smallest = v;
                }
                this.pos.addSelf(new vec2(contact_normals[smallest].x * (contact_depths[smallest] * 1.1), contact_normals[smallest].y * (contact_depths[smallest] * 1.1)));
            }

            //Let's visualise the contact points that have been found
            //graphics.requestDebugDrawCircle(contact_points[v], 2.0, 8, 0.1, 0.0, 0.0, 1.0);
            if(numContacts < 2) {
                done = true;
            }
        }
    }
}

playerObject.prototype.submitRenderRequests = function() {
    //graphics.requestDraw_LevelCircle(this.pos, this.char_radius, this.num_divs, this.depth, this.col);
    graphics.requestDraw_DebugCircleWorld(this.pos, this.char_radius, this.num_divs, this.col.r);
}