using System.Numerics;
using System.Text.Json;
using Yak2D;
using EkEkEi.Engine;
using EkEkEi.Game;
using EkEkEi.Graphics;
using EkEkEi.Scenes;
using EkEkEi.Tools;
// The port's own types, named explicitly so a same-named yak2d type could never make them ambiguous.
using BitmapFont = EkEkEi.Graphics.BitmapFont;
using GraphicsState = EkEkEi.Graphics.GraphicsState;
using HeldKeys = EkEkEi.Engine.HeldKeys;
using LevelMap = EkEkEi.Geometry.LevelMap;
using TextRenderer = EkEkEi.Graphics.TextRenderer;

namespace EkEkEi;

/// <summary>
/// The yak2d application shell, cut down from runny's RunnyApp: a resizable window titled "EkEkEi", the logic step at
/// a fixed 1/60 s (<see cref="GameLoop"/>, <see cref="StepTime.Fixed"/>), three screens (clicktoplay → splash → main,
/// <see cref="CreateScenes"/>), the scene's draw requests into one draw stage rendered into the 800×800 offscreen
/// target <c>outRT</c> (cleared black), and <see cref="Present"/>: frame capture reads outRT first, then outRT is
/// scaled "sharp bilinear" into a centred square of the window with black bars (<see cref="WindowLayout"/>).
/// Input is the mouse plus W/A/S/D held (<see cref="SampleInput"/>). A released Esc quits (<see cref="EscapeGuard"/>).
/// Tab cycles the scenes only with EKEKEI_DEBUG=1. A released F11 toggles borderless fullscreen
/// (<see cref="NextDisplayState"/>, off in check runs); Esc still quits in fullscreen. No audio. With frame capture on
/// (EKEKEI_SHOT_DIR) the step loop runs at most one fixed step per rendered frame (<see cref="FrameCapture.Lockstep"/>).
/// In a check run (<see cref="WindowSettings.CheckMode"/>) the window stays 800×800; otherwise at start it grows to the
/// largest whole multiple of 800×800 that fits the monitor's usable area. Nothing is remembered between runs.
/// On the main screen the original's render passes 1-4b run each frame into their own targets
/// (<see cref="RenderPipeline"/>, <see cref="QueueRenderPasses"/>), then passes 5-7 (ALT feedback, warp view section,
/// post-process; <see cref="ScreenPasses"/>, <see cref="QueueScreenPasses"/>) draw the game picture into outRT.
/// EKEKEI_NOISE=0 swaps the post-process static for a black 1×1 (<see cref="NoiseSettings"/>).
/// EKEKEI_DUMP_TARGETS writes the pass 1-4b targets at the capture ticks (<see cref="TargetDump"/>).
/// The app starts in the intended look by default (<see cref="IntendedLookSettings"/>,
/// <see cref="RenderPipeline.IntendedLook"/>); EKEKEI_INTENDED=0 or the argument --shipped starts in the shipped look.
/// A released F2 flips it at runtime on any screen.
/// </summary>
public sealed class EkEkEiApp : IApplication
{
    // Asset locations, relative to the current directory (Program.cs sets it to AppContext.BaseDirectory). The csproj
    // links exactly these files under assets/ (AssetOutputTests).
    public const string TextureFolderRoot = "assets";
    public const string FontFolder = "assets/fonts";

    // Texture names under TextureFolderRoot, without extension (yak2d's File asset naming, as runny's TextureTable).
    public const string NoiseTexture = "textures/system/noise";
    public const string ShockTexture = "textures/system/shock";
    public const string FontPageTexture = "fonts/minstrel_28_0";

    // Files read directly, relative to AppContext.BaseDirectory.
    public const string FontFile = "assets/fonts/minstrel_28.fnt";

    /// <summary>The level: the game loads test_03.ekl under the name "test_01" (<c>e_game.js:47</c>, <c>map.js:26</c>).</summary>
    public const string LevelFile = "assets/data/test_03.ekl";

