//Ekekei Graphics Engine
//Pixel Peasant 2015, AlzPatz

/*
RENDER::
[Polygon Drawer]
Draw LineOfSightArea and Walls BASE
[Bitmapped Quad Drawer]
UpdateAndDrawWarpMap SEP (doesn’t use last)
[Polygon Drawer (Ring Shape)
UpdateAndDrawEchoMap SEP (doesn’t use last)
[Quad Drawer with Logic]
DrawWallsAndLineOFSightUnderEchoMap (ALT1)
[Quad Drawer with Logic]
CombineLastDrawnEchoMapWithNewShftScle (ALT1 + ALT2 ->OFF2)
[Expect.. BitmappedQuadDrawer]
DrawOtherEntities OFF2
[Quad with Effect]
DrawOntoNewOffScreenWarped OFF1
[Quad with Effect]
DrawOntoNewOffScreenMultiEffectInclMovie OFF2
[Quad with Effect]
DrawGUIOntoNewOffscreen OFF1
[Quad Drawer with Logic?]
CombineMultiEffectAndGuiOntoBackBuffer (OFF1 + OFF2 -> BB)
*/

/*
 * Prefer Long Source File than split for easier cross-function searching
 *
 * CONTENT (Can Search for Titles)
 *
 * 0). HELPER_FUNCTIONS
 *			- returnWorldPoint(screenpoint)
 *			- returnScreenPoint(worldpoint)
 *			- measureString(string, font, font_size)
 *			- setCameraPos(x, y)
 * 			- setCameraRot(r)
 * 			- setCameraZoom(z)
 * 1). INIT_CYCLE
 *			- initCanvas(canvas_id_name)
 *				. handleContextLost(ev)
 *				. handleContextRestored(ev)
 *			- initGLContextAndRendering()
 * 2). INIT_FUNCTIONS
 *			- getGLContext()
 *			- initCamera()
 *			- initContext()
 *			- initTextures()
 *				. isPowerOfTwo(n)
 *			- initFonts()
 *			- initShaders()
 *			- initRenderPipeline()
 *			x game.initialise()
 * 3). UPDATE_LOOP
 *			- update()
 * 4). RENDER_LOOP
 *			- prepareRenderPipelineForFrame()
 *			- render()
 *			- render_LevelGeometry()
 * 5). RENDER_FUNCTIONS
 *			- requestDraw_LevelTriangle(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col)
 *			- requestDraw_LevelCircle(pos, radius, num, depth, col)
 *
 */

function graphicsObject() {
	this.gl;

	this.textures;
	this.num_textures = 0;
	this.fonts;
	this.num_fonts = 0;
	this.shadersFragment;
	this.num_shadersFragment = 0;
	this.shadersVertex;
	this.num_shadersVertex = 0;

	this.clearColour = [0.0, 0.0, 0.0, 1.0];

	this.scale_renderSurfaceBorder = 256;
	this.scale_warpSurface = 0.5;
	this.scale_echoSurface = 0.5;

	this.v_width;
	this.v_height;
	this.v_halfwidth;
	this.v_halfheight;

	this.r_width;
	this.r_height;
	this.r_halfwidth;
	this.r_halfheight;

	this.w_width;
	this.w_height;

	this.e_width;
	this.e_height;

	this.camera_x = 0.0;
	this.camera_y = 0.0;
	this.camera_last_x = 0.0;
	this.camera_last_y = 0.0;
	this.camera_zoom;
	this.camera_one_over_zoom;
	this.camera_rotation;
	this.deg2rads;

	//Render Surface Sizes
	//BASE: LARGE_VARIABLE
	//ALT: LARGE_VARIABLE (x2)
	//OFFS: VIEW (x2)
	//WARP: SMALL_VARIABLE
	//ECHO: SMALL_VARIABLE

	this.texture_BASE;
	this.texture_LEVEL;
	this.texture_OFFS;
	this.texture_WARP;
	this.texture_ECHO;
	this.texture_ALT = [];

	this.renderBuffer_BASE;
	this.renderBuffer_LEVEL;
	this.renderBuffer_OFFS;
	this.renderBuffer_WARP;
	this.renderBuffer_ECHO;
	this.renderBuffer_ALT = [];

	this.frameBuffer_BASE;
	this.frameBuffer_LEVEL;
	this.frameBuffer_OFFS;
	this.frameBuffer_WARP;
	this.frameBuffer_ECHO;
	this.frameBuffer_ALT = [];

	this.alt_current_frame = 0;
	this.is_first_alt_frame = true;

	this.max_num_drawRequestsLevelTriangle = 4096;
	this.num_drawRequests_LevelTriangle = 0;
	this.drawRequests_LevelTriangle;

	this.max_num_drawRequestsDebugTriWorld = 2048;
	this.num_drawRequests_DebugTriWorld = 0;
	this.drawRequests_DebugTriWorld;

	this.max_num_drawRequestsEchoTwoTriangles = 2048;
	this.num_drawRequests_EchoTwoTriangles = 0;

	//Render Variables
	this.lt_vertexSizeInFloats;
	this.lt_vertexSizeInBytes;
	this.lt_vertices;
	this.lt_viewPosition;
	this.lt_viewColour;
	this.lt_offset_Position;
	this.lt_offset_Colour;

	this.dtw_vertexSizeInFloats;
	this.dtw_vertexSizeInBytes;
	this.dtw_vertices;
	this.dtw_viewPosition;
	this.dtw_viewColour;
	this.dtw_offset_Position;
	this.dtw_offset_Colour;

	this.et_vertexSizeInFloats;
	this.et_vertexSizeInBytes;
	this.et_vertices;
	this.et_viewPosition;
	this.et_viewIntensity;
	this.et_offset_Position;
	this.et_offset_Intensity;

	this.sw_vertexSizeInFloats;
	this.sw_vertexSizeInBytes;
	this.sw_vertices;
	this.sw_view_Pos;
	this.sw_view_Tex;
	this.sw_view_Int;
	this.sw_offset_Pos;
	this.sw_offset_Tex;
	this.sw_offset_Int;
	this.sw_indices;

	//Vertex Buffers
	this.vertexBuffer_LevelTriangles;
	this.vertexBuffer_Quad;
	this.vertexBuffer_QuadWarpEffect;
	this.vertexBuffer_EchoTrianglesAndIntensity;
	this.vertexBuffer_DebugTriWorld;
	this.vertexBuffer_ShockWave;

	//Index Buffers
	this.indexBuffer_ShockWave;


	this.noiseImage; //These are set from core.js
	this.shockWaveDistortImage; //These are set from core.js

	//Shader Programs
	this.shaderProg_LevelGeometry;
	this.shaderProg_Echo;
	this.shaderProg_LevelUnderEchoMap;
	this.shaderProg_BlendLevelFrames;
	this.shaderProg_ShockWave;
	this.shaderProg_WarpEffect;
	this.shaderProg_PostProcess;
	this.shaderProg_DebugTriangles_World;

	//Camera Matrices
	this.cameraMatrix_Ortho_Level;

	//Other Uniforms
	this.echo_uniformColour = [1.0, 1.0, 1.0, 1.0];

	//Camera Calcs
	this.o_left;
	this.o_right;
	this.o_top;
	this.o_bottom;
	this.o_rotation;
	this.o_translate = [];

	//Shader Variables
	this.pp_time = 0.0;
	this.pp_time_max = 100.0;
	this.pp_time_speedscalar = 0.1;

	this.blur = 0.6;
	this.warpFactor = 0.02;

	//Shock Wave Control
	this.sw_max_number = 100;
	this.sw_num_active = 0;
	this.sw_active = new Int8Array(this.sw_max_number);
	this.sw_x = new Float32Array(this.sw_max_number);
	this.sw_y = new Float32Array(this.sw_max_number);
	this.sw_s = new Float32Array(this.sw_max_number);
	this.sw_i = new Float32Array(this.sw_max_number);
	this.sw_count = new Float32Array(this.sw_max_number);

	this.sw_min = new Float32Array(this.sw_max_number);
	this.sw_max = new Float32Array(this.sw_max_number);
	this.sw_duration = new Float32Array(this.sw_max_number);
	this.sw_intensity = new Float32Array(this.sw_max_number);
	this.resetShockWave();
}

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 0). HELPER_FUNCTIONS (START)
//*******************************************************************************************
//Screen point within the reference frame of top left being (0,0), bottom right being (v_width, v_height)
graphicsObject.prototype.returnWorldPoint = function(screenpoint) {
	var worldpoint = new vec2(screenpoint.x, screenpoint.y);
	worldpoint.x -= this.v_halfwidth;
	worldpoint.y -= this.v_halfheight;
	worldpoint.y = -worldpoint.y;
	worldpoint.scaleSelf(this.camera_one_over_zoom);
	worldpoint.rotateSelf(this.camera_rotation * this.deg2rads);
	worldpoint.x += this.camera_x;
	worldpoint.y += this.camera_y;
	return worldpoint;
}

//Screen point within the reference frame of top left being (0,0), bottom right being (v_width, v_height)
graphicsObject.prototype.returnScreenPoint = function(worldpoint) {
	var screenpoint = new vec2(worldpoint.x, worldpoint.y);
	screenpoint.x -= this.camera_x;
	screenpoint.y -= this.camera_y;
	screenpoint.rotateSelf(-this.camera_rotation * this.deg2rads);
	screenpoint.scaleSelf(this.camera_zoom);
	screenpoint.y = -screenpoint.y;
	screenpoint.x += this.v_halfwidth;
	screenpoint.y += this.v_halfheight;
	return screenpoint;
}

graphicsObject.prototype.measureString = function(string, font, font_size) {
	this.wlength = 0.0;
	for(var c = 0; c < string.length; c++) {
		if(this.fonts[font].characters[string[c]]) {
			this.wlength += this.fonts[font].characters[string[c]].xadvance;
		}
	}
	this.wlength = this.wlength * (font_size / this.fonts[font].size);
	return this.wlength;
}

