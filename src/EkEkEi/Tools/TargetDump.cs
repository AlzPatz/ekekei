using Yak2D;
using EkEkEi.Graphics;

namespace EkEkEi.Tools;

/// <summary>
/// The render-target dump (P8a, EKEKEI_DUMP_TARGETS=&lt;dir&gt;): at each EKEKEI_SHOT_TICKS tick, in the same frame whose
/// read-back <see cref="FrameCapture"/> queues, it reads back BASE, WARP, ECHO and LEVEL after the passes and writes
/// &lt;dir&gt;/&lt;TARGET&gt;_tick_&lt;N&gt;.png as raw RGBA with alpha kept, rows in read-back order (row 0 is the top,
/// which is GL's top row, as the P0b target dumps are). It is off unless frame capture is on with ticks listed. One
/// read-back stage per target: a surface-copy stage may be used only once per render queue, and BASE and LEVEL share a
/// size. The callbacks may run on another thread, so the shared state is locked.
/// </summary>
public sealed class TargetDump
{
    /// <summary>The dumped targets, in queue order.</summary>
    public static readonly string[] TargetNames = ["BASE", "WARP", "ECHO", "LEVEL"];

    /// <summary>Their sizes (square), in the same order.</summary>
    public static readonly int[] TargetSizes =
        [RenderPipeline.RenderAreaSize, RenderPipeline.WarpSize, RenderPipeline.EchoSize, RenderPipeline.RenderAreaSize];

    private readonly TargetDumpSettings _settings;
    private readonly CaptureSettings _capture;
    private readonly ISurfaceCopyStage?[] _stages = new ISurfaceCopyStage?[4];
    private readonly Queue<int[]>[] _inFlight = [new(), new(), new(), new()];
    private readonly object _gate = new();
    private int _outstanding;

    public TargetDump(TargetDumpSettings settings, CaptureSettings capture)
    {
        _settings = settings;
        _capture = capture;
    }

    /// <summary>True once the read-back stages exist (dump directory set, capture on with ticks).</summary>
    public bool Active => _stages[0] != null;

    /// <summary>True while no queued read-back is waiting for its png to be written.</summary>
    public bool Idle
    {
        get
        {
            lock (_gate)
            {
                return _outstanding == 0;
            }
        }
    }

    /// <summary>&lt;TARGET&gt;_tick_&lt;N&gt;.png.</summary>
    public static string FileName(string target, int tick) => $"{target}_tick_{tick}.png";

    public void CreateResources(IServices services)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        if (!_capture.Enabled || _capture.Ticks.Count == 0)
        {
            Console.Error.WriteLine(
                $"{TargetDumpSettings.DirKey} needs {CaptureSettings.DirKey} and {CaptureSettings.TicksKey}: no targets are dumped");
            return;
        }

        System.IO.Directory.CreateDirectory(_settings.Directory!);
        for (var i = 0; i < _stages.Length; i++)
        {
            var target = i;
            _stages[i] = services.Stages.CreateSurfaceCopyDataStage(
                (uint)TargetSizes[i], (uint)TargetSizes[i], data => OnSurfaceData(target, data));
        }
    }

    /// <summary>Queues the four read-backs, after the passes, when <paramref name="ticks"/> (the pending capture ticks) is not empty.</summary>
    public void Rendering(IRenderQueue queue, RenderPipeline pipeline, IReadOnlyList<int> ticks) =>
        Rendering(queue, [pipeline.Base, pipeline.Warp, pipeline.Echo, pipeline.Level], ticks);

    /// <summary>
    /// Queues one read-back per target of <paramref name="targets"/> (BASE, WARP, ECHO, LEVEL) labelled with
    /// <paramref name="ticks"/>; nothing when the dump is off or no tick is pending.
    /// </summary>
    public void Rendering(IRenderQueue queue, IReadOnlyList<ITexture> targets, IReadOnlyList<int> ticks)
    {
        if (!Active || ticks.Count == 0)
        {
            return;
        }

        int[] labels = [.. ticks];
        for (var i = 0; i < _stages.Length; i++)
        {
            lock (_gate)
            {
                _inFlight[i].Enqueue(labels);
                _outstanding++;
            }

            queue.CopySurfaceData(_stages[i]!, targets[i]);
        }
    }

    private void OnSurfaceData(int target, TextureData data)
    {
        int[] ticks;
        lock (_gate)
        {
            if (_inFlight[target].Count == 0)
            {
                return;
            }

            ticks = _inFlight[target].Dequeue();
        }

        try
        {
            var width = (int)data.Width;
            var height = (int)data.Height;
            // Raw RGBA, alpha kept, rows as received (top-down read-back: row 0 is GL's top row).
            var bytes = PngWriter.ToBytes(data.Pixels, width, height);
            foreach (var tick in ticks)
            {
                PngWriter.Write(Path.Combine(_settings.Directory!, FileName(TargetNames[target], tick)), width, height, bytes);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"target dump of {TargetNames[target]} failed for ticks {string.Join(",", ticks)}: {e}");
        }

        lock (_gate)
        {
            // Counted even when the write failed, so a bad directory cannot keep the app running forever.
            _outstanding--;
        }
    }
}
