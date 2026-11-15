using System.Collections;
using System.Reflection;
using Yak2D;
using EkEkEi.Engine;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// The capture and input-script wiring, after runny's CaptureWiringTests: EKEKEI_SHOT_DIR/EKEKEI_SHOT_TICKS turn capture
/// on, the read-back stage is 800×800, and at the end of a frame (<see cref="EkEkEiApp.Present"/>) capture reads outRT
/// before any window copy, whatever the window size; EKEKEI_INPUT_SCRIPT holds W for exactly N steps. yak2d is replaced
/// by <see cref="DispatchProxy"/> fakes that record calls; nothing touches a GPU.
/// </summary>
public class CaptureWiringTests
{
    private static readonly string[] WindowSequence = new[] { "ClearColour", "Copy", "SetViewport", "Copy", "RemoveViewport" };

    [Fact]
    public void CaptureSettings_ShotDirAndTicks_TurnCaptureOn()
    {
        var s = CaptureSettings.Parse(new Hashtable
        {
            ["EKEKEI_SHOT_DIR"] = "/tmp/shots",
            ["EKEKEI_SHOT_TICKS"] = "95, 31,bad,63,-2",
            ["EKEKEI_SHOT_EXIT"] = "1",
        });

        Assert.True(s.Enabled);
        Assert.Equal("/tmp/shots", s.Directory);
        Assert.Equal(new[] { 31, 63, 95 }, s.Ticks);
        Assert.True(s.ExitAfterLast);
        Assert.Equal(("EKEKEI_SHOT_DIR", "EKEKEI_SHOT_TICKS", "EKEKEI_SHOT_EXIT"),
            (CaptureSettings.DirKey, CaptureSettings.TicksKey, CaptureSettings.ExitKey));
    }

    [Fact]
    public void CaptureSettings_WithoutShotDir_IsOff()
    {
        var s = CaptureSettings.Parse(new Hashtable { ["EKEKEI_SHOT_TICKS"] = "1,2" });

        Assert.False(s.Enabled);
        Assert.Empty(s.Ticks);
        Assert.False(new FrameCapture(s).Lockstep);
    }

    [Fact]
    public void CheckMode_IsAnyEkekeiCheckSwitch()
    {
        Assert.False(WindowSettings.Parse(new Hashtable()).CheckMode);
        Assert.False(WindowSettings.Parse(new Hashtable { ["EKEKEI_DEBUG"] = "1" }).CheckMode);
        foreach (var key in new[] { "EKEKEI_SHOT_DIR", "EKEKEI_SHOT_TICKS", "EKEKEI_SHOT_EXIT", "EKEKEI_INPUT_SCRIPT", "EKEKEI_AUTOCLICK_TICKS" })
        {
            Assert.True(WindowSettings.Parse(new Hashtable { [key] = "1" }).CheckMode, key);
        }
    }

    [Fact]
    public void AutoclickSettings_ReadsEkekeiAutoclickTicks()
    {
        Assert.Equal("EKEKEI_AUTOCLICK_TICKS", AutoclickSettings.TicksKey);
        Assert.Equal(new[] { 2, 33 }, AutoclickSettings.Parse(new Hashtable { ["EKEKEI_AUTOCLICK_TICKS"] = "33,x,2" }).Ticks);
    }

