using System.Collections;
using System.Globalization;

namespace EkEkEi.Tools;

/// <summary>
/// Frame capture settings from the environment: EKEKEI_SHOT_DIR (capture on when set), EKEKEI_SHOT_TICKS
/// (comma-separated fixed-step ticks, bad entries ignored, sorted ascending), EKEKEI_SHOT_EXIT=1 (exit after the last).
/// </summary>
public sealed class CaptureSettings
{
    public const string DirKey = "EKEKEI_SHOT_DIR";
    public const string TicksKey = "EKEKEI_SHOT_TICKS";
    public const string ExitKey = "EKEKEI_SHOT_EXIT";

    public static readonly CaptureSettings Disabled = new();

    public bool Enabled { get; init; }
    public string? Directory { get; init; }
    public IReadOnlyList<int> Ticks { get; init; } = [];
    public bool ExitAfterLast { get; init; }

    public static CaptureSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static CaptureSettings Parse(IDictionary env)
    {
        var dir = env[DirKey] as string;
        if (string.IsNullOrWhiteSpace(dir))
        {
            return Disabled;
        }

        var ticks = new SortedSet<int>();
        foreach (var entry in (env[TicksKey] as string ?? string.Empty).Split(','))
        {
            if (int.TryParse(entry.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0)
            {
                ticks.Add(n);
            }
        }

        return new CaptureSettings
        {
            Enabled = true,
            Directory = dir,
            Ticks = ticks.ToArray(),
            ExitAfterLast = (env[ExitKey] as string)?.Trim() == "1",
        };
    }
}
