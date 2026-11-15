using Yak2D;
// Named explicitly so a same-named yak2d type could never make it ambiguous.
using TextRenderer = EkEkEi.Graphics.TextRenderer;

namespace EkEkEi.Scenes;

/// <summary>
/// What the app hands a scene each frame: the yak2d drawing service, the draw stage (drawn into the 800×800 offscreen
/// target with an 800×800 camera) and the text renderer (null before resources exist).
/// </summary>
public sealed record SceneDrawContext(IDrawing Drawing, IDrawStage Stage, TextRenderer? Text);