    public const string WindowTitle = "EkEkEi";

    // The window isn't auto-cleared: it is cleared to black so the letterbox bars are black; outRT is cleared black
    // too, which is the whole picture of the splash and main screens.
    private static readonly Colour Black = new(0f, 0f, 0f, 1f);

    private readonly DebugSettings _debug = DebugSettings.FromEnvironment();
    private readonly WindowSettings _window = WindowSettings.FromEnvironment();
    // GameLoop.Tick counts completed fixed steps; tick N is the state after N steps (= reference tick N).
    private readonly CaptureSettings _captureSettings = CaptureSettings.FromEnvironment();
    private readonly FrameCapture _capture;
    // EKEKEI_DUMP_TARGETS: BASE/WARP/ECHO/LEVEL read back at the capture ticks (P8a).
    private readonly TargetDump _dump;
    private readonly EscapeGuard _escapeGuard = new();
    // The JS graphics object's per-step state (pp_time, shockwaves). It outlives a re-made ekCore, so the app owns it:
    // the loop updates it every step and each core triggers into its ShockwaveSystem; the WARP pass draws its quads.
    private readonly GraphicsState _graphics = new();
    // Render passes 1-4b (P8a) into their own targets.
    private RenderPipeline? _pipeline;
    // Render passes 5-7 (P8b): ALT feedback, OFFS, post-process into outRT.
    private ScreenPasses? _screen;
    // EKEKEI_NOISE=0: the post-process samples _black instead of _noise.
    private readonly NoiseSettings _noiseSettings = NoiseSettings.FromEnvironment();

    private SceneManager _scenes = null!;
    private GameLoop _loop = null!;
    private JsonDocument? _level;
    // The last tick drawn by Rendering; in lockstep no step runs while the loop is ahead of it.
    private volatile int _renderedTick;

    private IDrawStage _stage = null!;
    private ICamera2D _camera = null!;
    private TextRenderer? _text;
    private ITexture _noise = null!;
    // A black 1×1, bound in place of noise.png with EKEKEI_NOISE=0 (P0b's variant b).
    private ITexture _black = null!;
    private ITexture _shock = null!;
    // outRT (800x800, Point sampler) is copied nearest-pixel into _prescaled (800N x 800N, Linear sampler), and
    // _prescaled is copied bilinear into the centred square _letterbox viewport of the window: "sharp bilinear". The
    // sampler used by a Copy is the source's.
    private IRenderTarget _outRT = null!;
    private IRenderTarget _prescaled = null!;
    private IViewport _letterbox = null!;
    private WindowLayout _layout = WindowLayout.Fit((int)CoordinateHelper.Width, (int)CoordinateHelper.Height);
    // Set when the swapchain is re-created (or resources are made), so PreDrawing rebuilds the viewport.
    private bool _layoutStale;
    // The default size is applied once; a repeated CreateResources must not undo a size the user has chosen since.
    private bool _defaultSizeApplied;

    // On by default (off with EKEKEI_INTENDED=0 / --shipped at start), F2 flips it (copied onto RenderPipeline.IntendedLook each frame).
    private bool _intendedLook;

    public EkEkEiApp()
        : this(Array.Empty<string>())
    {
    }

    /// <summary>The app with the command-line <paramref name="args"/> (read for <see cref="IntendedLookSettings.ShippedFlag"/> and <see cref="IntendedLookSettings.Flag"/>).</summary>
    public EkEkEiApp(IReadOnlyList<string> args)
    {
        _capture = new FrameCapture(_captureSettings);
        _dump = new TargetDump(TargetDumpSettings.FromEnvironment(), _captureSettings);
        _intendedLook = IntendedLookSettings.FromEnvironment(args).Enabled;
    }