    [Fact]
    public void FrameCapture_RequestsAn800x800ReadBackStage()
    {
        var dir = TempDir();
        try
        {
            var (services, stages) = FakeServices.Create();
            var capture = new FrameCapture(CaptureSettings.Parse(new Hashtable
            {
                ["EKEKEI_SHOT_DIR"] = dir,
                ["EKEKEI_SHOT_TICKS"] = "1",
            }));

            capture.CreateResources(services);

            Assert.Single(stages.CopyStageSizes);
            Assert.Equal(((uint)CoordinateHelper.Width, (uint)CoordinateHelper.Height), stages.CopyStageSizes[0]);
            Assert.Equal((800u, 800u), stages.CopyStageSizes[0]);
            Assert.True(capture.Lockstep);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public void Present_CaptureReadsOutRT_BeforeTheWindowCopies_WhateverTheLayout()
    {
        var small = RunPresent(800, 800, captureOn: true);
        var large = RunPresent(1920, 1080, captureOn: true);

        foreach (var run in new[] { small, large })
        {
            var names = run.Queue.Calls.Select(c => c.Method).ToArray();
            Assert.Equal(new[] { "CopySurfaceData" }.Concat(WindowSequence).ToArray(), names);

            var calls = run.Queue.Calls;
            Assert.Same(run.Stage, calls[0].Args[0]);
            Assert.Same(run.OutRT, calls[0].Args[1]);
            Assert.Same(run.Window, calls[1].Args[0]);
            Assert.Equal(new Colour(0f, 0f, 0f, 1f), calls[1].Args[1]);
            Assert.Same(run.OutRT, calls[2].Args[0]);
            Assert.Same(run.Prescaled, calls[2].Args[1]);
            Assert.Same(run.Letterbox, calls[3].Args[0]);
            Assert.Same(run.Prescaled, calls[4].Args[0]);
            Assert.Same(run.Window, calls[4].Args[1]);

            // outRT is the only read-back source: never the prescaled target or the window.
            var readBacks = calls.Where(c => c.Method == "CopySurfaceData").ToList();
            Assert.Single(readBacks);
            Assert.All(readBacks, c =>
            {
                Assert.Same(run.OutRT, c.Args[1]);
                Assert.NotSame(run.Prescaled, c.Args[1]);
                Assert.NotSame(run.Window, c.Args[1]);
            });
        }

        Assert.Equal(Roles(small), Roles(large));
        Assert.NotSame(small.Letterbox, large.Letterbox);
    }

    [Fact]
    public void Present_WithCaptureOff_QueuesNoReadBack()
    {
        var run = RunPresent(1920, 1080, captureOn: false);

        Assert.DoesNotContain(run.Queue.Calls, c => c.Method == "CopySurfaceData");
        Assert.Equal(WindowSequence, run.Queue.Calls.Select(c => c.Method).ToArray());
    }

    [Fact]
    public void Capture_UnlistedTick_QueuesNoReadBack_ListedTickDoes()
    {
        var dir = TempDir();
        try
        {
            var (services, _) = FakeServices.Create();
            var capture = new FrameCapture(CaptureSettings.Parse(new Hashtable
            {
                ["EKEKEI_SHOT_DIR"] = dir,
                ["EKEKEI_SHOT_TICKS"] = "95",
            }));
            capture.CreateResources(services);

            capture.OnTick(94);
            Assert.False(capture.AwaitingRender);
            var before = RecordingRenderQueue.Create();
            EkEkEiApp.Present((IRenderQueue)(object)before, capture, PlainProxy.Create<IRenderTarget>(),
                PlainProxy.Create<IRenderTarget>(), PlainProxy.Create<IViewport>(), PlainProxy.Create<IRenderTarget>());
            Assert.DoesNotContain(before.Calls, c => c.Method == "CopySurfaceData");

            capture.OnTick(95);
            Assert.True(capture.AwaitingRender);
            var at = RecordingRenderQueue.Create();
            EkEkEiApp.Present((IRenderQueue)(object)at, capture, PlainProxy.Create<IRenderTarget>(),
                PlainProxy.Create<IRenderTarget>(), PlainProxy.Create<IViewport>(), PlainProxy.Create<IRenderTarget>());
            Assert.Equal("CopySurfaceData", at.Calls[0].Method);
            Assert.False(capture.AwaitingRender);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    [InlineData(420)]
    public void InputScript_FromTheEnvironmentValue_HoldsWForExactlyNSteps(int n)
    {
        var start = 95;
        var settings = InputScriptSettings.Parse(new Hashtable
        {
            ["EKEKEI_INPUT_SCRIPT"] = $"33:release,{start}:keydown=W,{start + n}:keyup=W",
        });
        var input = new StepInput(AutoclickSettings.None.Ticks, settings.Events);

        var held = new List<int>();
        for (var step = 1; step <= start + n + 50; step++)
        {
            if (input.Consume(step).IsHeld(HeldKeys.W))
            {
                held.Add(step);
            }
        }

        Assert.Equal(Enumerable.Range(start, n).ToArray(), held.ToArray());
    }

    private sealed record PresentRun(
        RecordingRenderQueue Queue,
        ISurfaceCopyStage? Stage,
        IRenderTarget OutRT,
        IRenderTarget Prescaled,
        IViewport Letterbox,
        IRenderTarget Window);

    /// <summary>
    /// One frame's <see cref="EkEkEiApp.Present"/> with fresh fakes. The window size only picks the letterbox layout the
    /// fakes stand for (Present takes no size, so the capture path can't depend on it); with capture on, tick 1 has
    /// completed so the read-back is pending.
    /// </summary>
    private static PresentRun RunPresent(int windowW, int windowH, bool captureOn)
    {
        var layout = WindowLayout.Fit(windowW, windowH);
        Assert.Equal((windowW, windowH), (layout.WindowWidth, layout.WindowHeight));

        var dir = TempDir();
        try
        {
            var (services, stages) = FakeServices.Create();
            var capture = captureOn
                ? new FrameCapture(new CaptureSettings
                {
                    Enabled = true,
                    Directory = dir,
                    Ticks = new[] { 1 },
                    ExitAfterLast = false,
                })
                : new FrameCapture(CaptureSettings.Disabled);
            capture.CreateResources(services);
            capture.OnTick(1);
            Assert.Equal(captureOn, capture.AwaitingRender);

            var queue = RecordingRenderQueue.Create();
            var outRT = PlainProxy.Create<IRenderTarget>();
            var prescaled = PlainProxy.Create<IRenderTarget>();
            var letterbox = PlainProxy.Create<IViewport>();
            var window = PlainProxy.Create<IRenderTarget>();

            EkEkEiApp.Present((IRenderQueue)(object)queue, capture, outRT, prescaled, letterbox, window);

            Assert.False(capture.AwaitingRender);
            return new PresentRun(queue, stages.Stages.FirstOrDefault(), outRT, prescaled, letterbox, window);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    private static string[] Roles(PresentRun run) =>
        run.Queue.Calls
            .Select(c => c.Method + "(" + string.Join(",", c.Args.Select(a => Role(run, a))) + ")")
            .ToArray();

    private static string Role(PresentRun run, object? arg) =>
        ReferenceEquals(arg, run.OutRT) ? "outRT"
        : ReferenceEquals(arg, run.Prescaled) ? "prescaled"
        : ReferenceEquals(arg, run.Window) ? "window"
        : ReferenceEquals(arg, run.Letterbox) ? "letterbox"
        : ReferenceEquals(arg, run.Stage) ? "stage"
        : arg?.ToString() ?? "null";

    private static string TempDir() =>
        Path.Combine(Path.GetTempPath(), "ekekei-capture-wiring-" + Guid.NewGuid().ToString("N"));

    private static void Cleanup(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, true);
        }
    }
}

/// <summary>An interface fake whose every member returns its type's default.</summary>
public class PlainProxy : DispatchProxy
{
    public static T Create<T>()
        where T : class => DispatchProxy.Create<T, PlainProxy>();

    public static object? Default(MethodInfo method) =>
        method.ReturnType == typeof(void) || !method.ReturnType.IsValueType
            ? null
            : Activator.CreateInstance(method.ReturnType);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Default(targetMethod!);
}

/// <summary>An <see cref="IRenderQueue"/> fake that records every call's method name and arguments, in order.</summary>
public class RecordingRenderQueue : DispatchProxy
{
    public List<(string Method, object?[] Args)> Calls { get; } = new();

    public static RecordingRenderQueue Create() =>
        (RecordingRenderQueue)(object)DispatchProxy.Create<IRenderQueue, RecordingRenderQueue>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add((targetMethod!.Name, args ?? Array.Empty<object?>()));
        return PlainProxy.Default(targetMethod);
    }
}

/// <summary>An <see cref="IStages"/> fake that records the size of every surface-copy (read-back) stage asked for.</summary>
public class FakeStages : DispatchProxy
{
    public List<(uint Width, uint Height)> CopyStageSizes { get; } = new();

    public List<ISurfaceCopyStage> Stages { get; } = new();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == "CreateSurfaceCopyDataStage")
        {
            CopyStageSizes.Add(((uint)args![0]!, (uint)args[1]!));
            var stage = PlainProxy.Create<ISurfaceCopyStage>();
            Stages.Add(stage);
            return stage;
        }

        return PlainProxy.Default(targetMethod);
    }
}

/// <summary>An <see cref="IServices"/> fake whose <see cref="IServices.Stages"/> is a <see cref="FakeStages"/>.</summary>
public class FakeServices : DispatchProxy
{
    public IStages StagesProxy { get; set; } = null!;

    public static (IServices Services, FakeStages Stages) Create()
    {
        var stagesProxy = DispatchProxy.Create<IStages, FakeStages>();
        var services = DispatchProxy.Create<IServices, FakeServices>();
        ((FakeServices)(object)services).StagesProxy = stagesProxy;
        return (services, (FakeStages)(object)stagesProxy);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == "get_Stages" ? StagesProxy : PlainProxy.Default(targetMethod);
}
