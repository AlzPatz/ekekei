using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Static switch from the environment: EKEKEI_NOISE=0 binds a black 1×1 texture in place of noise.png in the post-process
/// (P0b's variant b, the noise-off reference frames). Only the value <c>0</c> (surrounding whitespace ignored) is off;
/// unset, empty or anything else keeps the static on.
/// </summary>
public sealed class NoiseSettings
{
    public const string Key = "EKEKEI_NOISE";

    public static readonly NoiseSettings On = new() { Enabled = true };

    public bool Enabled { get; init; }

    public static NoiseSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static NoiseSettings Parse(IDictionary env) =>
        (env[Key] as string)?.Trim() == "0" ? new NoiseSettings { Enabled = false } : On;
}
