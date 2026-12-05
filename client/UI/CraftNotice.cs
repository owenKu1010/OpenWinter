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
