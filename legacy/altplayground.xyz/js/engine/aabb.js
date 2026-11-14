function aabbObject()
{
	this.min;
	this.max;
	this.centre;
	this.extents;
}

aabbObject.prototype.init_verts = function(verts, num) {
	this.min = new vec2(verts[0].x, verts[0].y);
	this.max = new vec2(verts[0].x, verts[0].y);
	for(var n = 1; n < num; n++) {
		if(verts[n].x < this.min.x)
			this.min.x = verts[n].x;
		if(verts[n].y < this.min.y)
			this.min.y = verts[n].y;
		if(verts[n].x > this.max.x)
			this.max.x = verts[n].x;
		if(verts[n].y > this.max.y)
			this.max.y = verts[n].y;
	}
	this.centre = new vec2(0.0, 0.0);
	this.min.add(this.max, this.centre);
	this.centre.scaleSelf(0.5);
	this.extents = new vec2(0.0, 0.0);
	this.max.subtract(this.min, this.extents);
	this.extents.scaleSelf(0.5);
	return this;
}

aabbObject.prototype.init_limits = function(min, max) {
	this.min = new vec2(min.x, min.y);
	this.max = new vec2(max.x, max.y);
	this.centre = new vec2(0.0, 0.0);
	this.min.add(this.max, this.centre);
	this.centre.scaleSelf(0.5);
	this.extents = new vec2(0.0, 0.0);
	this.max.subtract(this.min, this.extents);
	this.extents.scaleSelf(0.5);
	return this;
}

aabbObject.prototype.Q1 = function() {
	return new aabbObject().init_limits(this.min, this.centre);
}
aabbObject.prototype.Q2 = function() {
	return new aabbObject().init_limits(new vec2(this.centre.x, this.min.y), new vec2(this.max.x, this.centre.y));
}
aabbObject.prototype.Q3 = function() {
	return new aabbObject().init_limits(new vec2(this.min.x, this.centre.y), new vec2(this.centre.x, this.max.y));
}
aabbObject.prototype.Q4 = function() {
	return new aabbObject().init_limits(this.centre, this.max);
}

aabbObject.prototype.Contains = function(point) {
    //using epsilon to try and gaurd against float rounding errors.
    if ((point.x > (this.min.x + epsilon) && point.x < (this.max.x - epsilon) &&
         (point.y > (this.min.y + epsilon) && point.y < (this.max.y - epsilon))))
    {
        return true;
    }
    return false;
}