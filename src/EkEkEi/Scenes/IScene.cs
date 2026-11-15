namespace EkEkEi.Scenes;

/// <summary>A game screen: entered once, updated every logic step, drawn every frame, exited on change.</summary>
public interface IScene
{
    /// <summary>The JS screen name (<c>game.screen</c> in <c>e_game.js</c>): "clicktoplay", "splash" or "main".</summary>
    string Name { get; }

    void Enter();

    /// <summary>
    /// One fixed 60 Hz logic step. The scene reads <see cref="StepContext.Input"/> and may ask
    /// <see cref="StepContext.Scenes"/> to change scene (applied after the step).
    /// </summary>
    void Update(StepContext ctx);

    void Draw(SceneDrawContext ctx);

    void Exit();
}
