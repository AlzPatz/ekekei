# YakFit: how the 7 original passes fit Yak2D 1.3.0

The original is `legacy/altplayground.xyz/js/engine/e_graphics.js` (shortened to `:line` below). P8a/P8b follow this note.

The global WebGL state, set once in `initContext` (`:457-467`), is:

- `UNPACK_FLIP_Y_WEBGL` and `UNPACK_PREMULTIPLY_ALPHA_WEBGL` are on.
- `DEPTH_TEST` is on, and `depthFunc` is never set, so it is the WebGL default `LESS`.
- `BLEND` is on with `blendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA)`. That one call sets the factors for colour *and*
  alpha, so a = Sa² + Da(1 − Sa).
- There is no culling.

Every target is RGBA8 with a `DEPTH_COMPONENT16` renderbuffer, `LINEAR` and `CLAMP_TO_EDGE` (`:870-1005`). The sizes
are:

| Target | Size |
|---|---|
| BASE / LEVEL / ALT | r = 800 + 2·256 = 1312 (`:81`, `:375`) |
| ECHO | 0.5·r = 656 (`:83`, `:383`) |
| WARP | 0.5·v = 400 (`:82`, `:380`) |
| OFFS | v = 800 (`:369`) |

Every full-screen pass clears with the last clear colour that was set, (0, 0, 0, 1) from `:1470-1471`. With BLEND on,
each full-screen pass therefore writes the WebGL blend of its fragment over (0, 0, 0, 1).

"Stage" below means a Yak2D render stage:

- **CustomVeldrid** is `IStages.CreateCustomVeldridStage` with `WorldTriVeldridStage`: its own pipeline, `ComparisonKind.Less`,
  `SourceAlpha/InverseSourceAlpha` on colour and alpha, and `FaceCullMode.None`.
- **CustomShader** is `IStages.CreateCustomShaderStage(..., BlendState.Override, useSpirvCompile: true)`, with GLSL 450 and the
  runny set/binding names (`Texture_<Name>` at binding 0, `Sampler_<Name>` at binding 1, one set per uniform).
- **Fold** means the shader writes `vec4(c.rgb * c.a, c.a * c.a + 1.0 - c.a)` (`CpuReference.FoldOverOpaqueBlack`), which is the
  WebGL blend of `c` over the known (0, 0, 0, 1) clear. It needs `BlendState.Override` and a fragment clamped to [0, 1] first.
- **Top-down uv** means v = 0 at the image's top row, which is how the readback and `CpuReference` see images. A shader
  converts `FTex`, and every uv it computes, with `#if YAK2D_TEXTURE_ROWS_BOTTOM_UP uv.y = 1.0 - uv.y; #endif`
  (CHANGELOG 1.3.0). That flip is its own inverse, so the same function converts both ways. The original's uvs and
  uniform shifts are GL bottom-up, so in top-down terms the **y of a shift is negated**.

## The 7 passes

