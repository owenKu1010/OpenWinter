using Godot;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// Spells, powers and maneuvers the player put away (Ctrl+click): the spellbook and the level-up lists leave them out
/// until the list's "stored" button is on. Kept in the player's settings by row of spells.2da, spells and maneuvers apart.
/// </summary>
public static class HiddenSpells
{
    /// <summary>Spells and powers.</summary>
    public const string Spell = "s";
    /// <summary>Maneuvers and stances.</summary>
    public const string Maneuver = "m";

    /// <summary>The kinds shown all the same, for this session only.</summary>
    static readonly HashSet<string> Shown = new();

    static string Key(string kind, int id) => $"{kind}:{id}";

    public static bool IsHidden(string kind, int id) => Settings.Current.Interface.HiddenSpells.Contains(Key(kind, id));

    /// <summary>Whether a list leaves this one out now.</summary>
    public static bool LeftOut(string kind, int id) => !Shown.Contains(kind) && IsHidden(kind, id);

    /// <summary>Puts it away, or back.</summary>
    public static void Toggle(string kind, int id) => Settings.Update(s =>
    {
        if (!s.Interface.HiddenSpells.Remove(Key(kind, id))) s.Interface.HiddenSpells.Add(Key(kind, id));
    });

    /// <summary>The button that shows the ones put away, or leaves them out again.</summary>
    public static Control ToggleChip(string kind, Action changed)
    {
        bool shown = Shown.Contains(kind);
        int count = Settings.Current.Interface.HiddenSpells.Count(k => k.StartsWith(kind + ":", StringComparison.Ordinal));
        string text = shown ? UiLanguage.T("Hide stored")
            : kind == Maneuver ? UiLanguage.F("Stored maneuvers ({0})", count) : UiLanguage.F("Stored spells ({0})", count);
        var chip = Ui.Button(text, () =>
        {
            if (!Shown.Remove(kind)) Shown.Add(kind);
            changed();
        }, shown ? "PrimaryButton" : "GhostButton");
        chip.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        chip.FocusMode = Control.FocusModeEnum.None;
        chip.TooltipText = shown
            ? UiLanguage.T("Hold Ctrl and click a spell (or maneuver) to put it back into the list.")
            : UiLanguage.T("Hold Ctrl and click a spell (or maneuver) to hide it.");
        return chip;
    }
}
