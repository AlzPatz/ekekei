namespace EkEkEi.Tools;

/// <summary>
/// Which listed ticks have completed but not yet been rendered for capture. Pure (no yak2d), so the step-loop
/// hold can be tested without a GPU. Used from the update/draw thread only.
/// </summary>
public sealed class CaptureSchedule(IEnumerable<int> ticks)
{
    private readonly HashSet<int> _wanted = new(ticks);
    private readonly List<int> _pending = [];

    /// <summary>Number of distinct listed ticks.</summary>
    public int Count => _wanted.Count;

    /// <summary>True while a listed tick has completed and its frame has not been rendered yet.</summary>
    public bool AwaitingRender => _pending.Count > 0;

    /// <summary>Called after each completed fixed step with the number of steps done so far.</summary>
    public void OnTick(int tick)
    {
        if (_wanted.Contains(tick))
        {
            _pending.Add(tick);
        }
    }

    /// <summary>The pending ticks (empty if none), leaving the pending list as it is.</summary>
    public int[] PeekPending() => [.. _pending];

    /// <summary>The ticks to label this frame's read-back with (empty if none), clearing the pending list.</summary>
    public int[] TakePending()
    {
        int[] ticks = [.. _pending];
        _pending.Clear();
        return ticks;
    }
}