| # | Pass (original) | Target | Stage type | Blend state | Depth handling | UV convention | Case |
|---|---|---|---|---|---|---|---|
| 1 | **BASE level tris**: `render_LevelGeometry` `:1357-1423`, `levelGeometry.vert/.frag` | BASE 1312² (`:874-891`) | CustomVeldrid, `WorldTriangles` program. Per-vertex colour; requests sorted far-to-near first (`:1362`), and the port must submit them in that order. | WebGL `SRC_ALPHA, ONE_MINUS_SRC_ALPHA` on rgb **and** alpha (pipeline `BlendAttachmentDescription`) | Clear colour (0,0,0,1) and depth (`:1400-1402`). Test `Less`, write on. z = −depth (`levelGeometry.vert:11`) through gl-matrix `ortho(±656, 0, 1)` gives window depth = depth. The vertex shader remaps clip z where `IsDepthRangeZeroToOne` and flips clip y where `IsClipSpaceYInverted`. | No texture. The world camera `Ortho·Rz(0)·T(−cam)` (`:1335-1355`, `CpuReference.OrthoCameraMatrix`), with +y up mapping to readback row 0. | 1 |
| 2 | **WARP**: `render_WarpMap` `:1425-1462`, `shockwave.vert/.frag` | WARP 400² (`:965-982`) | CustomVeldrid, `ShockQuads` program. Textured quads with per-vertex intensity: g,b = (tex − 0.5)·I + 0.5. | WebGL alpha on all four channels (BLEND is still on) | **Off** (`:1302`). Colour-only clear (0, .5, .5, 1) (`:1434-1436`). Uses the same ±656 world matrix into the 400 viewport (`:1439`). | `aTexCoord` is GL bottom-up (v = 1 is the image top under `UNPACK_FLIP_Y`, `:459`). The vertex shader flips v where rows are top-down, which is the same rule as `YAK2D_TEXTURE_ROWS_BOTTOM_UP`, done by hand. The texture comes from `CreateRgbaFromData` with row 0 at the top and **no manual flip** on 1.3.0. Clamp is done by hand (`:804-805`). | 4 |
| 3 | **ECHO**: `render_EchoMap` `:1464-1495`, `echo.vert/.frag` | ECHO 656² (`:987-1004`) | CustomVeldrid (position + intensity, uniform colour). The same pipeline state as Case 1. | WebGL alpha on all four channels | **On** again: `render_WarpMap` re-enables it at `:1461`. Clear colour (0,0,0,1) and depth (`:1470-1472`). Every vertex is at z = −0.5 (`echo.vert:12`), so **all echo triangles are at equal depth**. Under `Less` the first-drawn triangle keeps each overlap and later ones are dropped there. The Yak2D draw stage's `LessEqual` would draw the later ones over it. | No texture. Same world matrix into the 656 viewport. | 1 |
| 4 | **LEVEL combine + wall tris**: `render_DrawLevelUnderEchoMap` `:1497-1520` (`echoLevelCombine.frag`), then `render_Debug` `:1620-1690` (`debugtriworld.vert`) | LEVEL 1312² (`:896-913`) | (a) A 2-input full-screen CustomShader (BASE, ECHO), as in Case 2: i = BASE.g · ECHO.g. (b) Then CustomVeldrid `WorldTriangles` for the walls, sorted far-first (`:1633`). | (a) Override with the fold of (i, i, i, i) over (0,0,0,1), which gives (i², i², i², i² + 1 − i). (b) WebGL alpha over (a). | (a) The full-screen quad passes after the clear (`:1502`), so the depth state is irrelevant there (a CustomShader has no depth test). (b) `q.ClearDepth(LEVEL)` (`:1624`), then `Less`, write on, with z = −depth + 0.1 (`debugtriworld.vert:11`), giving window depth = depth − 0.1. | (a) `FTex` through the define. Clamp both inputs by hand. ECHO is half size and gets a bilinear upsample. (b) As BASE. The `:649` vs `:1507-1511` attribute bug is the "intended look" switch (decisions e46ed1a9, 14895ecd). | 2 (a), 1 (b) |
| 5 | **ALT blend**: `render_BlendLastLevelFrameWithNew` `:1522-1554`, `levelBlend.frag` | ALT[cur] 1312² (`:937-960`), ping-pong with `alt_current_frame` (`:1323-1328`) | A 2-input full-screen CustomShader (LEVEL, ALT[1 − cur]) → ALT[cur]. The input and the output are never the same surface (`RenderQueue.CustomShader` throws otherwise). | Override: c = 0.8·new + 0.93·old(uv + shift), or 0.8·new off the image. Then clamp to [0,1], then fold over the `:1530` clear. | Irrelevant: cleared, full screen. | `uShift` = Δcam·zoom / r (`:1534-1535`) is GL bottom-up. In top-down uv it is (shift.x, **−shift.y**), and `FTex` and the sample uv go through the define. The off-edge test (`levelBlend.frag:16`) is the same in either convention. Clamp is done by hand. | 3 |
| 6 | **OFFS warp section**: `render_WarpViewSection` `:1556-1590`, `quadWarpEffect.vert`, `warpEffect.frag` | OFFS 800² (`:918-935`) | A 2-input full-screen CustomShader (ALT[cur], WARP). It has only `FTex`, so both uvs of `vertexBuffer_QuadWarpEffect` (`:1065-1081`) are computed from it: warp uv = FTex, and view uv = x0 + FTex·(x1 − x0) with x0 = 256/1312. | Override with the fold over the `:1564` clear. The ALT sample's alpha is folded too. | Irrelevant: cleared, full screen. | shift = (WARP.gb − 0.5)·2·warpFactor (0.02, `:233`) is GL bottom-up, so **negate y** top-down. The view and warp uvs go through the define. Clamp the ALT sample by hand: it may step past the 256-px border. Not run as a case. It uses the same mechanisms as Cases 2 and 3. | (2, 3) |
| 7 | **Post-process to backbuffer**: `render_PostProcess` `:1592-1618`, `postProcess.frag` | The window, 800² (decision: 800×800 window) | A 2-input full-screen CustomShader (OFFS, noise) with the window render target as its target. | Override with the fold over the `:1595` clear. Only rgb reaches the screen. | Irrelevant: cleared, full screen. | The eight blur taps at ±1/800 are clamped by hand. The noise is `MIRRORED_REPEAT`, MAG `NEAREST` / MIN `LINEAR` (`:790-795`). The mirror is done by hand on the computed static uv, and all uvs go through the define. | 2 (mirror) |