graphicsObject.prototype.setCameraPos = function(x, y) { 
	if((x != undefined) && (y != undefined)) {
		this.camera_x = x;
		this.camera_y = y;
	} 
}

graphicsObject.prototype.setCameraRot = function(r) { 
	if(r != undefined) {
		this.camera_rotation = r;
	} 
}

//Camera zoom helper (use to set, limits and calcs one over values)
graphicsObject.prototype.setCameraZoom = function(zoom) { 
	if(zoom < 0.000001) { zoom = 0.00001; } 
	this.camera_zoom = zoom;
	this.camera_one_over_zoom = 1.0 / this.camera_zoom;
}

graphicsObject.prototype.resetShockWave = function() {
	for(var s = 0; s < this.sw_max_number; s++) {
		this.sw_active[s] = -1;
		this.sw_x[s] = 0.0;
		this.sw_y[s] = 0.0;
		this.sw_s[s] = 0.0;
		this.sw_i[s] = 0.0;
		this.sw_count[s] = 0.0;
		this.sw_min[s] = 0.0;
		this.sw_max[s] = 0.0;
		this.sw_intensity[s] = 0.0;
		this.sw_duration[s] = 0.0;
	}
}

graphicsObject.prototype.triggerShockWave = function(x, y, min, max, duration, intensity) {
	if(this.sw_num_active == this.sw_max_number) {
		console.log("Max Number of ShockWaves reached (remove this debug comment in final)");
		return;
	}

	//Find empty
	this.indexToUse = -1;
	for(var s = 0 ; s < this.sw_max_number; s++) {
		if(this.sw_active[s] === -1) {
			this.indexToUse = s;
			s = this.sw_max_number; //Cause loop drop
		}
	}

	this.sw_active[this.indexToUse] = 1;
	this.sw_x[this.indexToUse] = x;
	this.sw_y[this.indexToUse] = y;
	this.sw_min[this.indexToUse] = min;
	this.sw_max[this.indexToUse] = max;
	this.sw_intensity[this.indexToUse] = intensity;
	this.sw_duration[this.indexToUse] = duration;
	//TO DO :: need to set any of the variables dirst in case we do not update before we hit this part (shouldnt be the case, can prob ignore but in case some sort of error found look here. this is too long lol)
	this.sw_count[this.indexToUse] = 0.0;
	this.sw_num_active++;

	//console.log("Shochwave Triggered: " + x + "," + y + "," + min + "," + max + "," + duration + "," + intensity);
}

//*******************************************************************************************
// 0). HELPER_FUNCTIONS (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 1). INIT_CYLCE (START)
//*******************************************************************************************
graphicsObject.prototype.initCanvas = function(canvas_id_name) { 
	this.canvas = document.getElementById(canvas_id_name);
	if(this.canvas == null) {
		alert("There is no canvas on this page");
	}
	else {
		this.v_width = this.canvas.width;
		this.v_height = this.canvas.height;
		this.v_halfwidth = 0.5 * this.v_width;
		this.v_halfheight = 0.5 * this.v_height;

		//Render surface is larger than view provided by canvas
		this.r_width = this.v_width + (2.0 * this.scale_renderSurfaceBorder);
		this.r_height = this.v_height + (2.0 * this.scale_renderSurfaceBorder);
		this.r_halfwidth = 0.5 * this.r_width;
		this.r_halfheight = 0.5 * this.r_height;

		this.w_width = Math.floor(this.scale_warpSurface * this.v_width);
		this.w_height = Math.floor(this.scale_warpSurface * this.v_height);

		this.e_width = Math.floor(this.scale_echoSurface * this.r_width);
		this.e_height = Math.floor(this.scale_echoSurface * this.r_height);

		this.canvas.addEventListener('webglcontextlost', handleContextLost, false);
		this.canvas.addEventListener('webglcontextrestored', handleContextRestored, false);
	}
}
		//Context Handlers
		//==
		function handleContextLost(ev) { 
			alert("Context Lost");
			cancelAnimationFrame(this.animRequestID);
			ev.preventDefault();
		}

		function handleContextRestored(ev) { 
			alert("Context Restored");
			graphics.initGLContextAndRendering();
		}
		//==

		//Arrive here from Core.js once assets are loaded, return to programLoop once complete
graphicsObject.prototype.initGLContextAndRendering = function() { 
		this.getGLContext();
		this.initCamera();
		this.initContext();
		this.initTextures();
		this.initFonts();
		this.initShaders();
		this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);
		this.initRenderPipeline();
		game.initialise(); //best place for this? (****)
		//Hand back to core.js, programLoop()
		requestAnimFrame(programLoop);
}
//*******************************************************************************************
// 1). INIT_CYLCE (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 2). INIT_FUNCTIONS (START)
//*******************************************************************************************
graphicsObject.prototype.getGLContext = function(){
	var ctx = null; //temp name for context
	var names = ["webgl", "experimental-webgl", "webkit-3d", "moz-webgl"];
	for(var i=0; i<names.length;i++) {
		try {
			ctx = this.canvas.getContext(names[i], {premultipliedAlpha:true});
		}
		catch(e){ }
		if(ctx) {
			break;
		}
	}
	if(ctx === null) {
		alert("Could not initialise WebGL");
		this.gl =  null;
	}
	else {
		this.gl =  ctx;
	}	
}

graphicsObject.prototype.initCamera = function() {
	//Default settings for camera is no zoom, pointing at world origin (0,0)
	this.camera_x = 0.0;
	this.camera_y = 0.0;
	this.camera_zoom = 1.0;
	this.camera_one_over_zoom = 1.0;
	this.camera_rotation = 0.0;
	this.deg2rads = (2.0 * Math.PI) / 360.0;
	this.rad2degs = 1.0 / this.deg2rads;
}

graphicsObject.prototype.initContext = function() {
	//Ensure images are unpacked upside down to work with webGL
	this.gl.pixelStorei(this.gl.UNPACK_FLIP_Y_WEBGL, true);
	//Ensure images are unpacked with pre-multiplied alpha
	this.gl.pixelStorei(this.gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);			
	this.gl.enable(this.gl.DEPTH_TEST);
	this.gl.enable(this.gl.BLEND);
	//this.gl.blendFunc(this.gl.ONE, this.gl.ONE_MINUS_SRC_ALPHA); //This one should be correct for pre multiplied alpha...
	this.gl.blendFunc(this.gl.SRC_ALPHA, this.gl.ONE_MINUS_SRC_ALPHA);	
	this.gl.disable(this.gl.CULL_FACE);
}

graphicsObject.prototype.initFonts = function() { 
	this.fonts = [];
	for(var f = 0; f < numLoadedFontTextFiles; f++) { 
		var name = loadedFontTextFiles[f].str_name_pass;
		var fsize =  loadedFontTextFiles[f].font_size_pass;
		var pwidth =  loadedFontTextFiles[f].font_pwidth_pass;
		//console.log(name);
		var txt = loadedFontTextFiles[f].responseText;
		var lines = txt.split("\n");
		var numLines = lines.length;
		var isChar = false;
			
		this.fonts[name] = new font(name, fsize, pwidth);	
		this.fonts[name].characters = [];
						
		var id;
		var x;
		var y;
		var width;
		var height;
		var xoffset;
		var yoffset;
		var xadvance;
		var page;
		
		for(var l = 0; l < numLines; l++) { 
			var line = lines[l];
			if(isChar) { 
				var bits = line.split(" ");
				
				for(var c = 0; c < bits.length; c++) { 
					if(bits[c].indexOf("id=") != -1) { 
						id = bits[c].substr(3, bits[c].length - 3);
						//console.log(id);
						continue;
					}
					if(bits[c].indexOf("x=") != -1) { 
						x = bits[c].substr(2, bits[c].length - 2);
						//console.log(x);
						continue;
					}
					if(bits[c].indexOf("y=") != -1) { 
						y = bits[c].substr(2, bits[c].length - 2);
						//console.log(y);
						continue;
					}
					if(bits[c].indexOf("width=") != -1) { 
						width = bits[c].substr(6, bits[c].length - 6);
						//console.log(width);
						continue;
					}
					if(bits[c].indexOf("height=") != -1) { 
						height = bits[c].substr(7, bits[c].length - 7);
						//console.log(height);
						continue;
					}
					if(bits[c].indexOf("xoffset=") != -1) { 
						xoffset = bits[c].substr(8, bits[c].length - 8);
						//console.log(xoffset);
						continue;
					}
					if(bits[c].indexOf("yoffset=") != -1) { 
						yoffset = bits[c].substr(8, bits[c].length - 8);
						//console.log(yoffset);
						continue;
					}
					if(bits[c].indexOf("xadvance=") != -1) { 
						xadvance = bits[c].substr(9, bits[c].length - 9);
						//console.log(xadvance);
						continue;
					}
					if(bits[c].indexOf("page=") != -1) { 
						page = bits[c].substr(5, bits[c].length - 5);
						//console.log(page);
						continue;
					}
				}
				
				//Create character
				this.fonts[name].characters[String.fromCharCode(parseInt(id))] = new char(this.fonts[name], x, y, width, height, xoffset, yoffset, xadvance, page);
			}
			else { 
				if(line.indexOf("chars count=") != -1) { 
					isChar = true;
				}
			}
		}
	}
}

