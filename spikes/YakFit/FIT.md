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
   (`WorldTriVeldridStage`). Case 1 runs both stages and prints which triangle kept the overlap for each. Only the gate
   run can say which stage passes.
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
9. **Unverified offline:**
   - **Runtime GLSL compilation.** The CustomVeldrid stage compiles GLSL at run time through `NeoVeldrid.SPIRV`'s
     `CreateFromSpirv`. Yak2D.Graphics references NeoVeldrid.SPIRV 1.2.1, which should reach the app transitively.
   - **Readback format.** The surface-copy staging texture takes the swapchain's pixel format
     (`SurfaceCopyStageModel.cs:149-158`). An sRGB format on either backend would show up as a large maxErr in every case.
   - **Target size.** The 1312² render target size is unverified.

   The gate run settles all three.

## Tolerance and what the reference leaves out

Each readback is compared with `CpuReference` on all four channels within ±1/255 (`CpuReference.Tolerance`).

The reference skips two kinds of pixel, and every report line shows how many as `skipped=`:

- pixel centres closer than 1/64 px to a triangle edge, where the coverage may go either way;
- NEAREST lookups within 1/1024 texel of a texel boundary.

Both margins are provisional. They come from GPU snapping precision, not from a measured run. The Case 1 overlap line
and the Case 3 displacement line are reported separately from the image compare. The displacement line counts toward
the exit code.

Case 1's draw-stage variant is expected to FAIL (items 1 and 2), and it counts toward the exit code. Whether that FAIL
should count is an open question for the gate: it shows that the draw stage does not fit, so it could be reported as
informational instead.

## GPU results

**Pending: the gate run.** The run that built this spike has no display, so no case has been run on a GPU. Nothing in
this note claims a PASS or an error figure. The operator (or a side chat) runs these from the repo root on a machine with
a display:

```
dotnet run --project spikes/YakFit -- --backend gl
dotnet run --project spikes/YakFit -- --backend vulkan
```

Paste both outputs here. Each output contains the `YakFit requested=… actual=…` line, every `CASE …` line with its
`maxErr`, and `RESULT`.

Then fill in the stage named for Case 1. If a case misses ±1/255, record its measured `maxErr` and worst pixel here and
leave it as FAIL.

- OpenGL: _not run yet_
- Vulkan: _not run yet_