## What did not fit, and the workaround

1. **The draw stage's depth function is `LessEqual`** (`Yak2D.Graphics/Pipelines/PipelineFactory.cs:54`, used for every
   draw-stage blend state). A later triangle at equal depth is drawn instead of being dropped. ECHO (`echo.vert:12`, all
   z = −0.5) depends on first-wins, and so does any equal-depth overlap in BASE or the walls. The draw stage also sorts
   requests itself by layer, depth and texture, while the original keeps its own order (`:1362`, `:1633`, and ECHO is
   unsorted). **Workaround:** a CustomVeldrid stage with `DepthStencilStateDescription(true, true, ComparisonKind.Less)`
   (`WorldTriVeldridStage`). Case 1 runs both stages and prints which triangle kept the overlap for each. The measured
   run (below) confirms it: the draw stage lets the later triangle win, and the CustomVeldrid stage keeps the first.
2. **The draw stage's `BlendState.Alpha` alpha is Sa + Da(1 − Sa)** (`yak2d src/Yak2D.Api/Enums/BlendState.cs:14-20`), not
   WebGL's Sa² + Da(1 − Sa). No `BlendState` value gives WebGL's alpha. **Workaround:** the CustomVeldrid pipeline sets
   `SourceAlpha/InverseSourceAlpha` on both colour and alpha. Full-screen passes use the fold (next item).
3. **Full-screen passes blend over a known clear.** The CustomShader stage can only use the `BlendState` values.
   **Workaround:** `BlendState.Override`, with the WebGL blend over (0,0,0,1) folded into the shader: clamp the fragment
   first, then (rgb·a, a² + 1 − a). Cases 2 and 3 do this.
4. **CustomShader samplers are Wrap only.** The CustomVeldrid stage is also only handed the surfaces' Wrap resource sets
   (`CustomVeldridStageRenderer.cs:53-56`). **Workaround:**
   - CLAMP_TO_EDGE is a uv clamp to [0.5/size, 1 − 0.5/size] after every offset (Cases 2, 3 and 4).
   - MIRRORED_REPEAT is the integer mirror on the NEAREST texel index, sampled at that texel's centre so the Wrap sampler
     cannot change the texel (Case 2).
   - Only NEAREST mirroring is covered. A minified (LINEAR) mirrored lookup, such as pass 7's static noise, would need the
     four bilinear taps mirrored by hand. That is not exercised here.
5. **Row order and the sign of a shift.** `FTex` is in each backend's row convention, and so are textures from
   `CreateRgbaFromData` (mirrored on GL by 1.3.0, so do not flip them by hand) and render targets. Uvs the shader computes
   go through `YAK2D_TEXTURE_ROWS_BOTTOM_UP`. A shift taken from the original (ALT `uShift`, OFFS warp shift) is GL
   bottom-up, so its **y is negated** in top-down terms. Case 3 checks that the measured displacement of a block matches
   the CPU-expected direction: the camera moves right and up, so content moves left and down.