graphicsObject.prototype.loadShaders = function() { 
	//Add Shader Load Code Here
	loadShader("levelgeometry", "fx/levelGeometry.vert", "vertex");
	loadShader("levelgeometry", "fx/levelGeometry.frag", "fragment");
	loadShader("echorender", "fx/echo.vert", "vertex");
	loadShader("echorender", "fx/echo.frag", "fragment");
	loadShader("echolevelcombine", "fx/quadTexture.vert", "vertex");
	loadShader("echolevelcombine", "fx/echoLevelCombine.frag", "fragment");
	loadShader("blendlevel", "fx/quadTexture.vert", "vertex");
	loadShader("blendlevel", "fx/levelBlend.frag", "fragment");
	loadShader("shockwave", "fx/shockwave.vert", "vertex");
	loadShader("shockwave", "fx/shockwave.frag", "fragment");
	loadShader("warpeffect", "fx/quadWarpEffect.vert", "vertex");
	loadShader("warpeffect", "fx/warpEffect.frag", "fragment");
	loadShader("postprocess", "fx/postprocess.vert", "vertex");
	loadShader("postprocess", "fx/postProcess.frag", "fragment");
	loadShader("debugtriworld", "fx/debugtriworld.vert", "vertex");
	loadShader("debugtriworld", "fx/debugtriworld.frag", "fragment");
}

graphicsObject.prototype.initShaders = function() {
	//Create shader arrays
	this.shadersFragment = [];
	this.shadersVertex = [];

	//Create and compile fragment shaders
	for(var f = 0; f < numLoadedFragmentShaderFiles; f++) {
		var name = loadedFragmentShaderFiles[f].str_name_pass;
		var script = loadedFragmentShaderFiles[f].responseText;
		this.shadersFragment[name] = this.gl.createShader(this.gl.FRAGMENT_SHADER);
		this.gl.shaderSource(this.shadersFragment[name], script);
		this.gl.compileShader(this.shadersFragment[name]);
		if(!this.gl.getShaderParameter(this.shadersFragment[name], this.gl.COMPILE_STATUS)) {
			alert("Fragment Shader " + name + " Load Fail ::> " + this.gl.getShaderInfoLog(this.shadersFragment[name]));
		return null;
		}
		this.num_shadersFragment++; //No current use for this
	}

	//Create and compile vertex shaders
	for(var v = 0; v < numLoadedVertexShaderFiles; v++) {
		var name = loadedVertexShaderFiles[v].str_name_pass;
		var script = loadedVertexShaderFiles[v].responseText;
		this.shadersVertex[name] = this.gl.createShader(this.gl.VERTEX_SHADER);
		this.gl.shaderSource(this.shadersVertex[name], script);
		this.gl.compileShader(this.shadersVertex[name]);
		if(!this.gl.getShaderParameter(this.shadersVertex[name], this.gl.COMPILE_STATUS)) {
			alert("Vertex Shader " + name + " Load Fail ::> " + this.gl.getShaderInfoLog(this.shadersVertex[name]));
		return null;
		}
		this.num_shadersVertex++; //No current use forr this
	}

	//Level Geometry
	this.shaderProg_LevelGeometry = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_LevelGeometry, this.shadersVertex["levelgeometry"]);
	this.gl.attachShader(this.shaderProg_LevelGeometry, this.shadersFragment["levelgeometry"]);
	this.gl.linkProgram(this.shaderProg_LevelGeometry);
	if(!this.gl.getProgramParameter(this.shaderProg_LevelGeometry, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Level Geometry");
	}
	this.gl.useProgram(this.shaderProg_LevelGeometry);
	this.shaderProg_LevelGeometry.uniform_uCameraMatrix = this.gl.getUniformLocation(this.shaderProg_LevelGeometry , "uCameraMatrix");
	this.shaderProg_LevelGeometry.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_LevelGeometry , "aPosition");	
	this.shaderProg_LevelGeometry.attribute_aColour = this.gl.getAttribLocation(this.shaderProg_LevelGeometry , "aColour");

	//Echo Offscreen Render
	this.shaderProg_Echo = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_Echo, this.shadersVertex["echorender"]);
	this.gl.attachShader(this.shaderProg_Echo, this.shadersFragment["echorender"]);
	this.gl.linkProgram(this.shaderProg_Echo);
	if(!this.gl.getProgramParameter(this.shaderProg_Echo, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Echo Render");
	}
	this.gl.useProgram(this.shaderProg_Echo);
	this.shaderProg_Echo.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_Echo , "aPosition");	
	this.shaderProg_Echo.attribute_aIntensity = this.gl.getAttribLocation(this.shaderProg_Echo , "aIntensity");
	this.shaderProg_Echo.uniform_uCameraMatrix = this.gl.getUniformLocation(this.shaderProg_Echo, "uCameraMatrix");
	this.shaderProg_Echo.uniform_uColour = this.gl.getUniformLocation(this.shaderProg_Echo, "uColour");
	
	//Echo Level Combine
	this.shaderProg_LevelUnderEchoMap = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_LevelUnderEchoMap, this.shadersVertex["echolevelcombine"]);
	this.gl.attachShader(this.shaderProg_LevelUnderEchoMap, this.shadersFragment["echolevelcombine"]);
	this.gl.linkProgram(this.shaderProg_LevelUnderEchoMap);
	if(!this.gl.getProgramParameter(this.shaderProg_LevelUnderEchoMap, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Echo Level Combine");
	}
	this.gl.useProgram(this.shaderProg_LevelUnderEchoMap);
	this.shaderProg_LevelUnderEchoMap.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_LevelUnderEchoMap , "aPosition");	
	this.shaderProg_LevelUnderEchoMap.attribute_aColour = this.gl.getAttribLocation(this.shaderProg_LevelUnderEchoMap , "aTexCoord");
	this.shaderProg_LevelUnderEchoMap.uniform_SamplerLevel = this.gl.getUniformLocation(this.shaderProg_LevelUnderEchoMap, "uSamplerLevel");
	this.shaderProg_LevelUnderEchoMap.uniform_SamplerEcho = this.gl.getUniformLocation(this.shaderProg_LevelUnderEchoMap, "uSamplerEcho");

	//Level Blend
	this.shaderProg_BlendLevelFrames = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_BlendLevelFrames, this.shadersVertex["blendlevel"]);
	this.gl.attachShader(this.shaderProg_BlendLevelFrames, this.shadersFragment["blendlevel"]);
	this.gl.linkProgram(this.shaderProg_BlendLevelFrames);
	if(!this.gl.getProgramParameter(this.shaderProg_BlendLevelFrames, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Blend Level");
	}
	this.gl.useProgram(this.shaderProg_BlendLevelFrames);
	this.shaderProg_BlendLevelFrames.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_BlendLevelFrames , "aPosition");	
	this.shaderProg_BlendLevelFrames.attribute_aTexCoord = this.gl.getAttribLocation(this.shaderProg_BlendLevelFrames , "aTexCoord");
	this.shaderProg_BlendLevelFrames.uniform_SamplerNew = this.gl.getUniformLocation(this.shaderProg_BlendLevelFrames, "uSamplerNew");
	this.shaderProg_BlendLevelFrames.uniform_SamplerOld = this.gl.getUniformLocation(this.shaderProg_BlendLevelFrames, "uSamplerOld");
	this.shaderProg_BlendLevelFrames.uniform_Shift = this.gl.getUniformLocation(this.shaderProg_BlendLevelFrames, "uShift");

	//Rendering the shockwave gradient
	this.shaderProg_ShockWave  = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_ShockWave , this.shadersVertex["shockwave"]);
	this.gl.attachShader(this.shaderProg_ShockWave , this.shadersFragment["shockwave"]);
	this.gl.linkProgram(this.shaderProg_ShockWave );
	if(!this.gl.getProgramParameter(this.shaderProg_ShockWave , this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : ShockWave");
	}
	this.gl.useProgram(this.shaderProg_ShockWave);
	this.shaderProg_ShockWave.uniform_Sampler = this.gl.getUniformLocation(this.shaderProg_ShockWave , "uSampler");
	this.shaderProg_ShockWave.uniform_CameraMatrix = this.gl.getUniformLocation(this.shaderProg_ShockWave , "uCameraMatrix");
	this.shaderProg_ShockWave.attribute_Position = this.gl.getAttribLocation(this.shaderProg_ShockWave , "aPosition");	
	this.shaderProg_ShockWave.attribute_TexCoord = this.gl.getAttribLocation(this.shaderProg_ShockWave , "aTexCoord");
	this.shaderProg_ShockWave.attribute_Intensity = this.gl.getAttribLocation(this.shaderProg_ShockWave , "aIntensity");

	//Warp Effect
	this.shaderProg_WarpEffect = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_WarpEffect, this.shadersVertex["warpeffect"]);
	this.gl.attachShader(this.shaderProg_WarpEffect, this.shadersFragment["warpeffect"]);
	this.gl.linkProgram(this.shaderProg_WarpEffect);
	if(!this.gl.getProgramParameter(this.shaderProg_WarpEffect, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Warp Effect");
	}
	this.gl.useProgram(this.shaderProg_WarpEffect);
	this.shaderProg_WarpEffect.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_WarpEffect , "aPosition");	
	this.shaderProg_WarpEffect.attribute_aTexCoord_View = this.gl.getAttribLocation(this.shaderProg_WarpEffect , "aTexCoord_View");
	this.shaderProg_WarpEffect.attribute_aTexCoord_Warp = this.gl.getAttribLocation(this.shaderProg_WarpEffect , "aTexCoord_Warp");
	this.shaderProg_WarpEffect.uniform_WarpFactor = this.gl.getUniformLocation(this.shaderProg_WarpEffect, "uWarpFactor");
	this.shaderProg_WarpEffect.uniform_SamplerLevel = this.gl.getUniformLocation(this.shaderProg_WarpEffect, "uSamplerLevel");
	this.shaderProg_WarpEffect.uniform_SamplerWarp = this.gl.getUniformLocation(this.shaderProg_WarpEffect, "uSamplerWarp");

	//Post Process
	this.shaderProg_PostProcess = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_PostProcess, this.shadersVertex["postprocess"]);
	this.gl.attachShader(this.shaderProg_PostProcess, this.shadersFragment["postprocess"]);
	this.gl.linkProgram(this.shaderProg_PostProcess);
	if(!this.gl.getProgramParameter(this.shaderProg_PostProcess, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Post Proces");
	}
	this.gl.useProgram(this.shaderProg_PostProcess);
	this.shaderProg_PostProcess.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_PostProcess , "aPosition");	
	this.shaderProg_PostProcess.attribute_aTexCoord = this.gl.getAttribLocation(this.shaderProg_PostProcess , "aTexCoord");
	this.shaderProg_PostProcess.uniform_SamplerGame = this.gl.getUniformLocation(this.shaderProg_PostProcess, "uSamplerGame");
	this.shaderProg_PostProcess.uniform_SamplerNoise = this.gl.getUniformLocation(this.shaderProg_PostProcess, "uSamplerNoise");
	this.shaderProg_PostProcess.uniform_ParamTime = this.gl.getUniformLocation(this.shaderProg_PostProcess, "params.time");
	this.shaderProg_PostProcess.uniform_ParamBlur = this.gl.getUniformLocation(this.shaderProg_PostProcess, "params.blur");
	

	//Debug Triangle World 
	this.shaderProg_DebugTriangles_World = this.gl.createProgram();
	this.gl.attachShader(this.shaderProg_DebugTriangles_World, this.shadersVertex["debugtriworld"]);
	this.gl.attachShader(this.shaderProg_DebugTriangles_World, this.shadersFragment["debugtriworld"]);
	this.gl.linkProgram(this.shaderProg_DebugTriangles_World);
	if(!this.gl.getProgramParameter(this.shaderProg_DebugTriangles_World, this.gl.LINK_STATUS)) {
		alert("Failed to initalise and link shaders : Debug World Triangle Geometry");
	}
	this.gl.useProgram(this.shaderProg_DebugTriangles_World);
	this.shaderProg_DebugTriangles_World.uniform_uCameraMatrix = this.gl.getUniformLocation(this.shaderProg_DebugTriangles_World , "uCameraMatrix");
	this.shaderProg_DebugTriangles_World.attribute_aPosition = this.gl.getAttribLocation(this.shaderProg_DebugTriangles_World , "aPosition");	
	this.shaderProg_DebugTriangles_World.attribute_aColour = this.gl.getAttribLocation(this.shaderProg_DebugTriangles_World , "aColour");

}

