using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The one-time introduction to the reworked crafting system, shown when the player enters the game. A tick box keeps it from
/// coming back; a later revamp raises <see cref="Version"/> and it is shown once more.
/// </summary>
public static class CraftNotice
{
    public const int Version = 1;

    static bool _watched;

    /// <summary>
    /// Waits until the character is in the world (the HUD is built while the player is still choosing or creating a character,
    /// where this must not appear), then shows it once a run, after the handbook and home notices are gone so they don't stack.
    /// </summary>
    public static void Watch(Gameplay.ClientSession session, Node parent)
    {
        session.AreaLoaded += () =>
        {
            if (_watched) return;
            _watched = true;
            Later(parent, 0);
        };
    }

    static void Later(Node parent, int tries)
    {
        if (!GodotObject.IsInstanceValid(parent)) return;
        var timer = parent.GetTree().CreateTimer(tries == 0 ? 4.0 : 1.0);
        timer.Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(parent)) return;
            if ((parent.GetNodeOrNull("PrcOptionsNotice") != null || parent.GetNodeOrNull("HomeIntroNotice") != null) && tries < 600) { Later(parent, tries + 1); return; }
            ShowOnce(parent);
        };
    }

    public static void ShowOnce(Node parent)
    {
        if (Settings.Locked || Settings.Current.Interface.HideCraftNotice >= Version) return;
        var never = new CheckBox { Text = UiLanguage.T("Don't show this again"), FocusMode = Control.FocusModeEnum.All };
        void Close()
        {
            if (!never.ButtonPressed) return;
            var next = Settings.Current.Clone();
            next.Interface.HideCraftNotice = Version;
            Settings.Commit(next);
        }
        Dialogs.Confirm(parent, UiLanguage.T("Crafting has been reworked"),
            UiLanguage.T("Making magic items now follows the 3.5 rules. Open Crafting (the wand button at the bottom right) to make potions, scrolls and wands, enchant finished items, make staves and rods, build constructs (golems, shield guardians, homunculi, the grisgol) and work mithral. Gold, experience, time, prerequisite spells and skills are all as in the book; work takes days and goes on while you are away."),
            UiLanguage.T("Got it"), Close, cancel: UiLanguage.T("Close"), onCancel: Close, extra: never);
    }
}