6. **Premultiply on upload.** The original uploads every image with `UNPACK_PREMULTIPLY_ALPHA_WEBGL` (`:461`) and then
   blends with `SRC_ALPHA` on top, so alpha is applied twice to texture colour. Yak2D's `LoadTexture` and
   `CreateRgbaFromData` keep straight alpha. **Workaround:** multiply rgb by a before `CreateRgbaFromData`, for example
   from `LoadTextureColourData`. The Case 4 stand-in is generated already premultiplied. `UNPACK_FLIP_Y` (`:459`) means
   the original's uv v = 1 is the image top. Yak2D textures are upright, so original uvs are flipped where rows are
   top-down, as Case 4's vertex shader does.
7. **Depth convention.** The original's vertex shaders negate z:
   - `levelGeometry.vert:11` uses −depth;
   - `debugtriworld.vert:11` uses −depth + 0.1;
   - `echo.vert:12` uses −0.5.

   With gl-matrix `ortho(…, 0, 1)` (clip z = −2z − 1) the window depth is therefore depth, depth − 0.1 and 0.5. Depths in
   [0, 1] survive clipping. The plan's note that only [−1, 0] would survive left out this negation. The CustomVeldrid
   vertex shader applies the gl-matrix matrix unchanged, then remaps z to [0, w] on zero-to-one backends and negates y on
   backends with an inverted clip-space y. The flags come from `GraphicsDevice` and are printed on the report's first line.
8. **The echo colour uniform is set with an extra argument.** `uniform4f(loc, false, r, g, b, a)` (`:1482`) makes
   uColour = (0, r, g, b) = (0, 1, 1, 1) as shipped (`echo_uniformColour`, `:217`). Only `.g` is read downstream
   (`echoLevelCombine.frag`), so the visible result is vIntensity either way. The port should still write (0, 1, 1, 1) to
   keep ECHO's other channels as shipped.
9. **Settled by the measured run** (these were unverified offline):
   - **Runtime GLSL compilation.** The CustomVeldrid stage compiles GLSL at run time through `NeoVeldrid.SPIRV`'s
     `CreateFromSpirv` (Yak2D.Graphics references NeoVeldrid.SPIRV 1.2.1, which reaches the app transitively). It works
     on both backends: Case 4 (a CustomVeldrid stage) passes at 1/255, and Case 1's CustomVeldrid stage runs and keeps
     the first triangle at the equal-depth probe.
   - **Readback format.** The surface-copy staging texture takes the swapchain's pixel format
     (`SurfaceCopyStageModel.cs:149-158`). An sRGB format would have shown as a large maxErr in every case; Cases 2, 3
     and 4 pass at 0–1/255, so the readback is linear RGBA8 on both backends.
   - **Target size.** The 1312² render target works: Case 1 reads back at that size on both backends.
10. **Yak2D 1.3.0's point-magnification / linear-minification sampler value is broken.** Creating a texture with it
    (`ISurfaces.CreateRgbaFromData(..., <that SamplerType>, false)`) throws
    `NeoVeldridException: Resource in slot 1 does not match ResourceKind.Sampler specified in the ResourceLayout` from
    Yak2D.Surface `GpuSurfaceFactory.CreateGpuSurfaceFromTexture`, on OpenGL and Vulkan alike. As landed in P0c the spike
    crashed at start-up because of it. `SamplerType.Linear` works. The bug is being reported to the yak2d project
    separately. **Workaround:** `SamplerType.Point` for the noise texture (`:790-795`) and shock.png (`:800-805`), with a
    comment in `FitApp.CreateResources`.
    - **Magnification matches.** The original's MAG `NEAREST` is exactly what Point does when a texel covers more than one
      pixel. Cases 2 (noise) and 4 (shock quads) are magnified and pass at 1/255 with Point.
    - **Only minification differs.** The original's MIN `LINEAR` blends neighbouring texels when the texture is drawn
      smaller than its size; Point picks one texel. That changes only minified lookups, such as pass 7's static noise
      if it is drawn below one texel per pixel. A port that needs MIN LINEAR there can do the bilinear taps in GLSL (see
      item 4) until Yak2D fixes the sampler.
    - **Dropped on Yak2D 1.3.1** (P8a): 1.3.1 fixed the null sampler in `GpuSurfaceFactory.CreateGpuSurfaceFromTexture`, so
      FitApp and the port create noise and shock with `SamplerType.PointMagLinearMin` again.

