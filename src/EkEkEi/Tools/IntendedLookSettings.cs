using System.Collections;

namespace EkEkEi.Tools;

/// <summary>
/// Static switch from the environment or the command line: EKEKEI_INTENDED=1 or the argument <c>--intended</c> turns on
/// the intended look (<see cref="EkEkEi.Graphics.RenderPipeline.IntendedLook"/>): the LEVEL combine pass with bug Q1
/// fixed, so the floor echo rings and the player circle show (P0b's variant c). In the original, <c>initShaders</c>
/// stores the aTexCoord location as <c>attribute_aColour</c> (<c>e_graphics.js:649</c>), and
/// <c>render_DrawLevelUnderEchoMap</c> passes the undefined <c>attribute_aTexCoord</c> (<c>:1507-1511</c>), which
/// becomes 0 and clobbers aPosition. Off by default: the port shows the as-shipped look (decision e46ed1a9), and there
/// is no visible player outside this switch (decision 14895ecd). Only the value <c>1</c> (surrounding whitespace ignored)
/// or exactly <c>--intended</c> (ordinal) turns it on; anything else leaves it off.
/// </summary>
public sealed class IntendedLookSettings
{
    public const string Key = "EKEKEI_INTENDED";

    public const string Flag = "--intended";

    public bool Enabled { get; init; }

    public static IntendedLookSettings FromEnvironment(IReadOnlyList<string> args) =>
        Parse(Environment.GetEnvironmentVariables(), args);

    public static IntendedLookSettings Parse(IDictionary env, IReadOnlyList<string> args)
    {
        var enabled = (env[Key] as string)?.Trim() == "1";
        if (!enabled)
        {
            foreach (var arg in args)
            {
                if (string.Equals(arg, Flag, StringComparison.Ordinal))
                {
                    enabled = true;
                    break;
                }
            }
        }

        return new IntendedLookSettings { Enabled = enabled };
    }
}
