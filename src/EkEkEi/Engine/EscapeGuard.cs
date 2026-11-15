namespace EkEkEi.Engine;

/// <summary>
/// The Esc key. In EkEkEi a released Esc quits (decision: "Esc quits"; the original page had no quit key), through
/// <see cref="RequestsQuit"/>. <see cref="FilterRelease"/> is kept from runny: it swallows the release of an Esc whose
/// press happened during a text entry, so an Esc that cancelled an entry cannot also act on its release. EkEkEi has no
/// text entry yet, so <see cref="RequestsQuit"/> passes false for it. Pure: one instance per app.
/// </summary>
public sealed class EscapeGuard
{
    private bool _armed;

    /// <summary>
    /// The Esc release that may act: false while <paramref name="textEntryActive"/>, and false for the first release
    /// after an Esc press seen during text entry (even if text entry has ended since). Any release disarms the guard.
    /// </summary>
    public bool FilterRelease(bool escPressed, bool escReleased, bool textEntryActive)
    {
        if (escPressed && textEntryActive)
        {
            _armed = true;
        }

        var result = escReleased && !_armed && !textEntryActive;
        if (escReleased)
        {
            _armed = false;
        }

        return result;
    }

    /// <summary>True when this frame's Esc release should quit the app (a press alone never does).</summary>
    public bool RequestsQuit(bool escPressed, bool escReleased) => FilterRelease(escPressed, escReleased, false);
}
