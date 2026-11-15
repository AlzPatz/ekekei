namespace EkEkEi.Scenes;

/// <summary>
/// The "main" screen (<c>e_game.js:76-78</c>, <c>game.ekCore.update()</c>): empty for now; later tickets fill it with
/// the ekCore port. It draws nothing, so the picture is the app's black clear. <see cref="Updates"/> counts its
/// Updates; Update k (1-based) is main frame f = k − 1 of the reference.
/// </summary>
public sealed class MainScene : IScene
{
    public string Name => "main";

    /// <summary>Updates run since the last Enter.</summary>
    public int Updates { get; private set; }

    /// <summary><c>game.ekCore = new ekCore(); game.ekCore.initialise()</c> (<c>splashscreen.js:23-24</c>).</summary>
    public void Enter()
    {
        Updates = 0;
    }

    public void Update(StepContext ctx)
    {
        Updates++;
    }

    public void Draw(SceneDrawContext ctx) { }

    public void Exit() { }
}
