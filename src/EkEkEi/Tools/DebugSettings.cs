using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Debug switch from the environment: EKEKEI_DEBUG=1 turns on Tab scene cycling. Only the value <c>1</c> (surrounding
/// whitespace ignored) is on; unset, empty, <c>0</c> or anything else is off.
/// </summary>
public sealed class DebugSettings
{
    public const string Key = "EKEKEI_DEBUG";

    public static readonly DebugSettings Off = new();

    public bool Enabled { get; init; }

    public static DebugSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static DebugSettings Parse(IDictionary env) =>
        (env[Key] as string)?.Trim() == "1" ? new DebugSettings { Enabled = true } : Off;
}