graphicsObject.prototype.initTextures = function() { 
	//create texture array
	this.textures = [];
	for(var t = 0; t < numloadedImages; t++) { 
		var name = loadedImagesTextureNames[t];
		this.textures[name] = this.gl.createTexture();
		this.num_textures++;		
		this.gl.bindTexture(this.gl.TEXTURE_2D, this.textures[name]);
		//Load different if power or 2 or not
		if(isPowerOfTwo(loadedImages[t].width) & isPowerOfTwo(loadedImages[t].height)) { 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR);
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR_MIPMAP_NEAREST);
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.REPEAT); 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.REPEAT);
			this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, loadedImages[t]);
     		this.gl.generateMipmap(this.gl.TEXTURE_2D);
		}
		else { 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.NEAREST); 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.NEAREST); 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE); 
			this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
			this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, loadedImages[t]);
		}
		this.gl.bindTexture(this.gl.TEXTURE_2D, null);
	}
	
	//Add the White and Black Pixel textures to the avaliable list
	if(!this.textures["blackpixel"]) {
		this.textures["blackpixel"] = this.gl.createTexture();
		this.num_textures++;		
		this.gl.bindTexture(this.gl.TEXTURE_2D, this.textures["blackpixel"]);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR_MIPMAP_NEAREST);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.REPEAT); 
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.REPEAT);
		this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, this.blackPixelImage);
     	this.gl.generateMipmap(this.gl.TEXTURE_2D);
	}
	else {
		console.log("The user has loaded their own image called blackpixel");
	}

	if(!this.textures["whitepixel"]) {
		this.textures["whitepixel"] = this.gl.createTexture();
		this.num_textures++;		
		this.gl.bindTexture(this.gl.TEXTURE_2D, this.textures["whitepixel"]);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR_MIPMAP_NEAREST);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.REPEAT); 
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.REPEAT);
		this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, this.whitePixelImage);
     	this.gl.generateMipmap(this.gl.TEXTURE_2D);
	}
	else {
		console.log("The user has loaded their own image called whitepixel");
	}
	
	//Create noise texture for shader
	this.noisetexture = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.noisetexture);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.NEAREST); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.MIRRORED_REPEAT); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.MIRRORED_REPEAT);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, this.noiseImage);
	this.gl.bindTexture(this.gl.TEXTURE_2D, null);

	//Create shockwave texture for shader
	this.shockWaveDistortTexture = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.shockWaveDistortTexture);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.NEAREST); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.gl.RGBA, this.gl.UNSIGNED_BYTE, this.shockWaveDistortImage);
	this.gl.bindTexture(this.gl.TEXTURE_2D, null);
}

		var isPowerOfTwo = function(n) { 
			var ns = n.toString();
			switch(ns) { 
				case "2":
					return true;
				break;
				case "2":
					return true;
				break;
				case "4":
					return true;
				break;
				case "8":
					return true;
				break;
				case "16":
					return true;
				break;
				case "32":
					return true;
				break;
				case "64":
					return true;
				break;
				case "128":
					return true;
				break;
				case "256":
					return true;
				break;
				case "512":
					return true;
				break;
				case "1024":
					return true;
				break;
				case "2048":
					return true;
				break;
				case "4096":
					return true;
				break;
				case "8192":
					return true;
				break;
			}
			return false;
		}

graphicsObject.prototype.initRenderPipeline = function() {
	//Set up the Render Surface Buffers
	this.initRenderBuffers();
	//Compile and Link Shaders
	this.initShaders();
	//Create Vertex and Index Buffers
	this.initVertexAndIndexBuffers();
	//Create Static Arrays for Rendering
	this.initStaticArraysForRendering();
}

graphicsObject.prototype.initRenderBuffers = function() {
	//BASE (LARGE_VARIABLE Size). For drawing the level geometry on 

	//Texture
	this.texture_BASE = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_BASE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.r_width, this.r_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

	//Renderbuffer
	this.renderBuffer_BASE = this.gl.createRenderbuffer();
	this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_BASE);
	this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.r_width, this.r_height);

	//FrameBuffer
	this.frameBuffer_BASE = this.gl.createFramebuffer();
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_BASE);
	this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_BASE, 0);
	this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_BASE);

	//LEVEL (LARGE_VARIABLE Size). For drawing the level geometry on through the echo effect 

	//Texture
	this.texture_LEVEL = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_LEVEL);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.r_width, this.r_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

	//Renderbuffer
	this.renderBuffer_LEVEL = this.gl.createRenderbuffer();
	this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_LEVEL);
	this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.r_width, this.r_height);

	//FrameBuffer
	this.frameBuffer_LEVEL = this.gl.createFramebuffer();
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_LEVEL);
	this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_LEVEL, 0);
	this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_LEVEL);

	//Offscreen Buffer (VIEW Size)

	//Texture
	this.texture_OFFS = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_OFFS);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.v_width, this.v_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

	//Renderbuffer
	this.renderBuffer_OFFS = this.gl.createRenderbuffer();
	this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_OFFS);
	this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.v_width, this.v_height);

	//FrameBuffer
	this.frameBuffer_OFFS = this.gl.createFramebuffer();
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_OFFS);
	this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_OFFS, 0);
	this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_OFFS);

	for(var i = 0; i < 2; i++) {
		
		//Alternating Buffers (LARGE_VARIABLE Size)

		//Texture
		this.texture_ALT[i] = this.gl.createTexture();
		this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_ALT[i]);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
		this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
		this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.r_width, this.r_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

		//Renderbuffer
		this.renderBuffer_ALT[i] = this.gl.createRenderbuffer();
		this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_ALT[i]);
		this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.r_width, this.r_height);

		//FrameBuffer
		this.frameBuffer_ALT[i] = this.gl.createFramebuffer();
		this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_ALT[i]);
		this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_ALT[i], 0);
		this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_ALT[i]);
	}

	//WARP (SMALL_VARIABLE Size)

	//Texture
	this.texture_WARP = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_WARP);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.w_width, this.w_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

	//Renderbuffer
	this.renderBuffer_WARP = this.gl.createRenderbuffer();
	this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_WARP);
	this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.w_width, this.w_height);

	//FrameBuffer
	this.frameBuffer_WARP = this.gl.createFramebuffer();
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_WARP);
	this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_WARP, 0);
	this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_WARP);

	//ECHO (SMALL_VARIABLE Size)

	//Texture
	this.texture_ECHO = this.gl.createTexture();
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_ECHO);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MAG_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_MIN_FILTER, this.gl.LINEAR); 
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_S, this.gl.CLAMP_TO_EDGE);
	this.gl.texParameteri(this.gl.TEXTURE_2D, this.gl.TEXTURE_WRAP_T, this.gl.CLAMP_TO_EDGE);
	this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA, this.e_width, this.e_height, 0, this.gl.RGBA, this.gl.UNSIGNED_BYTE, null);	

	//Renderbuffer
	this.renderBuffer_ECHO = this.gl.createRenderbuffer();
	this.gl.bindRenderbuffer(this.gl.RENDERBUFFER, this.renderBuffer_ECHO);
	this.gl.renderbufferStorage(this.gl.RENDERBUFFER, this.gl.DEPTH_COMPONENT16, this.e_width, this.e_height);

	//FrameBuffer
	this.frameBuffer_ECHO = this.gl.createFramebuffer();
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_ECHO);
	this.gl.framebufferTexture2D(this.gl.FRAMEBUFFER, this.gl.COLOR_ATTACHMENT0, this.gl.TEXTURE_2D, this.texture_ECHO, 0);
	this.gl.framebufferRenderbuffer(this.gl.FRAMEBUFFER, this.gl.DEPTH_ATTACHMENT, this.gl.RENDERBUFFER, this.renderBuffer_ECHO);
}