    /// <summary>The intended look is on (<see cref="IntendedLookSettings"/>, F2); true by default (false is the shipped look).</summary>
    public bool IntendedLook => _intendedLook;

    /// <summary>The render passes 1-4b (after <see cref="CreateResources"/>).</summary>
    public RenderPipeline? Pipeline => _pipeline;

    /// <summary>The screens (after <see cref="OnStartup"/>); the tests drive them to each screen.</summary>
    internal SceneManager Scenes => _scenes;

    /// <summary>The level JSON (after <see cref="OnStartup"/>).</summary>
    public JsonDocument? Level => _level;

    /// <summary>The render passes 5-7 (after <see cref="CreateResources"/>).</summary>
    public ScreenPasses? Screen => _screen;

    /// <summary>noise.png (after <see cref="CreateResources"/>), the post-process static.</summary>
    public ITexture NoiseTextureHandle => _noise;

    /// <summary>shock.png, premultiplied (after <see cref="CreateResources"/>), sampled by the WARP pass.</summary>
    public ITexture ShockTextureHandle => _shock;

    public StartupConfig Configure() => CreateStartupConfig(_captureSettings);

    // Static so StartupConfigTests can check it without a window.
    public static StartupConfig CreateStartupConfig(CaptureSettings capture) => new()
    {
        // Do not remove the update-period settings below. With them left at their C# defaults, yak2d calls Update
        // with timeSinceLastUpdateSeconds = 0 every time, FixedStepClock.Advance(0) returns 0 steps and nothing runs.
        // A fixed 1/60 s period gives dt = 1/60 per Update, exactly one step. EkEkEi always runs the fixed step.
        UpdatePeriodType = UpdatePeriod.Fixed,
        FixedOrSmallestUpdateTimeStepInSeconds = 1f / 60f,
        ProcessFractionalUpdatesBeforeDraw = false,
        RequireAtleastOneUpdatePerDraw = false,
        // Vsync off while capturing: lockstep ties each step to a presented frame, and GNOME throttles the present of
        // a hidden or occluded window to 1 Hz, so a vsynced capture crawls at 1 step/s.
        SyncToVerticalBlank = !capture.Enabled,
        FpsCalculationUpdatePeriod = 1f,
        WindowTitle = WindowTitle,
        WindowWidth = (int)CoordinateHelper.Width,
        WindowHeight = (int)CoordinateHelper.Height,
        // The start size stays 800x800; CreateResources grows it to the default size outside check runs.
        WindowIsResizable = true,
        TextureFolderRootName = TextureFolderRoot,
        FontFolder = FontFolder,
    };

    /// <summary>
    /// The three screens in Tab order, clicktoplay first (current at start): clicktoplay → splash on a left release,
    /// splash → main after 61 updates. <paramref name="coreFactory"/> makes main's <see cref="EkCore"/> on each Enter
    /// (none: main runs no game logic).
    /// </summary>
    public static IReadOnlyList<IScene> CreateScenes(StepTime? time = null, Func<EkCore>? coreFactory = null)
    {
        var main = new MainScene(coreFactory);
        var splash = new SplashScene(main, time);
        var click = new ClickToPlayScene(splash);
        return [click, splash, main];
    }

