using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Render-target dump settings from the environment: EKEKEI_DUMP_TARGETS=&lt;dir&gt; turns the dump on (P8a). The targets
/// are written at the EKEKEI_SHOT_TICKS ticks, so the dump also needs frame capture on (EKEKEI_SHOT_DIR); see
/// <see cref="TargetDump"/>.
/// </summary>
public sealed class TargetDumpSettings
{
    public const string DirKey = "EKEKEI_DUMP_TARGETS";

    public static readonly TargetDumpSettings Disabled = new();

    /// <summary>The dump directory, or null when EKEKEI_DUMP_TARGETS is unset or blank.</summary>
    public string? Directory { get; init; }

    public bool Enabled => Directory is not null;

    public static TargetDumpSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static TargetDumpSettings Parse(IDictionary env)
    {
        var dir = env[DirKey] as string;
        return string.IsNullOrWhiteSpace(dir) ? Disabled : new TargetDumpSettings { Directory = dir };
    }
}
