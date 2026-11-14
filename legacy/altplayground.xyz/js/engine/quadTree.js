function branchObject(level, levelOfLeaf, aabb) {
	this.AABB = aabb;
	this.isLeaf = false;
	this.SubBranches = [];
	this.polys = [];
	this.numPolys = 0;
	if(level == levelOfLeaf)
		this.isLeaf = true;
	if(!this.isLeaf) {
		var next_level = level + 1;
		this.SubBranches[0] = new branchObject(next_level, levelOfLeaf, this.AABB.Q1());
		this.SubBranches[1] = new branchObject(next_level, levelOfLeaf, this.AABB.Q2());
		this.SubBranches[2] = new branchObject(next_level, levelOfLeaf, this.AABB.Q3());
		this.SubBranches[3] = new branchObject(next_level, levelOfLeaf, this.AABB.Q4());
	}
}

function quadTreeObject(){
	this.root;
	this.AABB;
	this.sizeTree;
	this.treeDepth;
	this.leafCellDimension;
	this.foundPolys = [];
	this.numFoundPolys = 0;
}

quadTreeObject.prototype.locatePolysInArea = function(aabb) {
	this.numFoundPolys = 0;
	if(this.CheckForOverlap(this.root.AABB, aabb))
		this.checkBranch(this.root, aabb);
	//console.log("Number of Polys Found: " + this.numFoundPolys);
}

quadTreeObject.prototype.checkBranch = function(branch, aabb) {
	//Check polys at this level
	if(branch.numPolys > 0) {
		for(var p = 0; p < branch.numPolys; p++) {
			if(this.CheckForOverlap(branch.polys[p].AABB, aabb)) {
				this.foundPolys[this.numFoundPolys] = branch.polys[p].index;
				this.numFoundPolys++;
			}
		}
	}
	//If not a leaf check next level
	if(!branch.isLeaf) {
		for(var b = 0; b < 4; b++) {
			if(this.CheckForOverlap(branch.SubBranches[b].AABB, aabb)) {
				this.checkBranch(branch.SubBranches[b], aabb);
			}
		}
	}
}

quadTreeObject.prototype.init = function(centre, init_cols, init_rows, leaf_cell_dimension) {
	this.leafCellDimension = leaf_cell_dimension;
	var largeDimension = init_cols;
	if(init_rows > init_cols)
		largeDimension = init_rows;

	this.treeDepth = 1;
	this.sizeTree = 1;
	while(true) {
		if(largeDimension <= this.sizeTree)
			break;
		this.treeDepth++;
		this.sizeTree *= 2;
	}

	//Position what we have roughly in the middle 
	var horiShift = 0;
	if(this.sizeTree != init_cols)
		horiShift = Math.floor((this.sizeTree / init_cols) / 2);

	var vertShift = 0;
	if(this.sizeTree != init_rows)
		vertShift = Math.floor((this.sizeTree / init_rows) / 2);

	var min = new vec2(centre.x - (horiShift * this.leafCellDimension), centre.y - (vertShift * this.leafCellDimension));
	var size = new vec2(this.sizeTree * this.leafCellDimension, this.sizeTree * this.leafCellDimension);
	var max = new vec2(0.0, 0.0);
	min.add(size, max);

	this.AABB = new aabbObject().init_limits(min, max);
	this.root = new branchObject(1, this.treeDepth, this.AABB);
}

quadTreeObject.prototype.insert = function(poly) {
	while(!this.AABB.Contains(poly.AABB.min))
		this.stepUpTreeSize();
	while(!this.AABB.Contains(poly.AABB.max))
		this.stepUpTreeSize();

	//Insert the Poly
	if(!this.insertPoly(this.root, poly))
	{
		console.log("poly insert failed");
	}
}

quadTreeObject.prototype.insertPoly = function(branch, poly){
	if(branch.isLeaf) {
		branch.polys[branch.numPolys] = poly;
		branch.numPolys++;
		return true;
	}
	
	var count = 0;
	var lastIndex = -1;
	for(var c = 0; c < 4; c++) {
		if(!branch.SubBranches[c]) {
			console.log("Checking a null branch");
		}
		if(!branch.SubBranches[c].AABB) {
			console.log("Checking a null AABB");
		}
		if(this.CheckForOverlap(branch.SubBranches[c].AABB, poly.AABB)) {
			lastIndex = c;
			count++;
		}
	}

	if(count <= 0)
	{
		console.log("Failed due to overlapping with no sub branches");
		console.log("Branch: (" + branch.AABB.min.x + "," + branch.AABB.min.y + ")->" +
							 "(" + branch.AABB.max.x + "," + branch.AABB.max.y + ") | "+
					"poly: (" + poly.AABB.min.x + "," + poly.AABB.min.y + ")->" +
						  "(" + poly.AABB.max.x + "," + poly.AABB.max.y + ")");
		return false;
	}

	if(count > 1) {
		branch.polys[branch.numPolys] = poly;
		branch.numPolys++;
		return true;
	}
	else {
	 	return this.insertPoly(branch.SubBranches[lastIndex], poly);
	}
}

quadTreeObject.prototype.stepUpTreeSize = function() {
	var current = this.root;
	this.treeDepth++;
	this.AABB = new aabbObject().init_limits(new vec2(this.AABB.centre.x - (2.0 * this.AABB.extents.x), this.AABB.centre.y - (2.0 * this.AABB.extents.y)), 
											 new vec2(this.AABB.centre.x + (2.0 * this.AABB.extents.x), this.AABB.centre.y + (2.0 * this.AABB.extents.y)));
	this.root = new branchObject(1, this.treeDepth, this.AABB);
	//Copy back current tree data placed in the centre of the new Quad Tree
	this.root.SubBranches[0].SubBranches[3] = current.SubBranches[0];
	this.root.SubBranches[1].SubBranches[2] = current.SubBranches[1];
	this.root.SubBranches[2].SubBranches[1] = current.SubBranches[2];
	this.root.SubBranches[3].SubBranches[0] = current.SubBranches[3];
	//Re-insert those polys that were at the root level before
	for(var i = 0; i < current.numPolys; i++){
		this.insertPoly(this.root, current.polys[i]);
	}
	//console.log("Tree Size Stepped Up");
}

quadTreeObject.prototype.CheckForOverlap = function(aabb_one, aabb_two) {
	var ext = new vec2(0.0, 0.0);
	aabb_one.extents.add(aabb_two.extents, ext);
	var delta = new vec2(0.0, 0.0);
	aabb_one.centre.subtract(aabb_two.centre, delta);
	if(delta.x < 0.0)
		delta.x *= -1.0;
	if(delta.y < 0.0)
		delta.y *= -1.0;
	return delta.x <= ext.x && delta.y <= ext.y;
}