    /// <summary>The level file under <paramref name="baseDirectory"/>, parsed as JSON (<c>map.js:26</c>, JSON.parse).</summary>
    public static JsonDocument LoadLevel(string baseDirectory) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(baseDirectory, LevelFile.Replace('/', Path.DirectorySeparatorChar))));

    public void OnStartup()
    {
        var time = StepTime.Fixed;
        // The level is loaded first: main's core (ekCore.initialise at the switch to main) builds its map from it.
        JsonDocument level = LoadLevel(AppContext.BaseDirectory);
        _level = level;
        _scenes = new SceneManager(CreateScenes(time, () => new EkCore(LevelMap.Load(level.RootElement), _graphics.Shockwaves)));
        var input = new StepInput(AutoclickSettings.FromEnvironment().Ticks, InputScriptSettings.FromEnvironment().Events);
        // While a listed tick awaits its read-back no step runs, so tick_N.png is the state after step N. In capture
        // runs (lockstep) no step runs either while the last completed step has not been rendered.
        _loop = new GameLoop(
            _scenes, input, _capture.OnTick,
            () => _capture.AwaitingRender || (_capture.Lockstep && _renderedTick < _loop.Tick),
            time,
            _graphics);
    }

    /// <summary>
    /// One update's input: the mouse button fields come from yak2d's per-update flags (<see cref="StepInput"/> latches
    /// the edges between steps); the real mouse is mapped from window pixels to game pixels through the letterbox, and a
    /// pointer in a black bar is "not over the window"; <see cref="FrameInput.Keys"/> are W/A/S/D held now.
    /// </summary>
    public static FrameInput SampleInput(IInput input, WindowLayout layout)
    {
        var (game, inside) = layout.WindowToGame(input.MousePosition);
        return new FrameInput(
            LeftPressed: input.WasMousePressedThisFrame(MouseButton.Left),
            LeftReleased: input.WasMouseReleasedThisFrame(MouseButton.Left),
            LeftHeld: input.IsMouseCurrentlyPressed(MouseButton.Left),
            RightPressed: input.WasMousePressedThisFrame(MouseButton.Right),
            RightReleased: input.WasMouseReleasedThisFrame(MouseButton.Right),
            RightHeld: input.IsMouseCurrentlyPressed(MouseButton.Right),
            MousePosition: game,
            MouseOverWindow: input.IsMouseOverWindow && inside,
            Keys: HeldKeysNow(input));
    }

    /// <summary>W/A/S/D currently down (ek_core.js:55-73 reads keyCodes 87, 65, 83, 68 every main frame).</summary>
    public static HeldKeys HeldKeysNow(IInput input)
    {
        var keys = HeldKeys.None;
        if (input.IsKeyCurrentlyPressed(KeyCode.W))
        {
            keys |= HeldKeys.W;
        }

        if (input.IsKeyCurrentlyPressed(KeyCode.A))
        {
            keys |= HeldKeys.A;
        }

        if (input.IsKeyCurrentlyPressed(KeyCode.S))
        {
            keys |= HeldKeys.S;
        }

        if (input.IsKeyCurrentlyPressed(KeyCode.D))
        {
            keys |= HeldKeys.D;
        }

        return keys;
    }

    public bool CreateResources(IServices services)
    {
        var surfaces = services.Surfaces;
        // noise.png and shock.png are MAG NEAREST / MIN LINEAR in the original (e_graphics.js:790-795, :800-805):
        // SamplerType.PointMagLinearMin. Yak2D 1.3.0 crashed creating surfaces with it (spikes/YakFit/FIT.md item 10);
        // 1.3.1 fixed GpuSurfaceFactory.CreateGpuSurfaceFromTexture, so the Point workaround is gone.
        // noise is the post-process static (pass 7, ScreenPasses); its MIRRORED_REPEAT is done in the shader.
        _noise = surfaces.LoadTexture(NoiseTexture, AssetSourceEnum.File, ImageFormat.PNG, SamplerType.PointMagLinearMin, false);
        // EKEKEI_NOISE=0 binds this black 1×1 instead (only its .r is read: every static lookup gives 0).
        _black = surfaces.CreateRgbaFromData(1, 1, new[] { new Vector4(0f, 0f, 0f, 1f) }, SamplerType.Point, false);
        // shock.png is sampled by the WARP pass. The original uploads it with UNPACK_PREMULTIPLY_ALPHA_WEBGL
        // (e_graphics.js:461) and blends with SRC_ALPHA on top, so its rgb is multiplied by a before upload (FIT.md
        // item 6; a no-op where a = 255). LoadTextureColourData gives row 0 at the top and CreateRgbaFromData takes it so.
        _shock = CreatePremultipliedTexture(surfaces, ShockTexture, SamplerType.PointMagLinearMin);
        // The minstrel_28 page, drawn as textured quads by TextRenderer from the parsed .fnt.
        var fontPage = surfaces.LoadTexture(FontPageTexture, AssetSourceEnum.File, ImageFormat.PNG, SamplerType.Linear, false);
        var font = BitmapFont.Load(
            ClickToPlayScene.FontName, ClickToPlayScene.FontSize,
            Path.Combine(AppContext.BaseDirectory, FontFile.Replace('/', Path.DirectorySeparatorChar)));
        _text = new TextRenderer(font, fontPage);

        _stage = services.Stages.CreateDrawStage(true, BlendState.Alpha);
        // Virtual resolution 800x800, zoom 1, focus at the origin: yak2d screen space is the 800x800 picture.
        _camera = services.Cameras.CreateCamera2D((uint)CoordinateHelper.Width, (uint)CoordinateHelper.Height, 1f);
        services.Cameras.SetCamera2DFocusAndZoom(_camera, Vector2.Zero, 1f);
        _outRT = surfaces.CreateRenderTarget(
            (uint)CoordinateHelper.Width, (uint)CoordinateHelper.Height, false, SamplerType.Point, 1);
        _prescaled = surfaces.CreateRenderTarget(
            (uint)_layout.IntermediateWidth, (uint)_layout.IntermediateHeight, false, SamplerType.Linear, 1);
        _letterbox = services.Stages.CreateViewport((uint)_layout.X, (uint)_layout.Y, (uint)_layout.W, (uint)_layout.H);
        _capture.CreateResources(services);
        _pipeline = RenderPipeline.Create(services, _shock);
        _screen = ScreenPasses.Create(services);
        _dump.CreateResources(services);
        _layoutStale = true;

        // Default size: the largest whole multiple of 800x800 that fits the monitor's usable area, once, never in a
        // check run. If the monitor can't be queried the window stays 800x800. Nothing is written to disk.
        if (!_window.CheckMode && !_defaultSizeApplied)
        {
            _defaultSizeApplied = true;
            SetMinimumWindowSize();
            var display = services.Display;
            var bounds = UsableBoundsForWindow(
                display.WindowPositionX,
                display.WindowPositionY,
                (int)display.WindowResolutionWidth,
                (int)display.WindowResolutionHeight);
            if (bounds is { } b)
            {
                var n = WindowLayout.DefaultScale(b.W, b.H);
                var w = (int)CoordinateHelper.Width * n;
                var h = (int)CoordinateHelper.Height * n;
                display.SetWindowResolution((uint)w, (uint)h);
                // Under Wayland the compositor may ignore the position.
                display.WindowPositionX = b.X + ((b.W - w) / 2);
                display.WindowPositionY = b.Y + ((b.H - h) / 2);
            }
        }

        if (!_scenes.Started)
        {
            _scenes.Start();
        }

        return true;
    }

    /// <summary>
    /// A texture file under the texture root, read with LoadTextureColourData (row 0 at the top on every backend since
    /// Yak2D 1.3.0), its rgb multiplied by a (<see cref="TrianglePassMath.Premultiply"/>), and made with
    /// CreateRgbaFromData (which takes row 0 at the top), no mipmaps.
    /// </summary>
    private static ITexture CreatePremultipliedTexture(ISurfaces surfaces, string name, SamplerType sampler)
    {
        var data = surfaces.LoadTextureColourData(name, AssetSourceEnum.File, ImageFormat.PNG);
        TrianglePassMath.Premultiply(data.Pixels);
        return surfaces.CreateRgbaFromData(data.Width, data.Height, data.Pixels, sampler, false);
    }

    /// <summary>
    /// Sets the SDL window's minimum size to <see cref="WindowLayout.MinWindowWidth"/>×<see cref="WindowLayout.MinWindowHeight"/>
    /// (400×400) in SDL window units (yak2d has no window-size API). SDL numbers windows from 1 and this app has one, so
    /// the first non-null window for ids 1..8 is used. Any failure is silent: the game then runs without a minimum.
    /// </summary>
    private static unsafe void SetMinimumWindowSize()
    {
        try
        {
            var sdl = global::Silk.NET.SDL.SdlProvider.SDL.Value;
            for (uint id = 1; id <= 8; id++)
            {
                var window = sdl.GetWindowFromID(id);
                if (window != null)
                {
                    sdl.SetWindowMinimumSize(window, WindowLayout.MinWindowWidth, WindowLayout.MinWindowHeight);
                    return;
                }
            }
        }
        catch
        {
            // Silent by design: no minimum size.
        }
    }

    /// <summary>
    /// The usable area of the monitor holding the window's centre, else display 0, from SDL (yak2d has no monitor API),
    /// clamped to that monitor's bounds by <see cref="WindowLayout.ClampToDisplay"/>. Any failure gives null.
    /// </summary>
    private static (int X, int Y, int W, int H)? UsableBoundsForWindow(int windowX, int windowY, int windowW, int windowH)
    {
        try
        {
            var sdl = global::Silk.NET.SDL.SdlProvider.SDL.Value;
            var count = sdl.GetNumVideoDisplays();
            if (count < 1)
            {
                return null;
            }

            var cx = windowX + (windowW / 2);
            var cy = windowY + (windowH / 2);
            var chosen = 0;
            for (var i = 0; i < count; i++)
            {
                var rect = default(global::Silk.NET.Maths.Rectangle<int>);
                if (sdl.GetDisplayBounds(i, ref rect) == 0
                    && cx >= rect.Origin.X && cx < rect.Origin.X + rect.Size.X
                    && cy >= rect.Origin.Y && cy < rect.Origin.Y + rect.Size.Y)
                {
                    chosen = i;
                    break;
                }
            }

            var usable = default(global::Silk.NET.Maths.Rectangle<int>);
            if (sdl.GetDisplayUsableBounds(chosen, ref usable) != 0)
            {
                return null;
            }

            var bounds = default(global::Silk.NET.Maths.Rectangle<int>);
            if (sdl.GetDisplayBounds(chosen, ref bounds) != 0)
            {
                return null;
            }

            return WindowLayout.ClampToDisplay(
                (usable.Origin.X, usable.Origin.Y, usable.Size.X, usable.Size.Y),
                (bounds.Origin.X, bounds.Origin.Y, bounds.Size.X, bounds.Size.Y));
        }
        catch
        {
            return null;
        }
    }

    public void ProcessMessage(FrameworkMessage msg, IServices services)
    {
        // yak2d resizes the swapchain itself after a resize; rebuild the letterbox for it.
        if (msg == FrameworkMessage.SwapChainFramebufferReCreated)
        {
            _layoutStale = true;
        }
    }

    /// <summary>
    /// The fullscreen key, adapted from runny's RunnyApp.NextDisplayState with F11 only (no Alt+Enter; Esc quits here
    /// instead of leaving fullscreen): F11 released toggles between borderless fullscreen and
    /// <see cref="DisplayState.Normal"/>. No F11 release, or a check run, gives null (no change). Exclusive fullscreen
    /// is never chosen.
    /// </summary>
    public static DisplayState? NextDisplayState(DisplayState current, bool f11Released, bool checkMode)
    {
        if (checkMode || !f11Released)
        {
            return null;
        }

        return current == DisplayState.BorderlessFullScreen ? DisplayState.Normal : DisplayState.BorderlessFullScreen;
    }

    public bool Update(IServices services, float timeSinceLastUpdateSeconds)
    {
        var input = services.Input;

        // Whole fixed steps; see GameLoop.
        _loop.Frame(timeSinceLastUpdateSeconds, SampleInput(input, _layout));

        // Debug: cycle scenes (EKEKEI_DEBUG=1 only).
        if (_debug.Enabled && input.WasKeyReleasedThisFrame(KeyCode.Tab))
        {
            _scenes.Cycle();
        }

        // F2 flips the intended look on any screen (not a game key: only W/A/S/D and Esc are).
        if (input.WasKeyReleasedThisFrame(KeyCode.F2))
        {
            _intendedLook = !_intendedLook;
        }

        // F11 toggles borderless fullscreen (off in check runs). Display is only read on an F11 release.
        if (input.WasKeyReleasedThisFrame(KeyCode.F11)
            && NextDisplayState(services.Display.DisplayState, true, _window.CheckMode) is { } state)
        {
            services.Display.SetDisplayState(state);
        }

        // Esc quits on its release (decision: "Esc quits"), in every screen and in fullscreen too, so unlike runny
        // Esc never just leaves fullscreen. False ends the yak2d loop.
        if (_escapeGuard.RequestsQuit(
                input.WasKeyPressedThisFrame(KeyCode.Escape), input.WasKeyReleasedThisFrame(KeyCode.Escape)))
        {
            return false;
        }

        // Also false once the last capture is written and EKEKEI_SHOT_EXIT=1 (and every target dump is written).
        return !(_capture.ExitRequested && _dump.Idle);
    }

    public void PreDrawing(IServices services, float timeSinceLastDrawSeconds, float timeSinceLastUpdateSeconds)
    {
        // Refit the letterbox when the window size changed or the swapchain was re-created; the prescale target is
        // rebuilt only when its whole-number multiple N changes. The camera and outRT stay 800x800.
        var w = (int)services.Display.WindowResolutionWidth;
        var h = (int)services.Display.WindowResolutionHeight;
        if (_layoutStale || w != _layout.WindowWidth || h != _layout.WindowHeight)
        {
            var next = WindowLayout.Fit(w, h);
            services.Stages.DestroyViewport(_letterbox);
            _letterbox = services.Stages.CreateViewport((uint)next.X, (uint)next.Y, (uint)next.W, (uint)next.H);
            if (next.N != _layout.N)
            {
                services.Surfaces.DestroySurface(_prescaled);
                _prescaled = services.Surfaces.CreateRenderTarget(
                    (uint)next.IntermediateWidth, (uint)next.IntermediateHeight, false, SamplerType.Linear, 1);
            }

            _layout = next;
            _layoutStale = false;
        }

        PreDrawScreenPasses(services.Stages, _scenes.Current, _screen, _loop.Tick, _graphics);
    }

    /// <summary>
    /// On the main screen with a game core only: the frame's ALT pass for step <paramref name="tick"/> with the camera
    /// (core.CameraX/Y) and the post-process time <see cref="GraphicsState.PpTime"/> (<see cref="ScreenPasses.PreDrawing"/>).
    /// Nothing on other screens, so the feedback only advances on frames that also queue <see cref="QueueScreenPasses"/>.
    /// </summary>
    public static void PreDrawScreenPasses(
        IStages stages, IScene current, ScreenPasses? screen, int tick, GraphicsState graphics)
    {
        if (screen is null || current is not MainScene { Core: { } core })
        {
            return;
        }

        screen.PreDrawing(stages, tick, core.CameraX, core.CameraY, graphics.PpTime);
    }

    public void Drawing(
        IDrawing drawing,
        IFps fps,
        IInput input,
        ICoordinateTransforms transforms,
        float timeSinceLastDrawSeconds,
        float timeSinceLastUpdateSeconds)
    {
        // The current scene draws into the stage every frame (clicktoplay: its one line; splash and main: nothing).
        _scenes.Current.Draw(new SceneDrawContext(drawing, _stage, _text));
    }

    public void Rendering(IRenderQueue queue, IRenderTarget windowRenderTarget)
    {
        // This frame shows the state after the loop's current tick.
        _renderedTick = _loop.Tick;
        queue.ClearColour(_outRT, Black);
        queue.ClearDepth(_outRT);
        queue.Draw(_stage, _camera, _outRT);
        if (_pipeline is not null)
        {
            _pipeline.IntendedLook = _intendedLook;
        }

        QueueRenderPasses(queue, _scenes.Current, _pipeline, _graphics.Shockwaves, _dump, _capture.PendingTicks);
        QueueScreenPasses(queue, _scenes.Current, _pipeline, _screen, _noiseSettings.Enabled ? _noise : _black, _outRT);
        Present(queue, _capture, _outRT, _prescaled, _letterbox, windowRenderTarget);
    }

    /// <summary>
    /// The original's <c>render</c> passes 1-4b (<see cref="RenderPipeline"/>), only on the main screen with a game core
    /// (camera = core.CameraX/Y), then the render-target dump of <paramref name="pendingTicks"/> (the capture ticks of
    /// this frame, before <see cref="Present"/> takes them). Nothing on other screens. These targets reach the window only
    /// through passes 5-7 (<see cref="QueueScreenPasses"/>), and there is no visible player in the shipped look.
    /// </summary>
    public static void QueueRenderPasses(
        IRenderQueue queue, IScene current, RenderPipeline? pipeline, ShockwaveSystem shockwaves, TargetDump dump,
        IReadOnlyList<int> pendingTicks)
    {
        if (pipeline is null || current is not MainScene { Core: { } core })
        {
            return;
        }

        pipeline.Queue(queue, core, shockwaves);
        dump.Rendering(queue, pipeline, pendingTicks);
    }

    /// <summary>
    /// The original's <c>render</c> passes 5-7 (<see cref="ScreenPasses"/>) after passes 1-4b and before
    /// <see cref="Present"/>, only on the main screen with a game core: ALT feedback from the pipeline's LEVEL, the warp
    /// view section with its WARP, and the post-process with <paramref name="noise"/> (noise.png, or the black 1×1 with
    /// EKEKEI_NOISE=0) into the 800×800 <paramref name="outRT"/>, so capture and the sharp-bilinear present read the
    /// finished picture unchanged. Nothing on other screens.
    /// </summary>
    public static void QueueScreenPasses(
        IRenderQueue queue, IScene current, RenderPipeline? pipeline, ScreenPasses? screen, ITexture noise,
        IRenderTarget outRT)
    {
        if (pipeline is null || screen is null || current is not MainScene { Core: { } })
        {
            return;
        }

        screen.Queue(queue, pipeline.Level, pipeline.Warp, noise, outRT);
    }

    /// <summary>
    /// The end of every frame, as runny's: capture reads the 800×800 <paramref name="outRT"/> first, before any window
    /// copy, so shots are 800×800 whatever the window size; then the window is cleared black (the bars), outRT is copied
    /// nearest-pixel into <paramref name="prescaled"/> (outRT's Point sampler: 800N×800N), and prescaled is copied
    /// bilinear (its Linear sampler) into the centred square <paramref name="letterbox"/> viewport of the window. Static
    /// so the capture wiring can be tested with fakes (CaptureWiringTests).
    /// </summary>
    public static void Present(
        IRenderQueue queue,
        FrameCapture capture,
        IRenderTarget outRT,
        IRenderTarget prescaled,
        IViewport letterbox,
        IRenderTarget window)
    {
        capture.Rendering(queue, outRT);
        queue.ClearColour(window, Black);
        queue.Copy(outRT, prescaled);
        queue.SetViewport(letterbox);
        queue.Copy(prescaled, window);
        queue.RemoveViewport();
    }

    public void Shutdown()
    {
        _level?.Dispose();
        _level = null;
    }
}
