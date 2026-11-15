# EkEkEi

A port of the 2015 JS/WebGL tech demo EkEkEi (kept unmodified, read-only, in `legacy/altplayground.xyz/`) to a C#
desktop app on [Yak2D](https://www.nuget.org/packages/Yak2D) 1.3.1. Linux, offline, .NET 10. Silent (no audio code).

## Build, test, run

From the repo root:

```
dotnet test EkEkEi.slnx -p:NuGetAudit=false
dotnet run --project src/EkEkEi
```

Every package comes from the local NuGet cache. The app links its five assets from `legacy/` into the build output
under `assets/` (`noise.png`, `shock.png`, `test_03.ekl`, `minstrel_28.fnt`, `minstrel_28_0.png`); nothing is copied
into the repo.

The app opens an 800×800 window: "click to play" → a left click → a blank splash of about 1 s (61 steps) → the black
main screen. **Esc quits.** The window is resizable (minimum 400×400); the 800×800 picture is scaled "sharp bilinear"
(a nearest-pixel copy to the largest whole multiple that fits, then a bilinear copy into a centred square, black bars
on the extra axis). At start the window grows to the largest whole multiple of 800×800 that fits the monitor, except
in a check run. The keys are W/A/S/D (held), the left mouse button, Esc, F2 (flips the look, below), and Tab with `EKEKEI_DEBUG=1`.

**Two looks.** The shipped look (the default) is what the 2015 site showed: walls lit by the echo only, and no player.
The intended look fixes the original's attribute bug Q1 (`e_graphics.js:649` stores the `aTexCoord` location under
`attribute_aColour`, so the floor-under-echo pass at `:1507-1511` draws nothing), so the echo rings on the floor and
the player circle show; it matches the reference's variant c (`reference/p0/frames-c/` is c-nonoise, compare with
`--variant c-nonoise`). Shipped is the default because the port reproduces what players saw (decision e46ed1a9), and
the player shows only behind the switch (decision 14895ecd). Turn it on with `EKEKEI_INTENDED=1` or `--intended`;
F2 flips it at runtime and doesn't affect play (W/A/S/D and Esc are the only game keys).

## Switches

Environment variables, read once at start. Any `EKEKEI_SHOT_*`, `EKEKEI_INPUT_SCRIPT` or `EKEKEI_AUTOCLICK_TICKS`
makes a check run (the window stays 800×800).

| Variable | Meaning |
|---|---|
| `EKEKEI_SHOT_DIR` | Frame capture on: writes `<dir>/tick_<N>.png`, the 800×800 picture after N fixed steps. With capture on the loop runs at most one step per rendered frame, and vsync is off. |
| `EKEKEI_SHOT_TICKS` | Comma-separated steps to capture (bad entries ignored). |
| `EKEKEI_SHOT_EXIT` | `1`: exit after the last listed capture is written. |
| `EKEKEI_INPUT_SCRIPT` | Scripted input, comma-separated `tick:press`, `tick:release` (left button), `tick:move=X/Y` (game pixels, top-left), `tick:keydown=K` and `tick:keyup=K` with K one of W, A, S, D. Example: `33:release,95:keydown=W,155:keyup=W`. Bad entries are ignored. |
| `EKEKEI_AUTOCLICK_TICKS` | Comma-separated steps on which a left release is reported at the picture centre. |
| `EKEKEI_DEBUG` | Exactly `1`: Tab cycles the screens (clicktoplay → splash → main). |
| `EKEKEI_NOISE` | Exactly `0`: the post-process static is off (a black 1×1 texture is bound in place of `noise.png`), as the reference's noise-off variant b (`reference/p0/frames-b/`). Anything else keeps the static on. |
| `EKEKEI_INTENDED` | Exactly `1`: start in the intended look (see "Two looks"). The command-line option `--intended` does the same (`dotnet run --project src/EkEkEi -- --intended`). Anything else starts in the shipped look; F2 flips it at runtime. |
| `EKEKEI_DUMP_TARGETS` | A directory: at each `EKEKEI_SHOT_TICKS` step on the main screen, also writes the render targets BASE, WARP, ECHO and LEVEL as raw RGBA `<dir>/<TARGET>_tick_<N>.png` (alpha kept, top row = GL's top row). Needs `EKEKEI_SHOT_DIR` and `EKEKEI_SHOT_TICKS`; `EKEKEI_SHOT_EXIT` waits for these files too. |

## Step numbering

The step is a fixed 1/60 s. Step N is reference tick N in `reference/p0/` (both count completed frames): the
reference's click is released on step 33 (`tickOfRelease`), the splash runs steps 34–94 (61 updates), and main frame
f is step f + 95 (main f0 = step 95). So the P0b `W` route (W held f0–f59) is
`EKEKEI_INPUT_SCRIPT=33:release,95:keydown=W,155:keyup=W`. The `clicktoplay` shot is tick 31 and the `splash` shot
(splash update 30) is tick 63.

## Frame compare

`tools/frame_compare.py` (Python 3 + Pillow, run with `python3 -I`) reads `reference/p0/manifest.json`:

```
python3 -I tools/frame_compare.py --ticks reference/p0 W        # EKEKEI_SHOT_TICKS for a route's shots
python3 -I tools/frame_compare.py --script reference/p0 W       # EKEKEI_INPUT_SCRIPT for a route
python3 -I tools/frame_compare.py reference/p0 /tmp/shots --route W --variant b [--limits FILE]
```

Example capture of the W route's shots:

```
EKEKEI_SHOT_DIR=/tmp/shots EKEKEI_SHOT_EXIT=1 \
EKEKEI_SHOT_TICKS=$(python3 -I tools/frame_compare.py --ticks reference/p0 W) \
EKEKEI_INPUT_SCRIPT=$(python3 -I tools/frame_compare.py --script reference/p0 W) \
dotnet run --project src/EkEkEi
```

The compare prints each shot's mean absolute difference (0–255 over R, G, B) against `tick_<N>.png`. `--limits` is a
JSON object keyed by shot name plus an optional `"mean"`; a breach or a missing PNG prints FAIL and exits 1.

Render-target compare (P8a): capture with `EKEKEI_DUMP_TARGETS=/tmp/dumps` as well, then

```
python3 -I tools/frame_compare.py --targets <reference asset root> /tmp/dumps --route spawn --variant b
```

For each shot with `targets` it compares `<TARGET>_tick_<N>.png` with the asset's dump for BASE, WARP, ECHO and LEVEL
on all four channels: BASE and LEVEL over the view window [256, 1056)², ECHO over [128, 528)², WARP whole. It prints
the share of pixels within ±2/255 and the max error per target, and FAILs a target below 99 %.
