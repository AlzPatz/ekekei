function mathObject()
{

}

mathObject.prototype.calcLineIntersect = function (s0, e0, s1, e1, out_point) {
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