graphicsObject.prototype.initVertexAndIndexBuffers = function() {
	//Level Triangles
	this.vertexBuffer_LevelTriangles = this.gl.createBuffer();
	if(!this.vertexBuffer_LevelTriangles ) { 
		alert("Level Triangle Vertex Buffer Creation Failed");
	}

	//Debug World Triangles
	this.vertexBuffer_DebugTriWorld = this.gl.createBuffer();
	if(!this.vertexBuffer_DebugTriWorld ) { 
		alert("Debug Triangle World Buffer Creation Failed");
	}

	//Shock Wave 
	this.vertexBuffer_ShockWave = this.gl.createBuffer();
	if(!this.vertexBuffer_ShockWave ) { 
		alert("Vertex Buffer (ShockWave) Creation Failed");
	}
	
	this.indexBuffer_ShockWave = this.gl.createBuffer();
	if(!this.indexBuffer_ShockWave) { 
		alert("Index Buffer (ShockWave) Creation Failed");
	}

	//Echo Triangles
	this.vertexBuffer_EchoTrianglesAndIntensity = this.gl.createBuffer();
	if(!this.vertexBuffer_EchoTrianglesAndIntensity ) { 
		alert("Echo Triangle Vertex Buffer Creation Failed");
	}

	//Full Screen Quad Buffer
	this.vertexBuffer_Quad = this.gl.createBuffer();
	if(!this.vertexBuffer_Quad) {
	alert("Quad Vertex Buffer Creation Failed");
	}

		//We can load the fullscreen quad buffer vertices now as they don't change. No indices, two triangles, 6 vertices. Data as x,y,texX,texY
		//OpenGL NDC Space (-1 to +1 left to right and -1 to +1 bottom to top)
		//OpenGL TexCorrd (0,0 is bottom left)
		var verts = [
		-1.0,-1.0, 0.0, 0.0,
		-1.0,1.0, 0.0, 1.0,
		 1.0, 1.0, 1.0, 1.0,
		-1.0,-1.0, 0.0, 0.0,
		 1.0, 1.0, 1.0, 1.0,
		 1.0, -1.0, 1.0, 0.0,
		];

	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_Quad, this.gl.STATIC_DRAW);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, new Float32Array(verts), this.gl.STATIC_DRAW);
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);

	//Warp View Effect Quad (View out of Render Area)
	this.vertexBuffer_QuadWarpEffect = this.gl.createBuffer();
	if(!this.vertexBuffer_QuadWarpEffect) {
	alert("Warp Effect Quad Vertex Buffer Creation Failed");
	}

		var x0 = this.scale_renderSurfaceBorder / this.r_width;
		var x1 = 1.0 - x0;
		var y0 = this.scale_renderSurfaceBorder / this.r_height;
		var y1 = 1.0 - y0;

		//We can load the fullscreen quad buffer vertices now as they don't change. No indices, two triangles, 6 vertices. Data as x,y,texX,texY
		//OpenGL NDC Space (-1 to +1 left to right and -1 to +1 bottom to top)
		//OpenGL TexCorrd (0,0 is bottom left)

		var vertsq = [
		-1.0,-1.0, 0.0, 0.0, x0, y0,
		-1.0,1.0, 0.0, 1.0, x0, y1,
		 1.0, 1.0, 1.0, 1.0, x1, y1, 
		-1.0,-1.0, 0.0, 0.0, x0, y0,
		 1.0, 1.0, 1.0, 1.0, x1, y1,
		 1.0, -1.0, 1.0, 0.0, x1, y0
		 ];
		//console.log(x0 +"," + y0 + " | " + x1 + "," + y1);

	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_QuadWarpEffect, this.gl.STATIC_DRAW);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, new Float32Array(vertsq), this.gl.STATIC_DRAW);
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);
}

graphicsObject.prototype.initStaticArraysForRendering = function() {
	//Level Floor Triangles
	this.lt_vertexSizeInFloats = 7;
	this.lt_vertexSizeInBytes = this.lt_vertexSizeInFloats * Float32Array.BYTES_PER_ELEMENT;
	this.lt_vertices = new ArrayBuffer(this.max_num_drawRequestsLevelTriangle * 3 * this.lt_vertexSizeInBytes);
	//Views into Buffer
	this.lt_viewPosition = new Float32Array(this.lt_vertices);
	this.lt_viewColour = new Float32Array(this.lt_vertices); 
	//Offset for placement
	this.lt_offset_Position = 0;
	this.lt_offset_Colour = 3;

	//Debug Level Triangles
	this.dtw_vertexSizeInFloats = 7;
	this.dtw_vertexSizeInBytes = this.dtw_vertexSizeInFloats * Float32Array.BYTES_PER_ELEMENT;
	this.dtw_vertices = new ArrayBuffer(this.max_num_drawRequestsDebugTriWorld * 3 * this.dtw_vertexSizeInBytes);
	//Views into Buffer
	this.dtw_viewPosition = new Float32Array(this.dtw_vertices);
	this.dtw_viewColour = new Float32Array(this.dtw_vertices); 
	//Offset for placement
	this.dtw_offset_Position = 0;
	this.dtw_offset_Colour = 3;

	//Echo Triangles
	this.et_vertexSizeInFloats = 3;
	this.et_vertexSizeInBytes = this.et_vertexSizeInFloats * Float32Array.BYTES_PER_ELEMENT;
	this.et_vertices = new ArrayBuffer(this.max_num_drawRequestsEchoTwoTriangles * 2 * 3 * this.et_vertexSizeInBytes);
	//Views into Buffer
	this.et_viewPosition = new Float32Array(this.et_vertices);
	this.et_viewIntensity = new Float32Array(this.et_vertices); 
	//Offset for placement
	this.et_offset_Position = 0;
	this.et_offset_Intensity = 2;

	//Shock Wave
	this.sw_vertexSizeInFloats = 5;
	this.sw_vertexSizeInBytes = this.sw_vertexSizeInFloats * Float32Array.BYTES_PER_ELEMENT;
	this.sw_vertices = new ArrayBuffer(this.sw_max_number * 4 * this.sw_vertexSizeInBytes);
	this.sw_view_Pos = new Float32Array(this.sw_vertices);
	this.sw_view_Tex = new Float32Array(this.sw_vertices);
	this.sw_view_Int = new Float32Array(this.sw_vertices);
	this.sw_offset_Pos = 0;
	this.sw_offset_Tex = 2;
	this.sw_offset_Int = 4;
	this.sw_indices = new Uint16Array(6 * this.sw_max_number);
	//This never changes so we can fill this with data already 
	var i_count;
	var v_count;
	for(var s = 0; s < this.sw_max_number; s++) {
		i_count = s * 6;
		v_count = s * 4;
		//0,1,2,2,1,3
		this.sw_indices[i_count + 0] = v_count + 0;
		this.sw_indices[i_count + 1] = v_count + 1;
		this.sw_indices[i_count + 2] = v_count + 2;
		this.sw_indices[i_count + 3] = v_count + 2;
		this.sw_indices[i_count + 4] = v_count + 1;
		this.sw_indices[i_count + 5] = v_count + 3;
	}	
	//Fill up Index Buffer
	this.gl.bindBuffer(this.gl.ELEMENT_ARRAY_BUFFER, this.indexBuffer_ShockWave);
	this.gl.bufferData(this.gl.ELEMENT_ARRAY_BUFFER, this.sw_indices, this.gl.STATIC_DRAW);
	//Clean up
	this.gl.bindBuffer(this.gl.ELEMENT_ARRAY_BUFFER, null); 
}

//*******************************************************************************************
// 2). INIT_FUNCTIONS (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 3). UPDATE_LOOP (START)
//*******************************************************************************************
graphicsObject.prototype.update = function(){
	this.pp_time += frameTimer.seconds * this.pp_time_speedscalar;
	if(this.pp_time > this.pp_time_max)
		this.pp_time -= this.pp_time_max;
	this.pp_time_speedscalar = 0.1;

	this.updateShockWaveSystem();
}

graphicsObject.prototype.updateShockWaveSystem = function() {
	if(this.sw_num_active === 0) {
		return;
	}

	this.w_count = 0;
	for(var s = 0; s < this.sw_max_number; s++) {
		if(this.sw_active[s] === 1) {
			this.w_count++;
			this.sw_count[s] += frameTimer.seconds;

			if(this.sw_count[s] > this.sw_duration[s]){
				this.sw_active[s] = -1;
				this.sw_num_active--;
				this.w_count--;
			}
			else {
				this.w_frac = this.sw_count[s] / this.sw_duration[s];
				this.sw_s[s] = this.sw_min[s] + (this.w_frac * (this.sw_max[s] - this.sw_min[s]));
				this.w_frac = 1.0 - this.w_frac;
				this.sw_i[s] = this.w_frac * this.sw_intensity[s];
			}

			if(this.w_count === this.sw_num_active) {
				s = this.sw_max_number; //Early loop drop out
			}
		}
	}
}

