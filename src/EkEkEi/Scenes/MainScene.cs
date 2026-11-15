using EkEkEi.Game;

namespace EkEkEi.Scenes;

/// <summary>
/// The "main" screen (<c>e_game.js:76-78</c>, <c>game.ekCore.update()</c>): each Update runs <see cref="EkCore.Update"/>
/// with the step's held keys when a core factory was given. It draws nothing (no visible player in the shipped look), so
/// the picture is the app's black clear. <see cref="Updates"/> counts its Updates; Update k (1-based) is main frame
/// f = k − 1 of the reference.
/// </summary>
public sealed class MainScene : IScene
{
    private readonly Func<EkCore>? _coreFactory;

    public MainScene(Func<EkCore>? coreFactory = null)
    {
        _coreFactory = coreFactory;
    }

    public string Name => "main";

    /// <summary>Updates run since the last Enter.</summary>
    public int Updates { get; private set; }

    /// <summary>The game core made at the last Enter; null without a factory.</summary>
    public EkCore? Core { get; private set; }

    /// <summary><c>game.ekCore = new ekCore(); game.ekCore.initialise()</c> (<c>splashscreen.js:23-24</c>).</summary>
    public void Enter()
    {
        Updates = 0;
        Core = _coreFactory?.Invoke();
    }

    public void Update(StepContext ctx)
    {
        Updates++;
        Core?.Update(ctx.Input.Keys);
    }

    public void Draw(SceneDrawContext ctx) { }

    public void Exit() { }
}
