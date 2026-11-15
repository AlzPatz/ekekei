using System.Collections;
using System.Globalization;

namespace EkEkEi.Tools;

/// <summary>
/// Scripted clicks from the environment: EKEKEI_AUTOCLICK_TICKS (comma-separated fixed-step ticks, counted as
/// <see cref="CaptureSettings"/> counts them; bad entries ignored, sorted ascending). On each of those steps the input
/// latch reports a left release at the picture centre. Unset or blank means no scripted clicks.
/// </summary>
public sealed class AutoclickSettings
{
    public const string TicksKey = "EKEKEI_AUTOCLICK_TICKS";

    public static readonly AutoclickSettings None = new();

    public IReadOnlyList<int> Ticks { get; init; } = [];

    public static AutoclickSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static AutoclickSettings Parse(IDictionary env)
    {
        var raw = env[TicksKey] as string;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return None;
        }

        var ticks = new SortedSet<int>();
        foreach (var entry in raw.Split(','))
        {
            if (int.TryParse(entry.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0)
            {
                ticks.Add(n);
            }
        }

        return new AutoclickSettings { Ticks = ticks.ToArray() };
    }
}