## Tolerance and what the reference leaves out

Each readback is compared with `CpuReference` on all four channels within ±1/255 (`CpuReference.Tolerance`).

The reference skips two kinds of pixel, and every report line shows how many as `skipped=`:

- pixel centres closer than 1/64 px to a triangle edge, where the coverage may go either way;
- NEAREST lookups within 1/1024 texel of a texel boundary.

Both margins are provisional. They come from GPU snapping precision, not from a measured run. The Case 1 overlap line
and the Case 3 displacement line are reported separately from the image compare. The displacement line counts toward
the exit code.

Every case line also prints `mismatched=<n> (<pct>%)`: the compared pixels with any channel beyond ±1/255, as a
percentage of the compared pixels (skipped pixels are not counted). `--dump-diff <dir>` writes `<slug>-actual.png` (the
readback) and `<slug>-diff.png` (white = mismatched, grey 128 = skipped, black = within tolerance) per case, where the
slug is the label in lower case with spaces as `-`, for example `case-1-custom-veldrid-diff.png`. The PNGs are written
by the running program (`PngWriter`, BCL only); none are kept in the repo.

Case 1's draw-stage variant is **informational**. Its line is marked `(informational)` and is printed with its
mismatch count, but it does not feed RESULT or the exit code. The measured run shows it FAILs with the later triangle
winning (items 1 and 2), which is the finding: the draw stage does not fit the triangle passes.

**Rasterisation rules.** `CpuReference.RasterTriangle` samples coverage at pixel centres (x + 0.5, y + 0.5), as GL and
Vulkan do. Its edge test is inclusive rather than the GPUs' top-left fill rule, but every centre within 1/64 px of an
edge is skipped, so the fill rule cannot decide a compared pixel. The rasteriser was not changed.

## GPU results

### Measured after P0c landed (manager's run, this laptop)

OpenGL and Vulkan gave **identical** results.

- **As landed, both backends crashed at start-up** at `FitApp.cs:158`: creating the noise texture with Yak2D 1.3.0's
  point-magnification / linear-minification sampler threw `NeoVeldridException: Resource in slot 1 does not match
  ResourceKind.Sampler specified in the ResourceLayout` from `GpuSurfaceFactory.CreateGpuSurfaceFromTexture` (item 10).
- **With the noise and shock textures switched to `SamplerType.Point`:**
  - CASE 2 fold2-customshader **PASS**, maxErr 1/255.
  - CASE 3 ping-pong frame0 and frame1 **PASS**, 0/255. CASE 3 ping-pong shift **PASS**: measured (−8, 4) px per step
    on both backends.
  - CASE 4 shock-quads-customveldrid **PASS**, maxErr 1/255.
  - CASE 1 custom-veldrid **FAIL**, maxErr 140/255, worst at (651,765): expected=(39,195,37,197),
    actual=(169,55,1,198). The equal-depth probe at (578,360) kept the first triangle (LESS, first wins).
  - CASE 1 draw-stage **FAIL**, with the later triangle winning at the probe, as predicted (item 1).

### Case 1 custom-veldrid: cause and fix

The ticket's first hypothesis was that the CPU reference compared float depths while the GPU compares 16-bit ones. It
did not: `CpuReference.RenderWorldTriangles` already stored `QuantizeDepth16` = round(z·65535) and ran LESS on that. The
fault was **how it interpolated depth**: (b0·z0) + (b1·z1) + (b2·z2) with float barycentrics.

- Triangles 0 and 1 of Case 1 both sit at depth 0.5, so window z = 0.5, and 0.5·65535 = 32767.5 is exactly a rounding
  midpoint.
- An ulp of float error in the barycentric sum then rounds the stored depth to 32767 at some pixels and 32768 at
  others, and differently for each triangle, because their barycentrics differ. Where triangle 0 rounded to 32768 and
  triangle 1 to 32767, the reference let the later triangle 1 win.
- The GPU interpolates a constant depth exactly, so every fragment of both triangles stores the same value. They tie
  everywhere, and LESS keeps triangle 0.
