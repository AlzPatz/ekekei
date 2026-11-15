using EkEkEi.Engine;

namespace EkEkEi.Scenes;

/// <summary>What a scene gets for one fixed step: the step's input and the scene manager.</summary>
public sealed record StepContext(StepInputState Input, SceneManager Scenes);
