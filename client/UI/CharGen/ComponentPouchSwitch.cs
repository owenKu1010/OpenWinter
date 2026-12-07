using OpenWinter.Client.Preferences;
using OpenWinter.Game;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The spell component pouch switch on the class step of character creation (casting classes only). It is the same setting
/// as "Spell component pouch" among the PnP rules in the options (Gameplay.PnpOff): either changes both. A fork addition (request 333).
/// </summary>
public static class ComponentPouchSwitch
{
    /// <summary>Whether the switch means anything here: our own game and PnP rules (in another's game the host's setting decides).</summary>
    public static bool Available => LanguageRuleSwitch.Host?.Invoke() is { ClassicRules: false };

    public static bool On => !World.PnpLeftOut(Settings.Current.Gameplay.PnpOff, Settings.Current.Gameplay.PnpOff2, PnpRule.ComponentPouch);

    public static void Set(bool on) => Settings.Update(s =>
        (s.Gameplay.PnpOff, s.Gameplay.PnpOff2) = World.PnpWith(s.Gameplay.PnpOff, s.Gameplay.PnpOff2, PnpRule.ComponentPouch, !on));

    public const string Question = "Spell component pouch: players need one to cast spells with unpriced components";
    public const string Title = "Spell component pouch";

    public const string Explanation =
        "On: players and their henchmen need a spell component pouch to cast spells with unpriced material components or focuses, and divine casters a holy symbol for a divine focus; without them the spell isn't cast and the slot is kept. Monsters and other creatures are not limited. Off: unpriced components are assumed to be at hand.\n\nEvery new spellcaster, and every new divine caster, starts with one pouch or holy symbol. This is the same switch as \"Spell component pouch\" in the options.";
}
