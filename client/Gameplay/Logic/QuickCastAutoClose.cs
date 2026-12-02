namespace OpenWinter.Client.Gameplay;

/// <summary>
/// Decides whether the quick cast bar (F) closes by itself after a click.
/// Conservative rule: only after a real spell cast or a quick-buff cast, and only if the option is on.
/// Maneuvers/stances (feat actions), recovering a maneuver and clicking an expended tile keep it open,
/// because those are usually chained. Clicking elsewhere never closes it: that click picks the spell's target.
/// </summary>
public static class QuickCastAutoClose
{
    public enum Click { Spell, Feat, Recover, Buff, Nothing }

    public static bool ShouldClose(bool autoCloseEnabled, Click click) =>
        autoCloseEnabled && click is Click.Spell or Click.Buff;
}
