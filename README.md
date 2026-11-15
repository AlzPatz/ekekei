# EkEkEi

EkEkEi is "Pixel Peasant - Concept - 2015" (`legacy/altplayground.xyz/index.html:46`): a 2015 JS/WebGL tech demo in
which you move with W/A/S/D through a dark level whose walls are lit only by echoes. This repo ports it
(the original is kept unmodified, read-only, in `legacy/altplayground.xyz/`) to a C# desktop app on
[Yak2D](https://www.nuget.org/packages/Yak2D) 1.3.1. Linux, offline, .NET 10. Silent (no audio code). Version 1.0.0.

## Controls

| Key | Does |
|---|---|
| W / A / S / D (held) | move |
| Left mouse button | "click to play" on the first screen |
| Esc | quits, on every screen (click to play, splash, main) and in fullscreen too |
| F11 | toggles borderless fullscreen (off in check runs, below) |
| F2 | flips between the shipped and the intended look (see "Two looks") |
| Tab | cycles the screens, only with `EKEKEI_DEBUG=1` |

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
in a check run. The keys are in "Controls" above. In a check run the window stays 800×800 and F11 does nothing.

**Drag-resize.** Yak2D up to 1.2.4 stopped drawing while the window was drag-resized; that was fixed in Yak2D 1.2.5 and
this port uses 1.3.1. Whether it still reproduces was not re-checked by this run (it can't be observed headless);
confirm at the gate.

**Two looks.** The shipped look (the default) is what the 2015 site showed: walls lit by the echo only, and no player.
The intended look fixes the original's attribute bug Q1 (`e_graphics.js:649` stores the `aTexCoord` location under
`attribute_aColour`, so the floor-under-echo pass at `:1507-1511` draws nothing), so the echo rings on the floor and
the player circle show; it matches the reference's variant c (`reference/p0/frames-c/` is c-nonoise, compare with
`--variant c-nonoise`). Shipped is the default because the port reproduces what players saw (decision e46ed1a9), and
the player shows only behind the switch (decision 14895ecd). Turn it on with `EKEKEI_INTENDED=1` or `--intended`;
F2 flips it at runtime and doesn't affect play (W/A/S/D and Esc are the only game keys).

## Release

```
bash packaging/publish.sh [outdir]
```

builds the framework-dependent Linux release (no RuntimeIdentifier, not self-contained) into `outdir` (default
`dist/ekekei`), from any working directory. The target machine needs the .NET 10 runtime (package
`dotnet-runtime-10.0`; on Fedora: `sudo dnf install dotnet-runtime-10.0`). The script only empties a folder that is
empty or that it published before (marked by `.ekekei-release`); any other folder is refused with exit 2. Only the
Linux native libraries are kept. The release folder holds the five game files under `assets/`, plus the launcher
`ekekei`, the menu-entry template `ekekei.desktop.in`, `install-desktop.sh` and the icon `ekekei.png`.

- Run the game with `dist/ekekei/ekekei`, from any working directory (it also works through a symlink); the assets
  are found next to the executable.
- `bash dist/ekekei/install-desktop.sh` adds a per-user app-menu entry (`$XDG_DATA_HOME/applications/ekekei.desktop`,
  else `~/.local/share/applications/ekekei.desktop`) for that release folder;
  `bash dist/ekekei/install-desktop.sh --uninstall` removes it. No root needed.
- The menu icon is a placeholder: EkEkEi has no logo of its own, so the csproj links the original's splash image
  `legacy/altplayground.xyz/assets/textures/system/pixelpeasantsplash.png` into the release as `ekekei.png`. Swap the
  `Include` of that item in `src/EkEkEi/EkEkEi.csproj` to change it.
- The version, 1.0.0 (Product "EkEkEi"), comes from `src/EkEkEi/EkEkEi.csproj`.

## Changed from the original

- **Click-to-play text**: the first screen shows a "click to play" line; the splash after it stays blank.
- **Esc quits** the app on every screen (and in fullscreen), as a desktop app needs a way out (decision "Esc quits").
- **Loop cap**: the logic runs at a fixed 1/60 s step with `FixedStepClock`'s 100 ms cap, instead of the original's
  unclamped `requestAnimationFrame` dt.
- **Opaque output**: the post-process writes (rgb·a, 1), so the picture is opaque (Q14), instead of a translucent canvas the browser composited over the black page.
- **No php login**: the site's php login is cut.
- **Silent**: no audio code or packages.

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
