using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Window behaviour from the environment. A check run (any of EKEKEI_SHOT_DIR, EKEKEI_SHOT_TICKS, EKEKEI_SHOT_EXIT,
/// EKEKEI_INPUT_SCRIPT or EKEKEI_AUTOCLICK_TICKS set to a non-empty value) is <see cref="CheckMode"/>: the window keeps
/// its 800×800 start size (no default-size growth).
/// </summary>
public sealed class WindowSettings
{
    public static readonly WindowSettings Normal = new();

    public bool CheckMode { get; init; }

    public static WindowSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static WindowSettings Parse(IDictionary env)
    {
        var keys = new[]
        {
            CaptureSettings.DirKey,
            CaptureSettings.TicksKey,
            CaptureSettings.ExitKey,
            InputScriptSettings.Key,
            AutoclickSettings.TicksKey,
        };

        return keys.Any(k => !string.IsNullOrEmpty(env[k] as string)) ? new WindowSettings { CheckMode = true } : Normal;
    }
}