- The worst pixel (651,765) traces to world (95.5, −159.5), covered only by triangles 0 and 1. Its expected colour
  (39,195,37,197) is triangle 1's green and the measured (169,55,1,198) is triangle 0's red, which fits: the reference
  had the later triangle winning there, and the GPU had the first. This is a hand trace; the gate run below confirms it.

**Fix:** `CpuReference.InterpolateDepth` computes fragment depth in plane form, z = z0 + b1·(z1 − z0) + b2·(z2 − z0).
That is exact when the vertex depths are equal. It is still stored through `QuantizeDepth16` (UNorm16, like the
original's `DEPTH_COMPONENT16` and Yak2D's R16_UNorm depth attachment) before the LESS test. The window depth is
(clip z / w + 1) / 2 on GL. On Vulkan the vertex shader's `(p.z + p.w) * 0.5` (`WorldTriVeldridStage.cs:49`) gives the
same value. Tests: `QuantisedDepthTie_LaterTriangleNearerInFloatButEqualInUNorm16_IsDropped`,
`MidpointDepth_DifferentlyShapedTrianglesAtHalf_KeepTheFirstAtEveryOverlappingCarePixel` and
`InterpolateDepth_IsExactForEqualVertexDepths_AndPlanarOtherwise`.

Whether a GPU rounds the 32767.5 midpoint up or down does not matter here: every fragment of a constant-depth triangle
gets the same value, so equal depths tie either way.

### Gate run after this fix

The operator runs these from the repo root on a machine with a display:

```
dotnet run --project spikes/YakFit -- --backend gl
dotnet run --project spikes/YakFit -- --backend vulkan
```

Add `--dump-diff <dir>` to get each case's actual and diff PNGs. Pass is RESULT PASS on both, with CASE 1
custom-veldrid at `mismatched=0` (or a count limited to triangle edges, recorded here with the reason).

- OpenGL: _not run yet_
- Vulkan: _not run yet_

## Stage per pass (as measured)

| # | Pass | Stage | Evidence |
|---|---|---|---|
| 1 | BASE level tris | CustomVeldrid (`WorldTriVeldridStage`, `WorldTriangles`) | Case 1: the CustomVeldrid stage keeps the first triangle at equal depth; the draw stage lets the later one win (`LessEqual`), so it is ruled out. |
| 2 | WARP shock quads | CustomVeldrid (`ShockQuads`) | Case 4 PASS 1/255. |
| 3 | ECHO | CustomVeldrid (the `WorldTriangles` pipeline state) | Case 1, as pass 1: all echo triangles are at equal depth, and only `Less` keeps first-wins. |
| 4a | LEVEL combine | CustomShader, `BlendState.Override`, fold in the shader | Case 2 PASS 1/255. |
| 4b | LEVEL wall tris | CustomVeldrid (`WorldTriangles`) | Case 1, as pass 1. |
| 5 | ALT blend | CustomShader, `BlendState.Override`, fold in the shader | Case 3 PASS 0/255. |
| 6 | OFFS warp section | CustomShader, `BlendState.Override`, fold in the shader | The same mechanisms as Cases 2 and 3. |
| 7 | Post-process | CustomShader, `BlendState.Override`, fold in the shader | Case 2 (mirror) PASS 1/255. |

- **Clamp and mirror are done in GLSL.** The stages only get Wrap samplers (item 4). The CLAMP_TO_EDGE uv clamp passes
  in Cases 2, 3 and 4, and the NEAREST MIRRORED_REPEAT texel mirror passes in Case 2.
- **The `YAK2D_TEXTURE_ROWS_BOTTOM_UP` shift sign is confirmed.** Case 3 measured (−8, 4) px per step on both backends
  for a camera move of (+8, +4) world units: content moves left and down, matching the CPU-expected direction, with the
  shift's y negated in top-down terms (item 5).
- **Textures that are MAG NEAREST / MIN LINEAR in the original use `SamplerType.Point`** until Yak2D fixes the sampler
  (item 10).
  - Workaround dropped on Yak2D 1.3.1 (P8a): they use `SamplerType.PointMagLinearMin`.
