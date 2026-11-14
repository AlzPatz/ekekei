// EkEkEi P0 reference harness (ticket P0b).
// Drives the original game (legacy/altplayground.xyz) in headless Firefox through puppeteer-core with a virtual
// 60 Hz clock and scripted input, and writes frames, render-target dumps, a per-frame trace and logic dumps.
//
// usage: node harness.js --site <legacy/altplayground.xyz> --out <dir> [--variants a,b,c,c-nonoise] [--static 1]
// env:   PUPPETEER_CORE  path to a puppeteer-core module (default: the copy in the yappy harness scratch folder)
//        FIREFOX         firefox binary (default /usr/bin/firefox)
//
// Variants: a = as shipped; b = noise off (a black 1x1 bound in place of graphics.noisetexture);
//           c = Q1 attribute bug fixed at runtime (attribute_aTexCoord set to its real location);
//           c-nonoise = c with noise off.
// Clock: requestAnimationFrame is captured and stepped by hand; Date.now advances 1000/60 ms per step and
//        frameTimer.seconds is forced to exactly 1/60 (the port's fixed step) after the original update runs.
// No Math.random is live in the game (ek_core.js:382-415 is commented out); nothing here seeds it.
'use strict';
const fs = require('fs');
const path = require('path');
const http = require('http');
const zlib = require('zlib');

const args = {};
for (let i = 2; i < process.argv.length; i += 2) args[process.argv[i].replace(/^--/, '')] = process.argv[i + 1];
const SITE = path.resolve(args.site);
const OUT = path.resolve(args.out);
const VARIANTS = (args.variants || 'a,b,c,c-nonoise').split(',');
const DO_STATIC = args.static !== '0';
const ROUTES = JSON.parse(fs.readFileSync(path.join(__dirname, 'routes.json'), 'utf8'));
const puppeteer = require(process.env.PUPPETEER_CORE ||
  '/home/alex/.local/share/smith/scratch/c-20261107-215442-f585bf/tool/node_modules/puppeteer-core');
const KEYS = { W: 87, A: 65, S: 83, D: 68 };

// ---------- PNG (deterministic: filter 0, zlib level 9) ----------
const CRC_TABLE = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
function crc32(buf) { let c = 0xFFFFFFFF; for (let i = 0; i < buf.length; i++) c = CRC_TABLE[(c ^ buf[i]) & 0xFF] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; }
function chunk(type, data) { const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type, 'ascii'), data]); const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]); }
// rgba: bottom-up rows as read by gl.readPixels. Written top-down (PNG row 0 = GL's top row). channels 3 or 4.
function writePng(file, w, h, rgba, channels) {
  const stride = w * channels; const raw = Buffer.alloc((stride + 1) * h);
  for (let y = 0; y < h; y++) { const src = (h - 1 - y) * w * 4; const dst = y * (stride + 1); raw[dst] = 0;
    for (let x = 0; x < w; x++) for (let c = 0; c < channels; c++) raw[dst + 1 + x * channels + c] = rgba[src + x * 4 + c]; }
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = channels === 4 ? 6 : 2;
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr),
    chunk('IDAT', zlib.deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]));
}

// ---------- static file server for the original site ----------
const MIME = { '.html': 'text/html', '.js': 'application/javascript', '.css': 'text/css', '.png': 'image/png',
  '.json': 'application/json', '.ekl': 'application/json', '.frag': 'text/plain', '.vert': 'text/plain', '.fnt': 'text/plain', '.wav': 'audio/wav' };
