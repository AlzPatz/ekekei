# EkEkEi P0 reference (ticket P0b, e23d05b3)

These are reference frames, render-target dumps, a per-frame trace and logic dumps of the original EkEkEi (2015, `legacy/altplayground.xyz` in the ekekei repo). They were made with headless Firefox 159.0.1 (WebGL 1.0 on Mesa 26.2.6) through puppeteer-core, using a virtual 60 Hz clock and scripted input. Every later EkEkEi port ticket compares against these files.

The repo holds the text and the noise-off frames:
- `reference/p0/manifest.json`, `trace.jsonl`, `dumps/*.json`
- `reference/p0/frames-b/` = `frames/b/` here
- `reference/p0/frames-c/` = `frames/c-nonoise/` here

This asset holds everything.

## Layout
| path | what |
|---|---|
| `manifest.json` | environment, prelude counts, routes, `inputLog` per route, `shots[]` (name, variant, route, file, targets, state) |
| `trace.jsonl` | one line per main frame per route, read after the frame (variant a; the logic is identical in every variant, see `routes.*.traceIdenticalTo_a`) |
| `dumps/map.json` | `map.polys` after `map.init()` (58 polys, every stored field) |
| `dumps/quadtree.json` | `locatePolysInArea` results for 6 AABBs |
| `dumps/geometry.json` | 536 calls covering every `geo.*` function: inputs, return value, result object |
| `dumps/frame_<route>_<NNNN>.json` | full logic arrays at every shot frame: line of sight, edgePolys, echo wall segments, echo two-tri buffer, filtered wall segments, level/wall triangle requests, shockwave quads |
| `frames/<variant>/<shot>.png` | 800×800 opaque RGB, 200 frames (50 per variant) |
| `targets/<variant>/<TARGET>_<shot>.png` | raw RGBA FBO readbacks (BASE, WARP, ECHO, LEVEL, ALT, OFFS) for variants b and c-nonoise, at the `targets` frames of each route |
| `tool/harness.js`, `tool/routes.json` | the harness and the script that made all of this |

## Variants
- **a**: as shipped.
- **b**: noise off. A black 1×1 texture is bound in place of `graphics.noisetexture`. Use it for exact compares.
- **c**: the intended look. The Q1 attribute bug is fixed at runtime: `shaderProg_LevelUnderEchoMap.attribute_aTexCoord = getAttribLocation(…, 'aTexCoord')`, which is 1. The floor echo rings and the player dot show.
- **c-nonoise**: c with the noise off.

## Conventions
- **Clock.** `requestAnimationFrame` is captured and stepped by hand. `Date.now` advances 1000/60 ms per step. `frameTimer.seconds` is forced to exactly `1/60` after the original `frameTimer.update` runs. That includes the very first frame, which the original would give dt 0. This matches the port's fixed step.
- **Frame numbering.** `tick` counts `programLoop` frames since the loop started. `f` is the main-screen frame: the f-th call of `game.ekCore.update`, 0-based. All state is read after `programLoop` has finished that frame.
- **Prelude** (same for every route):
  - 30 clicktoplay frames run, then a left mousedown, one frame, mouseup, one frame. The release frame switches to splash at tick 33.
  - **Splash runs 61 updates**: `timeCount` reaches 1.0000000000000013 and the next update switches. The switch to main happens at tick 94.
  - Main f0 is tick 95.
- **Input.** An `inputLog` event at frame f is a `keydown`/`keyup` dispatched on `document` just before frame f runs. Keys are W 87, A 65, S 83, D 68. Each move route holds its key from f0, so 60 frames held covers f0–f59.
- **Frames** are the canvas's stored rgb read with `readPixels` in the same task as the frame. The canvas is premultiplied, with alpha 0.762, over a black page, so the stored rgb is exactly what the player saw. They're written opaque, with alpha dropped and top row first. `frame_compare.py` (runny) reads them as RGBA with alpha 255, so its composite is a no-op.
- **Targets** are raw `readPixels` RGBA, flipped so the PNG's top row is GL's top row (highest v). ALT is the ping-pong half written this frame (`altWritten` in the shot entry).
- **Typed arrays.** The JSON numbers are the exact doubles of the stored float32 values.
- **Geometry inputs** come from mulberry32(20151114) in the harness, so the table is fixed. The game itself has no live `Math.random`.

## Routes (main frames)
| route | input | shots | targets |
|---|---|---|---|
| spawn | none | 0, 42, 43, 45, 60, 90, 150 (+ clicktoplay, splash at update 30) | 0, 43, 60, 90, 150 |
| W / A / S / D | key held f0–f59 | 20, 40, 59, 90 | 59 |
| wallhug | D f0–f419, W f330–f419 (hits the right-hand wall at about f293, then slides up it) | 150, 290, 330, 360, 419 | 330 |
| corner | W+A f0–f199 (multi-contact pushes into a corner, up to 9 contacts in a frame) | 100, 150, 199 | 150 |
| long | D260 S165 A375 W300 D120 WD60 D150 S40 SD80 A60 (1610 frames, a tour of the level) | every 100 + 1609 | 800 |

## Measured values (these replace the survey's probe numbers)
- **Spawn f0:**
  - player (15, 15); found 29; 99 line-of-sight triangles; 13 edgePolys
  - 32 echo two-tri requests, all from the player circle
- **First echo + shockwave at f41**, then every 42 frames (f41, f83, f125). The trigger needs `ttimer > 0.7`, and the 42nd 1/60 makes 0.7000000000000002. The survey's "f43" came from the old probe's different frame origin.
- **Each shockwave is live 42 frames.** The trace shows it from its trigger frame through trigger + 41.
- **Each echo lives about 128 frames** (1500 / 700 s). At most 4 are live at once.
- **Spawn f150:**
  - 3 echoes; 68 echo wall segments; 68 filtered wall segments; 136 wall triangles
  - 218 echo two-tri requests: 186 from the echo floor, 32 from the player
  - The survey's 33 / 179 were read at a different phase.
- **Holding D 60 frames from spawn → (255, 15).** The survey's 267 was 63 frames. W gives (15, 255), A (−225, 15), S (15, −225).
- **Maxima over all routes:**
  - line-of-sight triangles 269 (array cap 384)
  - echo two-tri requests 738 (cap 2048)
  - wall triangle requests 632 (cap 2048)
  - filtered wall segments 316 (cap 1024)
  - So no cap is ever hit.

## Determinism
- Three full runs of the harness were compared.
- Frames, trace, dumps and manifest were byte-identical in all three.
- One target dump (`targets/b/ALT_S_f0059.png`) differed once, in one 16×32 block outside the view window, by ≤ 4/255. It looks like GPU-driver tiling, not the game: no frame was affected.
- The final two runs (the published one and its rerun) were byte-identical everywhere.

## Rerun
```
node tools/p0-harness/harness.js --site <ekekei>/legacy/altplayground.xyz --out <dir> [--variants a,b,c,c-nonoise]
```
- The harness serves the site itself on a free localhost port, and stops it on exit.
- `PUPPETEER_CORE` = path to a puppeteer-core module (25.16 was used).
- `FIREFOX` = path to the Firefox binary (default `/usr/bin/firefox`).
- A run takes about 1.5 min.
