using System.Collections;
using System.Globalization;
using System.Numerics;
using EkEkEi.Engine;

namespace EkEkEi.Tools;

/// <summary>
/// What a scripted input event does: left press, left release, a mouse move, or a W/A/S/D key down or up.
/// </summary>
public enum InputScriptKind
{
    Press,
    Release,
    Move,
    KeyDown,
    KeyUp,
}

/// <summary>
/// One scripted input event on fixed step <paramref name="Tick"/> (numbered as GameLoop, CaptureSettings and
/// AutoclickSettings count: step N = reference tick N). <paramref name="Position"/> is in game pixels (800×800,
/// top-left origin) and only used by <see cref="InputScriptKind.Move"/>; <paramref name="Key"/> only by
/// <see cref="InputScriptKind.KeyDown"/> and <see cref="InputScriptKind.KeyUp"/>.
/// </summary>
public readonly record struct InputScriptEvent(int Tick, InputScriptKind Kind, Vector2 Position, HeldKeys Key = HeldKeys.None);

/// <summary>
/// A scripted input track from the environment: EKEKEI_INPUT_SCRIPT, comma-separated <c>tick:kind</c> entries with kind
/// <c>press</c>, <c>release</c> (left button), <c>move=X/Y</c> (game px, top-left), <c>keydown=K</c> or <c>keyup=K</c>
/// with K one of W, A, S, D (either case), e.g. <c>33:release,95:keydown=W,155:keyup=W</c> (W held on steps 95..154,
/// main frames f0–f59 of the P0b W route). Blank entries, a non-integer or negative tick, an unknown kind, a malformed
/// move or a key other than W/A/S/D are ignored. Events are ordered by tick; events on the same tick keep their listed
/// order. Unset or blank means no script. EKEKEI_AUTOCLICK_TICKS (<see cref="AutoclickSettings"/>) is separate.
/// </summary>
public sealed class InputScriptSettings
{
    public const string Key = "EKEKEI_INPUT_SCRIPT";

    public static readonly InputScriptSettings None = new();

    public IReadOnlyList<InputScriptEvent> Events { get; init; } = [];

    public static InputScriptSettings FromEnvironment() => Parse(Environment.GetEnvironmentVariables());

    public static InputScriptSettings Parse(IDictionary env)
    {
        var raw = env[Key] as string;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return None;
        }

        var events = new List<InputScriptEvent>();
        foreach (var entry in raw.Split(','))
        {
            if (TryParseEntry(entry.Trim(), out var e))
            {
                events.Add(e);
            }
        }

        // OrderBy is stable: same-tick events keep their listed order.
        return new InputScriptSettings { Events = events.OrderBy(e => e.Tick).ToArray() };
    }

    /// <summary>W, A, S or D (either case) as a <see cref="HeldKeys"/>; anything else is false.</summary>
    public static bool TryParseKey(string text, out HeldKeys key)
    {
        key = text.Trim().ToUpperInvariant() switch
        {
            "W" => HeldKeys.W,
            "A" => HeldKeys.A,
            "S" => HeldKeys.S,
            "D" => HeldKeys.D,
            _ => HeldKeys.None,
        };
        return key != HeldKeys.None;
    }

    private static bool TryParseEntry(string entry, out InputScriptEvent result)
    {
        result = default;
        var colon = entry.IndexOf(':');
        if (colon <= 0)
        {
            return false;
        }

        if (!int.TryParse(entry[..colon].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tick)
            || tick < 0)
        {
            return false;
        }

        var kind = entry[(colon + 1)..].Trim();
        if (kind == "press")
        {
            result = new InputScriptEvent(tick, InputScriptKind.Press, Vector2.Zero);
            return true;
        }

        if (kind == "release")
        {
            result = new InputScriptEvent(tick, InputScriptKind.Release, Vector2.Zero);
            return true;
        }

        const string keyDownPrefix = "keydown=";
        const string keyUpPrefix = "keyup=";
        if (kind.StartsWith(keyDownPrefix, StringComparison.Ordinal))
        {
            if (!TryParseKey(kind[keyDownPrefix.Length..], out var down))
            {
                return false;
            }

            result = new InputScriptEvent(tick, InputScriptKind.KeyDown, Vector2.Zero, down);
            return true;
        }

        if (kind.StartsWith(keyUpPrefix, StringComparison.Ordinal))
        {
            if (!TryParseKey(kind[keyUpPrefix.Length..], out var up))
            {
                return false;
            }

            result = new InputScriptEvent(tick, InputScriptKind.KeyUp, Vector2.Zero, up);
            return true;
        }

        const string movePrefix = "move=";
        if (!kind.StartsWith(movePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var coords = kind[movePrefix.Length..].Split('/');
        if (coords.Length != 2
            || !float.TryParse(coords[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !float.TryParse(coords[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || !float.IsFinite(x)
            || !float.IsFinite(y))
        {
            return false;
        }

        result = new InputScriptEvent(tick, InputScriptKind.Move, new Vector2(x, y));
        return true;
    }
}