graphicsObject.prototype.updateShockWaveBuffer = function() {
	if(this.sw_num_active === 0) {
		return;
	}

	this.vCount = 0;
	for(var i = 0; i < this.sw_max_number; i++) { 
		if(this.sw_active[i] === 1) {	
			for(var idx = 0; idx < 4; idx++) { 					
				this.fOffset = this.sw_vertexSizeInFloats * ((4 * this.vCount) + idx);								

				this.sx = this.sw_x[i];
				this.sy = this.sw_y[i];

				this.halfs = 0.5 * this.sw_s[i];

				if(isNaN(this.halfs)) {
					console.log("Oh no Halfy");
				}

				//Position
				switch(idx) { 
					case 0:
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 0] = this.sx - this.halfs;
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 1] = this.sy + this.halfs;
					break;
					case 1:
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 0] = this.sx + this.halfs;
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 1] = this.sy + this.halfs;
					break;
					case 2:
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 0] = this.sx - this.halfs;
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 1] = this.sy - this.halfs;
					break;
					case 3:
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 0] = this.sx + this.halfs;
						this.sw_view_Pos[this.fOffset + this.sw_offset_Pos + 1] = this.sy - this.halfs;
					break;			
				}
				
				//TexCoord
				switch(idx) { 
					case 0:
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 0] =  0.0;
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 1] =  0.0;
					break;
					case 1:
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 0] =  1.0;
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 1] =  0.0;
					break;
					case 2:
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 0] =  0.0;
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 1] =  1.0;
					break;
					case 3:
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 0] =  1.0;
						this.sw_view_Tex[this.fOffset + this.sw_offset_Tex + 1] =  1.0;
					break;			
				}
				
				//Rotation
				this.sw_view_Int[this.fOffset + this.sw_offset_Int] =  this.sw_i[i];

			}

			this.vCount++;
			if(this.vCount === this.sw_num_active) {
				i = this.sw_max_number;
			}
		}
	}

	//Fill up Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_ShockWave);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, this.sw_vertices, this.gl.DYNAMIC_DRAW);
	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);
}
//*******************************************************************************************
// 3). UPDATE_LOOP (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 4). RENDER_LOOP (START)
//*******************************************************************************************
graphicsObject.prototype.prepareRenderPipelineForFrame = function() {
	this.num_drawRequests_LevelTriangle = 0;
	this.drawRequests_LevelTriangle = [];

	//Echo System - no need for sorting for texture or depth so we can just write the data 
	//for these straight into the array that gets uploaded to the buffers
	this.num_drawRequests_EchoTwoTriangles = 0;

	//Debug System
	this.num_drawRequests_DebugTriWorld = 0;
	this.drawRequests_DebugTriWorld = [];
}

graphicsObject.prototype.render = function(){
	this.calc_CameraMatrices();
	this.render_LevelGeometry(); //ONTO BASE
	this.gl.disable(this.gl.DEPTH_TEST);
	this.render_WarpMap();  //ONTO WARP 
	//return;
	this.render_EchoMap(); //ONTO ECHO
	this.gl.enable(this.gl.DEPTH_TEST);

	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_Quad);
	this.render_DrawLevelUnderEchoMap(); //ONTO LEVEL
	this.render_Debug(); //temp (walls to be moved to the above)
	
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_Quad);
	this.render_BlendLastLevelFrameWithNew(); //ONTO ALT
	//DrawOtherEntities()
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_QuadWarpEffect);
	this.render_WarpViewSection(); //ONTO OFF
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_Quad);
	this.render_PostProcess(); //ONTO BACKBUFFER
	//if(debug) {
	//	this.render_Debug(); //ONTO BACKBUFFER
	//}
	//Shift Base Index Update
	if(this.alt_current_frame == 0) {
		this.alt_current_frame = 1;
	}
	else {
		this.alt_current_frame = 0;
	}

	//Store camera position as last camera position
	this.camera_last_x = this.camera_x;
	this.camera_last_y = this.camera_y;
}

graphicsObject.prototype.calc_CameraMatrices = function() {
	//Create the Camera Matrices used for level geometry
	//----------------------------------------------------------------------------------------------------------------------------
	//Ortho graphics, changes each frame hence update in the loop
	//CameraMatrix = Ortho * RotateZ * Translate 
	//The Matrix Multiplication is counter intuative order :)
	//Ortho Projection
	this.o_left = -this.r_halfwidth * this.camera_one_over_zoom;
	this.o_right = this.r_halfwidth * this.camera_one_over_zoom;
	this.o_top = this.r_halfheight * this.camera_one_over_zoom;
	this.o_bottom = -this.r_halfheight * this.camera_one_over_zoom;
	this.cameraMatrix_Ortho_Level = mat4.ortho(this.o_left, this.o_right, this.o_bottom, this.o_top, 0.0, 1.0);
	//Rotation around Z
	this.o_rotation = this.deg2rads * this.camera_rotation;
	this.cameraMatrix_Ortho_Level = mat4.rotateZ(this.cameraMatrix_Ortho_Level, this.o_rotation);
	//Translation
	this.o_translate[0] = -this.camera_x;
	this.o_translate[1] = -this.camera_y;
	this.o_translate[2] = 0.0;
	this.cameraMatrix_Ortho_Level = mat4.translate(this.cameraMatrix_Ortho_Level, vec3.create(this.o_translate));
}

graphicsObject.prototype.render_LevelGeometry = function() {
	if(this.num_drawRequests_LevelTriangle == 0) {
		return;
	}
	//Sort Requests by Depth
	this.drawRequests_LevelTriangle.sort(function(a,b) { return a.depth < b.depth ? 1 : a.depth > b.depth ? -1: 0; });

	var offset;
	for(var i = 0; i < this.num_drawRequests_LevelTriangle; i++) {
		for(var v = 0; v < 3; v++) {
			offset = ((i * 3) + v) * this.lt_vertexSizeInFloats;
			switch(v) {
				case 0:
				this.lt_viewPosition[offset + this.lt_offset_Position + 0] = this.drawRequests_LevelTriangle[i].v0_x;
				this.lt_viewPosition[offset + this.lt_offset_Position + 1] = this.drawRequests_LevelTriangle[i].v0_y;
				break;
				case 1:
				this.lt_viewPosition[offset + this.lt_offset_Position + 0] = this.drawRequests_LevelTriangle[i].v1_x;
				this.lt_viewPosition[offset + this.lt_offset_Position + 1] = this.drawRequests_LevelTriangle[i].v1_y;
				break;
				case 2:
				this.lt_viewPosition[offset + this.lt_offset_Position + 0] = this.drawRequests_LevelTriangle[i].v2_x;
				this.lt_viewPosition[offset + this.lt_offset_Position + 1] = this.drawRequests_LevelTriangle[i].v2_y;
				break;
			}
				this.lt_viewPosition[offset + this.lt_offset_Position + 2] = this.drawRequests_LevelTriangle[i].depth;
				this.lt_viewColour[offset + this.lt_offset_Colour + 0] = this.drawRequests_LevelTriangle[i].r;	
				this.lt_viewColour[offset + this.lt_offset_Colour + 1] = this.drawRequests_LevelTriangle[i].g;
				this.lt_viewColour[offset + this.lt_offset_Colour + 2] = this.drawRequests_LevelTriangle[i].b;
				this.lt_viewColour[offset + this.lt_offset_Colour + 3] = this.drawRequests_LevelTriangle[i].a;
		}
	}

	//Fill up Vertex Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_LevelTriangles);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, this.lt_vertices, this.gl.DYNAMIC_DRAW);
	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);

	//Bind BASE Frame Buffer
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_BASE);
	this.gl.viewport(0, 0, this.r_width, this.r_height); 
	this.clearColour = [0.0, 0.0, 0.0, 1.0];
	this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);
	//this.clearColour = [0.0, 0.0, 0.0, 1.0];
	//this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);

	this.gl.useProgram(this.shaderProg_LevelGeometry); 
	//Update camera matrix in shader (Camera Matrix set in step -1 above as used in shockwave)
	this.gl.uniformMatrix4fv(this.shaderProg_LevelGeometry.uniform_uCameraMatrix, false, this.cameraMatrix_Ortho_Level); 
	//Bind Vertex Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_LevelTriangles); 
	//Set up shader attributes
	this.gl.vertexAttribPointer(this.shaderProg_LevelGeometry.attribute_aPosition, 3, this.gl.FLOAT, false, this.lt_vertexSizeInBytes, this.lt_offset_Position * Float32Array.BYTES_PER_ELEMENT);
	this.gl.vertexAttribPointer(this.shaderProg_LevelGeometry.attribute_aColour, 4, this.gl.FLOAT, false, this.lt_vertexSizeInBytes, this.lt_offset_Colour * Float32Array.BYTES_PER_ELEMENT);	
	//Enable attributes
	this.gl.enableVertexAttribArray(this.shaderProg_LevelGeometry.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_LevelGeometry.attribute_aColour);	

	this.gl.drawArrays(this.gl.TRIANGLES, 0, 3 * this.num_drawRequests_LevelTriangle);

	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);

}

