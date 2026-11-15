namespace EkEkEi.Scenes;

/// <summary>Holds the ordered scenes and switches between them (debug cycling wraps to the first).</summary>
public sealed class SceneManager
{
    private int _index;
    private IScene? _pending;

    public SceneManager(IReadOnlyList<IScene> scenes)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        if (scenes.Count == 0)
        {
            throw new ArgumentException("At least one scene is required.", nameof(scenes));
        }

        Scenes = scenes;
    }

    public IReadOnlyList<IScene> Scenes { get; }

    public IScene Current => Scenes[_index];

    public bool Started { get; private set; }

    /// <summary>Enters the first scene.</summary>
    public void Start()
    {
        _index = 0;
        Started = true;
        Current.Enter();
    }

    /// <summary>Exits the current scene and enters the next, wrapping after the last.</summary>
    public IScene Cycle()
    {
        if (!Started)
        {
            Start();
            return Current;
        }

        Current.Exit();
        _index = (_index + 1) % Scenes.Count;
        Current.Enter();
        return Current;
    }

    /// <summary>
    /// Asks for a scene change. Deferred: nothing changes until <see cref="ApplyPendingChange"/>, which the loop calls
    /// after the step. A second call in the same step replaces the first. <paramref name="next"/> must be one of
    /// <see cref="Scenes"/>.
    /// </summary>
    public void ChangeTo(IScene next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (IndexOf(next) < 0)
        {
            throw new ArgumentException("The scene is not managed by this SceneManager.", nameof(next));
        }

        _pending = next;
    }

    /// <summary>Applies a pending <see cref="ChangeTo"/>: exits the current scene, enters the new one. True if it did.</summary>
    public bool ApplyPendingChange()
    {
        if (_pending is null)
        {
            return false;
        }

        var next = _pending;
        _pending = null;
        Current.Exit();
        _index = IndexOf(next);
        Current.Enter();
        return true;
    }

    private int IndexOf(IScene scene)
    {
        for (var i = 0; i < Scenes.Count; i++)
        {
            if (ReferenceEquals(Scenes[i], scene))
            {
                return i;
            }
        }

        return -1;
    }
}
