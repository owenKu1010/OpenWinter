using OpenWinter.Client.Preferences;
using OpenWinter.Game;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The language system's switch on character creation's language step, both looks. It is the same setting as the
/// "Languages" part of the PnP sub-rules in the options (Gameplay.PnpOff): either changes both.
/// </summary>
public static class LanguageRuleSwitch
{
    /// <summary>The world this client hosts; null (or nothing) in another's game, where the host's setting decides.</summary>
    public static Func<World?>? Host;

    /// <summary>Whether the switch means anything here: our own game, PnP rules, and data that has languages.</summary>
    public static bool Available => Host?.Invoke() is { ClassicRules: false } w && w.Resources.TwoDA("fork_language").RowCount > 0;

    public static bool On => !World.PnpLeftOut(Settings.Current.Gameplay.PnpOff, Settings.Current.Gameplay.PnpOff2, PnpRule.Languages);

    public static void Set(bool on) => Settings.Update(s =>
        (s.Gameplay.PnpOff, s.Gameplay.PnpOff2) = World.PnpWith(s.Gameplay.PnpOff, s.Gameplay.PnpOff2, PnpRule.Languages, !on));

    public const string Title = "Language system", Question = "Use the language system", Explain = "Explain", Off = "The language system is off: there is nothing to choose here.";

    public const string Explanation =
        "The language system is part of the PnP rules.\n\nOn: a new character speaks its race's languages and chooses one more for each point of Intelligence bonus; later levels can buy more with skill points; some prestige classes ask for languages; what is said in a language nobody in your party knows can't be understood.\n\nOff: no languages are learnt, no class asks for them, and everything said is understood.\n\nThis is the same switch as Options, Gameplay, D&D 3.5 rule set, PnP sub-rules, Languages: changing either one changes both. In multiplayer the host's setting decides.";
}