graphicsObject.prototype.render_WarpMap = function() {
	this.updateShockWaveBuffer();

	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	//this.gl.viewport(0, 0, this.v_width, this.v_height);

	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_WARP);
	this.gl.viewport(0, 0, this.w_width, this.w_height);
	
	this.clearColour = [0.0, 0.5, 0.5, 1.0];
	this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT);
	this.gl.useProgram(this.shaderProg_ShockWave);
	//Update camera matrix
	this.gl.uniformMatrix4fv(this.shaderProg_ShockWave.uniform_CameraMatrix, false, this.cameraMatrix_Ortho_Level); 
	//Bind Vertex Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_ShockWave); 
	//Set up shader attributes
	this.gl.vertexAttribPointer(this.shaderProg_ShockWave.attribute_Position, 2, this.gl.FLOAT, false, this.sw_vertexSizeInBytes, this.sw_offset_Pos * Float32Array.BYTES_PER_ELEMENT);
	this.gl.vertexAttribPointer(this.shaderProg_ShockWave.attribute_TexCoord, 2, this.gl.FLOAT, false, this.sw_vertexSizeInBytes, this.sw_offset_Tex * Float32Array.BYTES_PER_ELEMENT);
	this.gl.vertexAttribPointer(this.shaderProg_ShockWave.attribute_Intensity, 1, this.gl.FLOAT, false, this.sw_vertexSizeInBytes, this.sw_offset_Int * Float32Array.BYTES_PER_ELEMENT);
	//Enable attributes
	this.gl.enableVertexAttribArray(this.shaderProg_ShockWave.attribute_Position);
	this.gl.enableVertexAttribArray(this.shaderProg_ShockWave.attribute_TexCoord);
	this.gl.enableVertexAttribArray(this.shaderProg_ShockWave.attribute_Intensity);
	//Bind Index Buffer
	this.gl.bindBuffer(this.gl.ELEMENT_ARRAY_BUFFER, this.indexBuffer_ShockWave);

	this.gl.activeTexture(this.gl.TEXTURE0);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.shockWaveDistortTexture);
	this.gl.uniform1i(this.shaderProg_ShockWave.uniform_Sampler, 0);
	this.gl.drawElements(this.gl.TRIANGLES, this.sw_num_active * 6, this.gl.UNSIGNED_SHORT, 0); 

	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);
	this.gl.bindBuffer(this.gl.ELEMENT_ARRAY_BUFFER, null);
	this.gl.enable(this.gl.DEPTH_TEST);
}

graphicsObject.prototype.render_EchoMap = function() {
	//Bind & Clear Echo Frame Buffer
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_ECHO);
	this.gl.viewport(0, 0, this.e_width, this.e_height);
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	//this.gl.viewport(0, 0, this.r_width, this.r_height); 
	this.clearColour = [0.0, 0.0, 0.0, 1.0];
	this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);

	//Fill up Vertex Buffer with our echo triangle data
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_EchoTrianglesAndIntensity);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, this.et_vertices, this.gl.DYNAMIC_DRAW);

	this.gl.useProgram(this.shaderProg_Echo); 
	//Update camera matrix in shader (Camera Matrix set in step -1 above as used in shockwave)
	this.gl.uniformMatrix4fv(this.shaderProg_Echo.uniform_uCameraMatrix, false, this.cameraMatrix_Ortho_Level); 
	//Update the colour uniform for all the shockwaves
	this.gl.uniform4f(this.shaderProg_Echo.uniform_uColour, false, this.echo_uniformColour[0], this.echo_uniformColour[1], this.echo_uniformColour[2], this.echo_uniformColour[3]); 

	//Set up shader attributes
	this.gl.vertexAttribPointer(this.shaderProg_Echo.attribute_aPosition, 2, this.gl.FLOAT, false, this.et_vertexSizeInBytes, this.et_offset_Position * Float32Array.BYTES_PER_ELEMENT);
	this.gl.vertexAttribPointer(this.shaderProg_Echo.attribute_aIntensity, 1, this.gl.FLOAT, false, this.et_vertexSizeInBytes, this.et_offset_Intensity * Float32Array.BYTES_PER_ELEMENT);	
	//Enable attributes
	this.gl.enableVertexAttribArray(this.shaderProg_Echo.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_Echo.attribute_aIntensity);	

	this.gl.drawArrays(this.gl.TRIANGLES, 0, 6 * this.num_drawRequests_EchoTwoTriangles);

	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);
}

graphicsObject.prototype.render_DrawLevelUnderEchoMap = function() {
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_LEVEL);
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	this.gl.viewport(0, 0, this.r_width, this.r_height);
	
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);

	this.gl.useProgram(this.shaderProg_LevelUnderEchoMap);

	//Attribute set
	this.gl.vertexAttribPointer(this.shaderProg_LevelUnderEchoMap.attribute_aPosition, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 0);
	this.gl.vertexAttribPointer(this.shaderProg_LevelUnderEchoMap.attribute_aTexCoord, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 8);
	//Attribute Enable
	this.gl.enableVertexAttribArray(this.shaderProg_LevelUnderEchoMap.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_LevelUnderEchoMap.attribute_aTexCoord);
	//Texture, sampler, draw
	this.gl.activeTexture(this.gl.TEXTURE0);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_BASE);
	this.gl.uniform1i(this.shaderProg_LevelUnderEchoMap.uniform_SamplerLevel, 0);
	this.gl.activeTexture(this.gl.TEXTURE1);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_ECHO);	
	this.gl.uniform1i(this.shaderProg_LevelUnderEchoMap.uniform_SamplerEcho, 1);
	this.gl.drawArrays(this.gl.TRIANGLES, 0, 6);
}

graphicsObject.prototype.render_BlendLastLevelFrameWithNew = function() {
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_ALT[this.alt_current_frame]);
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	var alt = 0;
	if(this.alt_current_frame == 0) {
		alt = 1;
	}
	this.gl.viewport(0, 0, this.r_width, this.r_height);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);

	this.gl.useProgram(this.shaderProg_BlendLevelFrames);

	this.shift_x = ((this.camera_x - this.camera_last_x) * this.camera_zoom) / this.r_width;
	this.shift_y = ((this.camera_y - this.camera_last_y) * this.camera_zoom) / this.r_height;

	//Uniform shift set
	this.gl.uniform2f(this.shaderProg_BlendLevelFrames.uniform_Shift, this.shift_x, this.shift_y);

	//Attribute set
	this.gl.vertexAttribPointer(this.shaderProg_BlendLevelFrames.attribute_aPosition, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 0);
	this.gl.vertexAttribPointer(this.shaderProg_BlendLevelFrames.attribute_aTexCoord, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 8);
	//Attribute Enable
	this.gl.enableVertexAttribArray(this.shaderProg_BlendLevelFrames.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_BlendLevelFrames.attribute_aTexCoord);
	//Texture, sampler, draw
	this.gl.activeTexture(this.gl.TEXTURE0);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_LEVEL);
	this.gl.uniform1i(this.shaderProg_BlendLevelFrames.uniform_SamplerNew, 0);
	this.gl.activeTexture(this.gl.TEXTURE1);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_ALT[alt]);	
	this.gl.uniform1i(this.shaderProg_BlendLevelFrames.uniform_SamplerOld, 1);
	this.gl.drawArrays(this.gl.TRIANGLES, 0, 6);
}

graphicsObject.prototype.render_WarpViewSection = function() {
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_OFFS);
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null);
	//this.gl.viewport(0.25 * this.v_width, 0.25 * this.v_height, 0.5 * this.v_width, 0.5 * this.v_height);
	this.gl.viewport(0, 0, this.v_width, this.v_height);

	//this.clearColour = [0.0, 0.0, 1.0, 1.0];
	//this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);
	//this.clearColour = [0.0, 0.0, 0.0, 1.0];
	//this.gl.clearColor(this.clearColour[0], this.clearColour[1], this.clearColour[2], this.clearColour[3]);

	this.gl.useProgram(this.shaderProg_WarpEffect);

	//Update Warp Factor
	this.gl.uniform1f(this.shaderProg_WarpEffect.uniform_WarpFactor, this.warpFactor);

	//Attribute set
	this.gl.vertexAttribPointer(this.shaderProg_WarpEffect.attribute_aPosition, 2, this.gl.FLOAT, false, 6 * Float32Array.BYTES_PER_ELEMENT, 0);
	this.gl.vertexAttribPointer(this.shaderProg_WarpEffect.attribute_aTexCoord_Warp, 2, this.gl.FLOAT, false, 6 * Float32Array.BYTES_PER_ELEMENT, 8);
	this.gl.vertexAttribPointer(this.shaderProg_WarpEffect.attribute_aTexCoord_View, 2, this.gl.FLOAT, false, 6 * Float32Array.BYTES_PER_ELEMENT, 16);
	//Attribute Enable
	this.gl.enableVertexAttribArray(this.shaderProg_WarpEffect.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_WarpEffect.attribute_aTexCoord_Warp);
	this.gl.enableVertexAttribArray(this.shaderProg_WarpEffect.attribute_aTexCoord_View);

	//Texture, sampler, draw
	this.gl.activeTexture(this.gl.TEXTURE0);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_ALT[this.alt_current_frame]);
	this.gl.uniform1i(this.shaderProg_WarpEffect.uniform_SamplerLevel, 0);
	this.gl.activeTexture(this.gl.TEXTURE1);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_WARP);	
	this.gl.uniform1i(this.shaderProg_WarpEffect.uniform_SamplerWarp, 1);
	this.gl.drawArrays(this.gl.TRIANGLES, 0, 6);
}

graphicsObject.prototype.render_PostProcess = function() {
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null); //Onto the BackBuffer
	this.gl.viewport(0, 0, this.v_width, this.v_height);
	this.gl.clear(this.gl.COLOR_BUFFER_BIT | this.gl.DEPTH_BUFFER_BIT);

	this.gl.useProgram(this.shaderProg_PostProcess);

	this.gl.uniform1f(this.shaderProg_PostProcess.uniform_ParamTime, this.pp_time);
	this.gl.uniform1f(this.shaderProg_PostProcess.uniform_ParamBlur, this.blur);

	//Attribute set
	this.gl.vertexAttribPointer(this.shaderProg_PostProcess.attribute_aPosition, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 0);
	this.gl.vertexAttribPointer(this.shaderProg_PostProcess.attribute_aTexCoord, 2, this.gl.FLOAT, false, 4 * Float32Array.BYTES_PER_ELEMENT, 8);
	//Attribute Enable
	this.gl.enableVertexAttribArray(this.shaderProg_PostProcess.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_PostProcess.attribute_aTexCoord);
	//Texture, sampler, draw
	this.gl.activeTexture(this.gl.TEXTURE0);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.texture_OFFS);
	this.gl.uniform1i(this.shaderProg_PostProcess.uniform_SamplerGame, 0);

	this.gl.activeTexture(this.gl.TEXTURE1);
	this.gl.bindTexture(this.gl.TEXTURE_2D, this.noisetexture);
	this.gl.uniform1i(this.shaderProg_PostProcess.uniform_SamplerNoise, 1);

	this.gl.drawArrays(this.gl.TRIANGLES, 0, 6);
}