function startServer() {
  return new Promise((resolve) => {
    const srv = http.createServer((req, res) => {
      const p = path.join(SITE, decodeURIComponent(req.url.split('?')[0]));
      if (!p.startsWith(SITE) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { res.writeHead(404); res.end(); return; }
      res.writeHead(200, { 'Content-Type': MIME[path.extname(p)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
      fs.createReadStream(p).pipe(res);
    });
    srv.listen(0, '127.0.0.1', () => resolve(srv));
  });
}

// ---------- in-page hooks ----------
const INJECT = () => {
  let vnow = 1600000000000; Date.now = () => vnow;
  let q = []; const raf = (cb) => { q.push(cb); return q.length; };
  window.requestAnimationFrame = raf; window.webkitRequestAnimationFrame = raf; window.mozRequestAnimationFrame = raf;
  window.__tick = 0;        // programLoop frames run
  window.__main = 0;        // ekCore.update calls (main frames run)
  window.__splash = 0;      // splashScreen.update calls
  window.__step = (n) => {
    for (let i = 0; i < n; i++) {
      vnow += 1000 / 60;
      if (window.frameTimer && !frameTimer.__w) {
        const o = frameTimer.update; frameTimer.update = function () { o.call(this); this.seconds = 1 / 60; }; frameTimer.__w = 1;
      }
      if (window.game && game.ekCore && !game.ekCore.__w) {
        const o = game.ekCore.update; game.ekCore.update = function () { window.__main++; return o.apply(this, arguments); }; game.ekCore.__w = 1;
      }
      if (window.game && game.screen_splash && !game.screen_splash.__w) {
        const o = game.screen_splash.update; game.screen_splash.update = function () { window.__splash++; return o.apply(this, arguments); }; game.screen_splash.__w = 1;
      }
      const cbs = q; q = []; let ran = false;
      for (const cb of cbs) { if (cb === window.programLoop) ran = true; cb(vnow); }
      if (ran) window.__tick++;
    }
  };
  window.__key = (code, down) => document.dispatchEvent(new KeyboardEvent(down ? 'keydown' : 'keyup', { keyCode: code, which: code, bubbles: true }));
  window.__mouse = (type) => { const r = document.getElementById('idCanvas').getBoundingClientRect();
    document.dispatchEvent(new MouseEvent(type, { clientX: r.left + 400, clientY: r.top + 400, button: 0, bubbles: true })); };
  // generic serialiser: typed arrays -> arrays, objects -> own data props (depth-limited), functions skipped
  window.__ser = function ser(v, d) {
    if (d === undefined) d = 0;
    if (v === null || v === undefined || typeof v === 'number' || typeof v === 'boolean' || typeof v === 'string') return v === undefined ? null : v;
    if (ArrayBuffer.isView(v)) return Array.from(v);
    if (d > 5) return '<depth>';
    if (Array.isArray(v)) return v.map((x) => ser(x, d + 1));
    if (typeof v === 'object') { const o = {}; for (const k of Object.keys(v)) { if (typeof v[k] === 'function') continue; o[k] = ser(v[k], d + 1); } return o; }
    return null;
  };
  window.__b64 = (u8) => { let s = ''; const C = 0x8000; for (let i = 0; i < u8.length; i += C) s += String.fromCharCode.apply(null, u8.subarray(i, i + C)); return btoa(s); };
};

// per-frame trace record (after the frame)
const TRACE = () => {
  const ek = game.ekCore, es = ek.echoSystem, rc = ek.rayCastDriver, g = graphics;
  const echoes = []; for (let e = 0; e < es.maxNumEchos; e++) if (es.echo_Active[e] !== -1) echoes.push({ i: e,
    pos: [es.echo_Pos_x[e], es.echo_Pos_y[e]], dist: es.echo_Distance[e], cur: es.echo_CurrentDistance[e],
    frac: es.echo_CurrentFraction[e], str: es.echo_CurrentStrength[e], str0: es.echo_Strength[e], thick: es.echo_Thickness[e] });
  const sw = []; for (let s = 0; s < g.sw_max_number; s++) if (g.sw_active[s] === 1) sw.push({ i: s, pos: [g.sw_x[s], g.sw_y[s]],
    size: g.sw_s[s], intensity: g.sw_i[s], age: g.sw_count[s] });
  return { f: window.__main - 1, tick: window.__tick, dt: frameTimer.seconds,
    player: [ek.player.pos.x, ek.player.pos.y], camera: [g.camera_x, g.camera_y], camera_last: [g.camera_last_x, g.camera_last_y],
    found: map.tree.numFoundPolys, numActiveEchos: es.numActiveEchos, echoes, num_wall_segments: es.num_wall_segments,
    num_lineOfSightTriangles: rc.num_lineOfSightTriangles, num_edgePolys: rc.num_edgePolys, num_stitchPoints: rc.num_stitchPoints,
    num_filtered_wall_segments: ek.num_filtered_wall_segments,
    req_level_tris: g.num_drawRequests_LevelTriangle, req_wall_tris: g.num_drawRequests_DebugTriWorld, req_echo_two_tris: g.num_drawRequests_EchoTwoTriangles,
    sw_num_active: g.sw_num_active, shockwaves: sw, pp_time: g.pp_time, alt_current_frame: g.alt_current_frame, ttimer: ek.ttimer === undefined ? null : ek.ttimer };
};

// logic dump at a shot frame (after the frame; request counters reset only at the next prepareRenderPipelineForFrame)
const DUMP = () => {
  const ek = game.ekCore, es = ek.echoSystem, rc = ek.rayCastDriver, g = graphics;
  const sl = (a, n) => Array.from(a.subarray(0, n));
  const nl = rc.num_lineOfSightTriangles, ne = rc.num_edgePolys, ns = es.num_wall_segments, nf = ek.num_filtered_wall_segments;
  const net = g.num_drawRequests_EchoTwoTriangles;
  const swView = new Float32Array(g.sw_vertices, 0, g.sw_num_active * 4 * g.sw_vertexSizeInFloats);
  return {
    f: window.__main - 1,
    lineOfSight: { num: nl, v0_x: sl(rc.lineOfSightTriangles_v0_x, nl), v0_y: sl(rc.lineOfSightTriangles_v0_y, nl),
      v1_x: sl(rc.lineOfSightTriangles_v1_x, nl), v1_y: sl(rc.lineOfSightTriangles_v1_y, nl),
      v2_x: sl(rc.lineOfSightTriangles_v2_x, nl), v2_y: sl(rc.lineOfSightTriangles_v2_y, nl) },
    edgePolys: { num: ne, skewed: rc.edgePolys_skewed, p0_x: sl(rc.edgePolys_p0_x, ne), p0_y: sl(rc.edgePolys_p0_y, ne), p1_x: sl(rc.edgePolys_p1_x, ne), p1_y: sl(rc.edgePolys_p1_y, ne),
      n0_x: sl(rc.edgePolys_n0_x, ne), n0_y: sl(rc.edgePolys_n0_y, ne), n1_x: sl(rc.edgePolys_n1_x, ne), n1_y: sl(rc.edgePolys_n1_y, ne),
      f_x: sl(rc.edgePolys_f_x, ne), f_y: sl(rc.edgePolys_f_y, ne), f0: sl(rc.edgePolys_f0, ne), f1: sl(rc.edgePolys_f1, ne),
      pIndex: sl(rc.edgePolys_pIndex, ne), vIndex: sl(rc.edgePolys_vIndex, ne) },
    echoWallSegments: { num: ns, pIndex: sl(es.seg_pIndex, ns), vIndex: sl(es.seg_vIndex, ns), sFrac: sl(es.seg_sFrac, ns), eFrac: sl(es.seg_eFrac, ns),
      sStrength: sl(es.seg_sStrength, ns), eStrength: sl(es.seg_eStrength, ns) },
    echoTwoTris: { requests: net, vertexSizeInFloats: g.et_vertexSizeInFloats, offset_Position: g.et_offset_Position, offset_Intensity: g.et_offset_Intensity,
      note: 'raw interleaved floats, requests*6 vertices; the player circle adds 32 requests (requestDraw_DebugCircleWorld -> EchoFloorOneTri)',
      floats: sl(g.et_viewPosition, net * 6 * g.et_vertexSizeInFloats) },
    filteredWallSegments: { num: nf, s0_x: sl(ek.filteredWallSeg_s0_x, nf), s0_y: sl(ek.filteredWallSeg_s0_y, nf), s1_x: sl(ek.filteredWallSeg_s1_x, nf), s1_y: sl(ek.filteredWallSeg_s1_y, nf),
      e0_x: sl(ek.filteredWallSeg_e0_x, nf), e0_y: sl(ek.filteredWallSeg_e0_y, nf), e1_x: sl(ek.filteredWallSeg_e1_x, nf), e1_y: sl(ek.filteredWallSeg_e1_y, nf),
      s_f: sl(ek.filteredWallSeg_s_f, nf), e_f: sl(ek.filteredWallSeg_e_f, nf) },
    levelTriangleRequests: window.__ser(g.drawRequests_LevelTriangle.slice(0, g.num_drawRequests_LevelTriangle)),
    wallTriangleRequests: window.__ser(g.drawRequests_DebugTriWorld.slice(0, g.num_drawRequests_DebugTriWorld)),
    shockwaveQuads: { num: g.sw_num_active, vertexSizeInFloats: g.sw_vertexSizeInFloats, note: '4 vertices per live wave, raw interleaved floats from updateShockWaveBuffer', floats: Array.from(swView) },
  };
};

// read the canvas (default framebuffer) and the named FBOs, as base64 RGBA (bottom-up)
const PIXELS = (withTargets) => {
  const g = graphics, gl = g.gl;
  const rd = (fb, w, h) => { gl.bindFramebuffer(gl.FRAMEBUFFER, fb); const u = new Uint8Array(w * h * 4); gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, u); return { w, h, b64: window.__b64(u) }; };
  const out = { frame: rd(null, gl.drawingBufferWidth, gl.drawingBufferHeight) };
  if (withTargets) {
    const written = g.alt_current_frame === 0 ? 1 : 0; // render wrote ALT[alt_current_frame] then flipped it
    out.BASE = rd(g.frameBuffer_BASE, g.r_width, g.r_height); out.LEVEL = rd(g.frameBuffer_LEVEL, g.r_width, g.r_height);
    out.ALT = rd(g.frameBuffer_ALT[written], g.r_width, g.r_height); out.OFFS = rd(g.frameBuffer_OFFS, g.v_width, g.v_height);
    out.WARP = rd(g.frameBuffer_WARP, g.w_width, g.w_height); out.ECHO = rd(g.frameBuffer_ECHO, g.e_width, g.e_height);
    out.altWritten = written;
  }
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  return out;
};

async function openPage(browser, base, variant) {
  const page = await browser.newPage();
  await page.setViewport({ width: 1000, height: 1000 });
  page.on('pageerror', (e) => console.log(`[pageerror ${variant}]`, e.message));
  page.on('console', (m) => { const t = m.text(); if (!/^Shader|compiled|loaded/i.test(t)) console.log(`[page ${variant}]`, t); });
  await page.evaluateOnNewDocument(INJECT);
  await page.goto(base + '/index.html', { waitUntil: 'load' });
  // drive the load cycle until programLoop is running (asset loading is async, so this part waits on real time;
  // __tick counts only programLoop frames, so nothing below depends on how long loading took)
  for (let i = 0; i < 2000; i++) {
    const ok = await page.evaluate(() => { window.__step(1); return window.__tick > 0; });
    if (ok) break; await new Promise((r) => setTimeout(r, 20));
    if (i === 1999) throw new Error('programLoop never started');
  }
  const info = await page.evaluate((variant) => {
    const g = graphics, gl = g.gl;
    if (variant === 'b' || variant === 'c-nonoise') {
      const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([0, 0, 0, 255]));
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      g.noisetexture = t;
    }
    if (variant === 'c' || variant === 'c-nonoise') {
      g.shaderProg_LevelUnderEchoMap.attribute_aTexCoord = gl.getAttribLocation(g.shaderProg_LevelUnderEchoMap, 'aTexCoord');
    }
    return { tick: window.__tick, renderer: gl.getParameter(gl.RENDERER), vendor: gl.getParameter(gl.VENDOR), version: gl.getParameter(gl.VERSION),
      contextAttributes: gl.getContextAttributes(), depthFunc: gl.getParameter(gl.DEPTH_FUNC) === gl.LESS ? 'LESS' : gl.getParameter(gl.DEPTH_FUNC),
      sizes: { view: [g.v_width, g.v_height], render: [g.r_width, g.r_height], echo: [g.e_width, g.e_height], warp: [g.w_width, g.w_height] },
      aTexCoordLocation: gl.getAttribLocation(g.shaderProg_LevelUnderEchoMap, 'aTexCoord'),
      underEchoAttrs: { aPosition: g.shaderProg_LevelUnderEchoMap.attribute_aPosition, aColour: g.shaderProg_LevelUnderEchoMap.attribute_aColour, aTexCoord: g.shaderProg_LevelUnderEchoMap.attribute_aTexCoord },
      userAgent: navigator.userAgent };
  }, variant);
  return { page, info };
}

function savePixels(px, variant, name, withTargets, shotFiles) {
  const fr = Buffer.from(px.frame.b64, 'base64');
  const file = `frames/${variant}/${name}.png`;
  writePng(path.join(OUT, file), px.frame.w, px.frame.h, fr, 3); // opaque RGB: the canvas's stored premultiplied rgb = what showed over the black page
  shotFiles.frame = file;
  if (withTargets) {
    shotFiles.targets = {};
    for (const t of ['BASE', 'WARP', 'ECHO', 'LEVEL', 'ALT', 'OFFS']) {
      const tf = `targets/${variant}/${t}_${name}.png`;
      writePng(path.join(OUT, tf), px[t].w, px[t].h, Buffer.from(px[t].b64, 'base64'), 4); // raw RGBA as stored
      shotFiles.targets[t] = tf;
    }
    shotFiles.altWritten = px.altWritten;
  }
  const a = []; for (let i = 3; i < fr.length; i += 4) a.push(fr[i]);
  return { minAlpha: Math.min(...a.slice(0, 1000)), maxAlpha: Math.max(...a.slice(0, 1000)) };
}

function routeInput(r) {
  if (r.input) return r.input;
  const ev = []; let f = 0;
  for (const [keys, n] of r.segments) { for (const k of keys) ev.push([f, k, 1]); f += n; for (const k of keys) ev.push([f, k, 0]); }
  return ev;
}

async function runRoute(browser, base, variant, name, r, out) {
  const { page, info } = await openPage(browser, base, variant);
  const P = ROUTES.prelude; const pre = {};
  const shots = [];
  const tgtVariant = variant === 'b' || variant === 'c-nonoise';
  // clicktoplay: run a fixed number of programLoop frames, then left press, one frame, release, one frame
  // every route runs the same number of programLoop frames here; only spawn keeps the shot
  await page.evaluate((n) => window.__step(n), P.clicktoplayFrames - 1);
  const ctp = await page.evaluate((keep, PX) => { window.__step(1); return keep ? (new Function('return ' + PX))()(false) : null; }, name === 'spawn', PIXELS.toString());
  pre.clicktoplayFramesBeforePress = await page.evaluate(() => window.__tick);
  if (ctp) { const files = {}; savePixels(ctp, variant, 'clicktoplay', false, files);
    shots.push({ name: 'clicktoplay', variant, route: name, file: files.frame, state: { tick: pre.clicktoplayFramesBeforePress, screen: 'clicktoplay' } }); }
  await page.evaluate(() => { window.__mouse('mousedown'); window.__step(1); window.__mouse('mouseup'); window.__step(1); });
  pre.screenAfterRelease = await page.evaluate(() => game.screen);
  pre.tickOfRelease = await page.evaluate(() => window.__tick);
  // splash runs until game.screen is main (frame 0 of main is the next frame)
  const splash = await page.evaluate((shotAt, PX) => {
    let shot = null; const tc = [];
    while (game.screen !== 'main') { window.__step(1); tc.push(game.screen_splash.timeCount);
      if (window.__splash === shotAt && shot === null) shot = (new Function('return ' + PX))()(false); if (window.__tick > 100000) throw new Error('splash never ended'); }
    return { updates: window.__splash, tickAtMainSwitch: window.__tick, timeCounts: tc, shot };
  }, name === 'spawn' ? P.splashShotUpdate : -1, PIXELS.toString());
  pre.splashUpdates = splash.updates; pre.tickAtMainSwitch = splash.tickAtMainSwitch; pre.splashTimeCounts = splash.timeCounts;
  if (name === 'spawn' && splash.shot) { const files = {}; savePixels(splash.shot, variant, 'splash', false, files);
    shots.push({ name: 'splash', variant, route: name, file: files.frame, state: { splashUpdate: P.splashShotUpdate, screen: 'splash' } }); }
  // main
  const input = routeInput(r); const shotSet = new Set(r.shots); const tgtSet = new Set(r.targets);
  const trace = []; const dumps = {};
  let f = 0;
  while (f < r.frames) {
    let next = r.frames; for (const s of r.shots) if (s >= f && s < next) next = s;
    // run frames f..next (inclusive if next is a shot), applying input before each frame
    const upto = shotSet.has(next) ? next : r.frames - 1;
    const isShot = shotSet.has(upto); const withT = isShot && tgtSet.has(upto) && tgtVariant; const withD = isShot && variant === 'a';
    const got = await page.evaluate((from, to, input, K, TR, PX, DU, isShot, withT, withD) => {
      const tr = new Function('return ' + TR)(); const recs = [];
      for (let ff = from; ff <= to; ff++) {
        for (const [fe, k, d] of input) if (fe === ff) window.__key(K[k], !!d);
        if (window.__main !== ff) throw new Error('frame bookkeeping ' + window.__main + ' vs ' + ff);
        window.__step(1); recs.push(tr());
      }
      // read the canvas in the same task as the frame (preserveDrawingBuffer is false)
      const px = isShot ? (new Function('return ' + PX))()(withT) : null;
      const dump = withD ? (new Function('return ' + DU))()() : null;
      return { recs, px, dump };
    }, f, upto, input, KEYS, TRACE.toString(), PIXELS.toString(), DUMP.toString(), isShot, withT, withD);
    const recs = got.recs;
    trace.push(...recs);
    if (isShot) {
      const sname = `${name}_f${String(upto).padStart(4, '0')}`;
      const files = {}; savePixels(got.px, variant, sname, withT, files);
      const st = recs[recs.length - 1];
      shots.push({ name: sname, variant, route: name, file: files.frame, targets: files.targets, altWritten: files.altWritten,
        state: { frame: upto, tick: st.tick, player: st.player, camera: st.camera, numActiveEchos: st.numActiveEchos, sw_num_active: st.sw_num_active, pp_time: st.pp_time } });
      if (withD) dumps[upto] = got.dump;
    }
    f = upto + 1;
  }
  // events still pending at r.frames (key-ups at the end) are applied without running a frame
  await page.close();
  return { pre, trace, shots, dumps, info, input };
}

async function staticDumps(browser, base) {
  const { page, info } = await openPage(browser, base, 'static');
  const mapDump = await page.evaluate(() => ({ note: 'map.polys after map.init(); vec2 values serialised as {x,y}', mapScalar: map.mapScalar === undefined ? null : map.mapScalar,
    numPolys: map.polys.length, polys: map.polys.map((p) => window.__ser(p)),
    tree: { numFoundPolysBefore: map.tree.numFoundPolys } }));
  const qt = await page.evaluate(() => {
    const qs = [ ['spawn_screen', 15 - 656, 15 - 656, 15 + 656, 15 + 656], ['spawn_player', 5, 5, 25, 25],
      ['long_f259_screen', 1055 - 656, 15 - 656, 1055 + 656, 15 + 656], ['long_f800_screen', -445 - 656, -645 - 656, -445 + 656, -645 + 656],
      ['wallhug_end_screen', 1190 - 656, 375 - 656, 1190 + 656, 375 + 656], ['whole_map', -1300, -1300, 1900, 1300] ];
    return qs.map(([name, x0, y0, x1, y1]) => { map.tree.locatePolysInArea(new aabbObject().init_limits(new vec2(x0, y0), new vec2(x1, y1)));
      return { name, min: [x0, y0], max: [x1, y1], numFoundPolys: map.tree.numFoundPolys, foundPolys: Array.from(map.tree.foundPolys).slice(0, map.tree.numFoundPolys) }; });
  });
  // geometry table: inputs from a seeded generator here in node (mulberry32, seed 20151114), so the table is fixed
  let s = 20151114 >>> 0; const rnd = () => { s |= 0; s = (s + 0x6D2B79F5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  const polys = mapDump.polys; const N = polys.length;
  const vx = (p, i) => [p.verts[i].x, p.verts[i].y];
  const rr = (a, b) => a + (b - a) * rnd();
  const dir = () => { const a = rr(0, 2 * Math.PI); return [Math.sin(a), Math.cos(a)]; };
  const cases = [];
  const near = (p) => { const i = Math.floor(rnd() * p.num); const j = (i + 1) % p.num; const a = vx(p, i), b = vx(p, j); const t = rnd();
    return [a[0] + (b[0] - a[0]) * t + rr(-60, 60), a[1] + (b[1] - a[1]) * t + rr(-60, 60)]; };
  for (let k = 0; k < 60; k++) cases.push({ fn: 'calcLineIntersect', s0: [rr(-1200, 1800), rr(-1200, 1200)], e0: [rr(-1200, 1800), rr(-1200, 1200)], s1: [rr(-1200, 1800), rr(-1200, 1200)], e1: [rr(-1200, 1800), rr(-1200, 1200)] });
  for (let k = 0; k < 6; k++) { const o = [rr(-500, 500), rr(-500, 500)], d = [rr(-100, 100), rr(-100, 100)], off = [rr(-50, 50), rr(-50, 50)];
    cases.push({ fn: 'calcLineIntersect', s0: o, e0: [o[0] + d[0], o[1] + d[1]], s1: [o[0] + off[0], o[1] + off[1]], e1: [o[0] + off[0] + 2 * d[0], o[1] + off[1] + 2 * d[1]], note: 'parallel' }); }
  for (let k = 0; k < 60; k++) { const p = polys[Math.floor(rnd() * N)]; const i = Math.floor(rnd() * p.num); const j = (i + 1) % p.num; const o = near(p);
    const mid = [(p.verts[i].x + p.verts[j].x) / 2, (p.verts[i].y + p.verts[j].y) / 2]; let u = k % 3 === 0 ? dir() : [mid[0] - o[0], mid[1] - o[1]]; const l = Math.hypot(u[0], u[1]) || 1; u = [u[0] / l, u[1] / l];
    cases.push({ fn: 'rayCast_LineSegment', pos: o, unit: u, start: vx(p, i), end: vx(p, j) }); }
  for (let k = 0; k < 60; k++) { const pi = Math.floor(rnd() * N); const p = polys[pi]; const o = near(p); let u = dir();
    if (k % 2 === 0) { const c = [p.verts[0].x, p.verts[0].y]; u = [c[0] - o[0], c[1] - o[1]]; const l = Math.hypot(u[0], u[1]) || 1; u = [u[0] / l, u[1] / l]; }
    cases.push({ fn: 'rayCast_Polygon', pos: o, unit: u, poly: pi }); }
  const all = [...Array(N).keys()];
  const subset = () => all.filter(() => rnd() < 0.5);
  const free = () => [rr(-1100, 1700), rr(-1100, 1100)];
  for (let k = 0; k < 50; k++) cases.push({ fn: 'rayCast_NearestPolygonOfSet', pos: k < 20 ? [15, 15] : free(), unit: dir(), polys: k % 2 ? all : subset() });
  for (let k = 0; k < 50; k++) cases.push({ fn: 'rayCast_NearestPolygonOfSet_ClippedDistance', pos: k < 20 ? [15, 15] : free(), unit: dir(), polys: k % 2 ? all : subset(), maxDistance: [375, 100, 1000, 30][k % 4] });
  for (let k = 0; k < 90; k++) { const cur = rr(20, 1500); cases.push({ fn: 'rayCast_NearestPolyWithinBand', pos: k < 30 ? [15, 15] : free(), unit: dir(), polys: all, minDistance: Math.max(0, cur - 150), maxDistance: cur }); }
  for (let k = 0; k < 80; k++) { const pi = Math.floor(rnd() * N); const p = polys[pi]; let o;
    if (k % 2) { const i = Math.floor(rnd() * p.num); o = [p.verts[i].x + rr(-14, 14), p.verts[i].y + rr(-14, 14)]; } else { const i = Math.floor(rnd() * p.num), j = (i + 1) % p.num, t = rnd();
      o = [p.verts[i].x + (p.verts[j].x - p.verts[i].x) * t + rr(-14, 14), p.verts[i].y + (p.verts[j].y - p.verts[i].y) * t + rr(-14, 14)]; }
    cases.push({ fn: 'testCollision_CirclePoly', pos: o, rad: 10, poly: pi }); }
  for (let k = 0; k < 40; k++) { const p = polys[Math.floor(rnd() * N)]; const i = Math.floor(rnd() * p.num), j = (i + 1) % p.num; let o = near(p);
    if (k % 2 === 0) { const t = rnd(); o = [p.verts[i].x + (p.verts[j].x - p.verts[i].x) * t + rr(-15, 15), p.verts[i].y + (p.verts[j].y - p.verts[i].y) * t + rr(-15, 15)]; }
    cases.push({ fn: 'checkCircleOverlapsLine', normal: [p.edge_normals[i].x, p.edge_normals[i].y], start: vx(p, i), end: vx(p, j), pos: o, rad: 10 }); }
  for (let k = 0; k < 40; k++) { const pi = Math.floor(rnd() * N); const p = polys[pi]; const i = Math.floor(rnd() * p.num); const o = near(p);
    cases.push({ fn: 'SAT_CirclePoly', pos: o, rad: 10, poly: pi, tocheck: k % 4 === 3 ? dir() : [p.edge_normals[i].x, p.edge_normals[i].y] }); }
  const results = await page.evaluate((cases) => {
    const V = (a) => new vec2(a[0], a[1]); const R = () => new rayCastResult(); const RE = () => new rayCastResult_Echo();
    return cases.map((c) => { let ret, res = null, extra = null;
      switch (c.fn) {
        case 'calcLineIntersect': { const o = new vec2(0, 0); ret = geo.calcLineIntersect(V(c.s0), V(c.e0), V(c.s1), V(c.e1), o); res = { out_point: [o.x, o.y] }; break; }
        case 'rayCast_LineSegment': { const r = R(); ret = geo.rayCast_LineSegment(V(c.pos), V(c.unit), V(c.start), V(c.end), r); res = window.__ser(r); break; }
        case 'rayCast_Polygon': { const r = R(); ret = geo.rayCast_Polygon(V(c.pos), V(c.unit), map.polys[c.poly], r); res = window.__ser(r); break; }
        case 'rayCast_NearestPolygonOfSet': { const r = R(); ret = geo.rayCast_NearestPolygonOfSet(V(c.pos), V(c.unit), c.polys.length, c.polys, r); res = window.__ser(r); break; }
        case 'rayCast_NearestPolygonOfSet_ClippedDistance': { const r = R(); ret = geo.rayCast_NearestPolygonOfSet_ClippedDistance(V(c.pos), V(c.unit), c.polys.length, c.polys, r, c.maxDistance); res = window.__ser(r); break; }
        case 'rayCast_NearestPolyWithinBand': { const r = RE(); ret = geo.rayCast_NearestPolyWithinBand(V(c.pos), V(c.unit), c.polys.length, c.polys, c.minDistance, c.maxDistance, r); res = window.__ser(r); break; }
        case 'testCollision_CirclePoly': { const p = map.polys[c.poly]; const cp = [], cd = [], cn = [];
          ret = geo.testCollision_CirclePoly(V(c.pos), c.rad, p.verts, p.edge_normals, p.num, p.containsParralellEdges, p.numParralellEdges, p.parralellEdges_0, p.parralellEdges_1, cp, cd, cn);
          res = { contact_points: window.__ser(cp), contact_depths: cd, contact_normals: window.__ser(cn) }; break; }
        case 'checkCircleOverlapsLine': ret = geo.checkCircleOverlapsLine(V(c.normal), V(c.start), V(c.end), V(c.pos), c.rad); break;
        case 'SAT_CirclePoly': { const p = map.polys[c.poly]; ret = geo.SAT_CirclePoly(V(c.pos), c.rad, p.num, p.verts, V(c.tocheck)); break; }
      }
      return { call: c, returned: ret === undefined ? null : ret, result: res, extra };
    });
  }, cases);
  await page.close();
  return { info, mapDump, qt, geometry: { note: 'Each call gets a fresh result object (rayCastResult / rayCastResult_Echo / new vec2). Polys are map.polys indices. Inputs come from mulberry32(20151114) in the harness, so the table is fixed. vec2 serialised as {x,y}.', seed: 20151114, calls: results } };
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const srv = await startServer(); const base = `http://127.0.0.1:${srv.address().port}`;
  const browser = await puppeteer.launch({ browser: 'firefox', executablePath: process.env.FIREFOX || '/usr/bin/firefox', headless: true,
    extraPrefsFirefox: { 'webgl.force-enabled': true } });
  try {
    const manifest = { note: 'EkEkEi P0 reference (ticket P0b). See index.md.', step: 1 / 60,
      frameNote: 'main frame f = the f-th ekCore.update call (0-based); state is read after programLoop finishes that frame. tick = programLoop frames since the loop started.',
      variants: VARIANTS, prelude: null, routes: {}, inputLog: {}, shots: [], environment: null, browserVersion: await browser.version() };
    const traceLines = []; const traceSig = {};
    if (DO_STATIC) {
      const st = await staticDumps(browser, base);
      fs.mkdirSync(path.join(OUT, 'dumps'), { recursive: true });
      fs.writeFileSync(path.join(OUT, 'dumps/map.json'), JSON.stringify(st.mapDump));
      fs.writeFileSync(path.join(OUT, 'dumps/quadtree.json'), JSON.stringify({ note: 'map.tree.locatePolysInArea on a fresh page (no main frames run)', queries: st.qt }, null, 1));
      fs.writeFileSync(path.join(OUT, 'dumps/geometry.json'), JSON.stringify(st.geometry));
    }
    for (const variant of VARIANTS) {
      for (const name of Object.keys(ROUTES.routes)) {
        const r = ROUTES.routes[name];
        const t0 = Date.now();
        const res = await runRoute(browser, base, variant, name, r, OUT);
        console.log(`${variant} ${name}: ${res.trace.length} frames, ${res.shots.length} shots, ${((Date.now() - t0) / 1000).toFixed(1)} s`);
        manifest.environment = manifest.environment || res.info;
        manifest.shots.push(...res.shots);
        const sig = JSON.stringify(res.trace) + JSON.stringify(res.pre);
        if (variant === VARIANTS[0]) {
          manifest.prelude = manifest.prelude || res.pre; manifest.routes[name] = { frames: r.frames, shots: r.shots, targets: r.targets, prelude: res.pre };
          manifest.inputLog[name] = res.input.map(([frame, key, down]) => ({ frame, type: down ? 'keydown' : 'keyup', key, keyCode: KEYS[key] }));
          for (const rec of res.trace) traceLines.push(JSON.stringify(Object.assign({ route: name }, rec)));
          traceSig[name] = sig;
          for (const fr of Object.keys(res.dumps)) fs.writeFileSync(path.join(OUT, `dumps/frame_${name}_${String(fr).padStart(4, '0')}.json`), JSON.stringify(res.dumps[fr]));
        } else {
          manifest.routes[name].traceIdenticalTo_a = manifest.routes[name].traceIdenticalTo_a || {};
          manifest.routes[name].traceIdenticalTo_a[variant] = sig === traceSig[name];
        }
      }
    }
    fs.writeFileSync(path.join(OUT, 'trace.jsonl'), traceLines.join('\n') + '\n');
    fs.writeFileSync(path.join(OUT, 'manifest.json'), JSON.stringify(manifest, null, 1));
  } finally {
    await browser.close(); srv.close();
  }
})().catch((e) => { console.error(e); process.exit(1); });
