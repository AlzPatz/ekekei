function mapObject() 
{
	this.mapScalar = 3000.0;

	this.jsonObs;
	this.numJsonObjs = 0;

	this.rawMapData;

	this.polys;
	this.numPolys;

	this.tree;

	this.walldepth = 10.0;

	this.treeInitSize = 2;
	this.treeLeafDimension = 256;
}

mapObject.prototype.init = function() { 

	this.jsonObs = [];
	for(var j = 0; j < numLoadedJSONs; j++) {
		var name = loadedJSONNames[j];
		this.jsonObs[name] = JSON.parse(loadedJSONs[j].responseText);
		this.numJsonObjs++;
	}

	this.rawMapData = this.jsonObs["test_01"];

	this.polys = [];
	this.numPolys = 0;

	this.tree = new quadTreeObject();
	this.tree.init(new vec2(0.0, 0.0), this.treeInitSize, this.treeInitSize, this.treeLeafDimension);

	//Process Level
	for(var p = 0; p < this.rawMapData.NumMapPolys; p++) {
		for(sp = 0; sp < this.rawMapData.MapPolys[p].numSubPolys_Collision; sp++) {
			this.polys.push(new polyLevel(this.numPolys, 
							this.rawMapData.MapPolys[p].SubPolys_Collision[sp].numVerts,
							this.rawMapData.MapPolys[p].SubPolys_Collision[sp].Verts, this.mapScalar, this.walldepth, 0));
			this.tree.insert(this.polys[this.numPolys]);
			this.numPolys++;
		}
	}
}