graphicsObject.prototype.render_Debug = function() {
	//this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, null); //Onto the BackBuffer (not needed already set, currently...)
	this.gl.bindFramebuffer(this.gl.FRAMEBUFFER, this.frameBuffer_LEVEL);
	this.gl.viewport(0, 0, this.r_width, this.r_height);
	this.gl.clear(this.gl.DEPTH_BUFFER_BIT);
	//Triangles in world space

	this.gl.useProgram(this.shaderProg_DebugTriangles_World);

	if(this.num_drawRequests_DebugTriWorld == 0) {
		return;
	}
	//Sort Requests by Depth
	this.drawRequests_DebugTriWorld.sort(function(a,b) { return a.depth < b.depth ? 1 : a.depth > b.depth ? -1: 0; });

	var offset;
	for(var i = 0; i < this.num_drawRequests_DebugTriWorld; i++) {
		for(var v = 0; v < 3; v++) {
			offset = ((i * 3) + v) * this.dtw_vertexSizeInFloats;
			switch(v) {
				case 0:
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 0] = this.drawRequests_DebugTriWorld[i].v0_x;
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 1] = this.drawRequests_DebugTriWorld[i].v0_y;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 0] = this.drawRequests_DebugTriWorld[i].r0;	
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 1] = this.drawRequests_DebugTriWorld[i].g0;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 2] = this.drawRequests_DebugTriWorld[i].b0;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 3] = this.drawRequests_DebugTriWorld[i].a0;
				break;
				case 1:
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 0] = this.drawRequests_DebugTriWorld[i].v1_x;
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 1] = this.drawRequests_DebugTriWorld[i].v1_y;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 0] = this.drawRequests_DebugTriWorld[i].r1;	
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 1] = this.drawRequests_DebugTriWorld[i].g1;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 2] = this.drawRequests_DebugTriWorld[i].b1;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 3] = this.drawRequests_DebugTriWorld[i].a1;
				break;
				case 2:
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 0] = this.drawRequests_DebugTriWorld[i].v2_x;
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 1] = this.drawRequests_DebugTriWorld[i].v2_y;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 0] = this.drawRequests_DebugTriWorld[i].r2;	
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 1] = this.drawRequests_DebugTriWorld[i].g2;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 2] = this.drawRequests_DebugTriWorld[i].b2;
				this.dtw_viewColour[offset + this.dtw_offset_Colour + 3] = this.drawRequests_DebugTriWorld[i].a2;
				break;
			}
				this.dtw_viewPosition[offset + this.dtw_offset_Position + 2] = this.drawRequests_DebugTriWorld[i].depth;
		}
	}

	//Fill up Vertex Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_DebugTriWorld);
	this.gl.bufferData(this.gl.ARRAY_BUFFER, this.dtw_vertices, this.gl.DYNAMIC_DRAW);
	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);

	//Update camera matrix in shader (Camera Matrix set in step -1 above as used in shockwave)
	this.gl.uniformMatrix4fv(this.shaderProg_DebugTriangles_World.uniform_uCameraMatrix, false, this.cameraMatrix_Ortho_Level); 
	//Bind Vertex Buffer
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.vertexBuffer_DebugTriWorld); 
	//Set up shader attributes
	this.gl.vertexAttribPointer(this.shaderProg_DebugTriangles_World.attribute_aPosition, 3, this.gl.FLOAT, false, this.dtw_vertexSizeInBytes, this.dtw_offset_Position * Float32Array.BYTES_PER_ELEMENT);
	this.gl.vertexAttribPointer(this.shaderProg_DebugTriangles_World.attribute_aColour, 4, this.gl.FLOAT, false, this.dtw_vertexSizeInBytes, this.dtw_offset_Colour * Float32Array.BYTES_PER_ELEMENT);	
	//Enable attributes
	this.gl.enableVertexAttribArray(this.shaderProg_DebugTriangles_World.attribute_aPosition);
	this.gl.enableVertexAttribArray(this.shaderProg_DebugTriangles_World.attribute_aColour);	

	this.gl.drawArrays(this.gl.TRIANGLES, 0, 3 * this.num_drawRequests_DebugTriWorld);

	//Clean up
	this.gl.bindBuffer(this.gl.ARRAY_BUFFER, null);
}

//*******************************************************************************************
// 4). RENDER_LOOP (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::

//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
// 5). RENDER_FUNCTIONS (START)
//*******************************************************************************************
graphicsObject.prototype.requestDraw_LevelTriangle = function(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col){
	if(this.num_drawRequests_LevelTriangle < this.max_num_drawRequestsLevelTriangle) {
		this.drawRequests_LevelTriangle[this.num_drawRequests_LevelTriangle] = new drawLevelTriangleRequest(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, col);
		this.num_drawRequests_LevelTriangle++;
	}
	else {
		console.log("WARNING...MAXING OUT NUMBER OF LEVEL FLOOR TRIANGLE DRAW REQUESTS...TRIANGLES SKIPPED");
	}
}

graphicsObject.prototype.requestDraw_LevelCircle = function(pos, radius, num, depth, col) {
	var angle0;
	var sin0;
	var cos0;
	var angle1;
	var sin1;
	var cos1;
	var adelta = Math.PI * (2.0 / (1.0 * num));
	for(var v = 0; v < num; v++) {
		var n = v + 1;
		if(n >= num)
		n -= num;
		angle0 = adelta * v;
		angle1 = adelta * n;
		sin0 = Math.sin(angle0);
		cos0 = Math.cos(angle0);
		sin1 = Math.sin(angle1);
		cos1 = Math.cos(angle1);

		this.requestDraw_LevelTriangle(pos.x, pos.y, pos.x + (sin0 * radius), pos.y + (cos0 * radius),  
		   pos.x + (sin1 * radius), pos.y + (cos1 * radius), 
		   depth, col);
	}
}

graphicsObject.prototype.requestDraw_DebugCircleWorld = function (pos, radius, num, density) {
	var angle0;
	var sin0;
	var cos0;
	var angle1;
	var sin1;
	var cos1;
	var adelta = Math.PI * (2.0 / (1.0 * num));
	for(var v = 0; v < num; v++) {
		var n = v + 1;
		if(n >= num)
		n -= num;
		angle0 = adelta * v;
		angle1 = adelta * n;
		sin0 = Math.sin(angle0);
		cos0 = Math.cos(angle0);
		sin1 = Math.sin(angle1);
		cos1 = Math.cos(angle1);

		this.requestDraw_EchoFloorOneTri(pos.x, pos.y, density, pos.x + (sin0 * radius), pos.y + (cos0 * radius),  
		   density, pos.x + (sin1 * radius), pos.y + (cos1 * radius), density); 		   
	}
}

graphicsObject.prototype.requestDraw_EchoFloorOneTri = function(x0, y0, d0, x1, y1, d1, x2, y2, d2) {
	//Hack, draw it twice over
	this.requestDraw_EchoFloorTwoTris(x0, y0, d0 / 2, x1, y1, d1 / 2, x2, y2, d2 / 2, x0, y0, d0 / 2, x1, y1, d1 / 2, x2, y2, d2 / 2) ;
}

graphicsObject.prototype.requestDraw_EchoFloorTwoTris = function(x0, y0, d0, x1, y1, d1, x2, y2, d2, x3, y3, d3, x4, y4, d4, x5, y5, d5) {
	if(this.num_drawRequests_EchoTwoTriangles < this.max_num_drawRequestsEchoTwoTriangles) {
		var offset_0 = 2 * 3 * this.num_drawRequests_EchoTwoTriangles;
		var offset_1;
		for(var v = 0; v < 6; v++) {
			offset_1 = (offset_0 + v) * this.et_vertexSizeInFloats;
			switch(v) {
				case 0:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x0;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y0;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d0;
				break;
				case 1:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x1;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y1;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d1;
				break;
				case 2:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x2;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y2;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d2;
				break;
				case 3:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x3;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y3;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d3;
				break;
				case 4:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x4;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y4;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d4;
				break;
				case 5:
					this.et_viewPosition[offset_1 + this.et_offset_Position + 0] = x5;
					this.et_viewPosition[offset_1 + this.et_offset_Position + 1] = y5;
					this.et_viewIntensity[offset_1 + this.et_offset_Intensity + 0] = d5;
				break;
			}
		}
		this.num_drawRequests_EchoTwoTriangles++;	
	}
	else {
		console.log("WARNING...MAXING OUT NUMBER OF ECHO TRIANGLE DRAW REQUESTS...TRIANGLES SKIPPED");
	}
}

graphicsObject.prototype.requestDraw_DebugTriWorld = function(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, c0_a, c0_r, c0_g, c0_b, c1_a, c1_r, c1_g, c1_b, c2_a, c2_r, c2_g, c2_b){
	if(this.num_drawRequests_DebugTriWorld < this.max_num_drawRequestsDebugTriWorld) {
		this.drawRequests_DebugTriWorld[this.num_drawRequests_DebugTriWorld] = new drawDebugTriWorldRequest(v0_x, v0_y, v1_x, v1_y, v2_x, v2_y, depth, c0_a, c0_r, c0_g, c0_b, c1_a, c1_r, c1_g, c1_b, c2_a, c2_r, c2_g, c2_b);
		this.num_drawRequests_DebugTriWorld++;
	}
	else {
		console.log("WARNING...MAXING OUT NUMBER OF DEBUG WORLD TRIANGLE DRAW REQUESTS...TRIANGLES SKIPPED");
	}
}
//*******************************************************************************************
// 5). RENDER_FUNCTIONS (END)
//:::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::::
