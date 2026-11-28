using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Static switch from the environment or the command line for the intended look
/// (<see cref="EkEkEi.Graphics.RenderPipeline.IntendedLook"/>): the LEVEL combine pass with bug Q1 fixed, so the floor
/// echo rings and the player circle show (P0b's variant c). In the original, <c>initShaders</c> stores the aTexCoord
/// location as <c>attribute_aColour</c> (<c>e_graphics.js:649</c>), and <c>render_DrawLevelUnderEchoMap</c> passes the
/// undefined <c>attribute_aTexCoord</c> (<c>:1507-1511</c>), which becomes 0 and clobbers aPosition. On by default: the
/// port starts in the intended look (decision 75c34f6c, superseding e46ed1a9), and F2 flips to the as-shipped look.
/// EKEKEI_INTENDED (surrounding whitespace ignored) <c>0</c> turns it off and <c>1</c> on; any other value, or unset,
/// leaves the default. The argument <c>--shipped</c> (ordinal) turns it off and wins over everything else;
/// <c>--intended</c> (ordinal) still turns it on, so old launch lines keep working.
/// </summary>
public sealed class IntendedLookSettings
{
    public const string Key = "EKEKEI_INTENDED";

    public const string Flag = "--intended";

    public const string ShippedFlag = "--shipped";

    public bool Enabled { get; init; } = true;

    public static IntendedLookSettings FromEnvironment(IReadOnlyList<string> args) =>
        Parse(Environment.GetEnvironmentVariables(), args);

    public static IntendedLookSettings Parse(IDictionary env, IReadOnlyList<string> args)
    {
        var enabled = (env[Key] as string)?.Trim() switch
        {
            "0" => false,
            _ => true,
        };

        var intendedArg = false;
        foreach (var arg in args)
        {
            if (string.Equals(arg, ShippedFlag, StringComparison.Ordinal))
            {
                return new IntendedLookSettings { Enabled = false };
            }

            if (string.Equals(arg, Flag, StringComparison.Ordinal))
            {
                intendedArg = true;
            }
        }

        return new IntendedLookSettings { Enabled = enabled || intendedArg };
    }
}
