using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The war chanter's feats and songs (restore_war_chanter.toml) and what its scripts keep on the singer (port_classes.py, _WC_LIB).
    public const int FeatCombineSongs = 27008, FeatSingingShout = 27010, FeatRecklessPoints = 27012, FeatBardSongs = 257;
    const string WcRecklessLocal = "OW_WC_RECK";

    /// <summary>The songs: the feat, the spell its script runs as, and whether it shows the best base attack bonus among its listeners.</summary>
    static readonly (int Feat, int Spell, string Label, bool Best)[] WarSongs =
    [
        (27006, 19701, "Inspire Toughness", false), (27007, 19702, "Inspire Recklessness", false),
        (27009, 19703, "Inspire Awe", false), (27011, 19705, "Inspire Legion", true),
    ];

    /// <summary>
    /// The war chanter's panel. Tabletop rules: a song goes on until the singer stops it (using it again), is silenced or starts
    /// another without Combine Songs, so each song is a switch that shows who hears it. Classic rules: a song is cast and lasts
    /// ten rounds, so there are only buttons.
    /// </summary>
    public static PanelGroup? WarChanter(World w, Creature pc)
    {
        var songs = WarSongs.Where(s => Has(w, pc, s.Feat)).ToArray();
        if (songs.Length == 0 && !Has(w, pc, FeatSingingShout)) return null;

        bool pnp = ForkClassRules.Pnp(w);
        var ints = pc.Locals.Ints;
        var rows = new List<PanelRow>();
        if (Uses(w, pc, FeatBardSongs, "Bardic music left today") is { } music) rows.Add(music);
        bool spent = CreatureRules.MaxFeatUses(w, pc, FeatBardSongs) >= 0 && CreatureRules.RemainingFeatUses(w, pc, FeatBardSongs) <= 0;

        int singing = 0;
        foreach (var s in songs)
        {
            bool on = pnp && ints.GetValueOrDefault("WC" + s.Spell + "ON") != 0;
            if (on) singing++;
            if (!pnp)
            {
                rows.Add(new(PanelRowKind.Action, s.Label) { Feat = s.Feat, Value = "Lasts 10 rounds", Disabled = spent ? "You have no bardic music left today." : "" });
                continue;
            }
            int heard = ints.GetValueOrDefault("WC" + s.Spell + "N");
            rows.Add(new(PanelRowKind.Toggle, s.Label)
            {
                On = on, Feat = s.Feat,
                Value = !on ? "Not singing" : s.Best ? "Singing: {0} listeners, best base attack +{1}" : "Singing: {0} listeners",
                Args = !on ? [] : s.Best ? [heard.ToString(), ints.GetValueOrDefault("WC" + s.Spell + "BEST").ToString()] : [heard.ToString()],
                Severity = on ? PanelSeverity.Good : PanelSeverity.Normal,
                Disabled = !on && spent ? "You have no bardic music left today." : "",
            });
        }

        if (pnp && songs.Length > 0)
        {
            bool combine = Has(w, pc, FeatCombineSongs);
            rows.Add(Text("Songs at once", combine ? "{0} now; a new song doesn't end the others (Combine Songs)" : "{0} now; a new song ends the one you sing",
                singing > 1 ? PanelSeverity.Good : PanelSeverity.Normal, singing.ToString()));
            rows.Add(Text("A song ends when", "you use it again, or can't sing (silenced, stunned, asleep, charmed...)"));
        }

        // Inspire Recklessness: each listener trades armour class for melee attack, up to their own base attack bonus; stored + 1, 0 = never chosen.
        if (Has(w, pc, FeatRecklessPoints) || songs.Any(s => s.Spell == 19702))
        {
            int stored = ints.GetValueOrDefault(WcRecklessLocal), most = CreatureRules.BaseAttackBonus(w, pc);
            rows.Add(stored > 0 ? Text("Your recklessness", "-{0} armour class, +{0} melee attack (at most {1})", PanelSeverity.Normal, (stored - 1).ToString(), most.ToString())
                : Text("Your recklessness", "Not chosen yet (at most {0})", PanelSeverity.Warning, most.ToString()));
            if (Has(w, pc, FeatRecklessPoints))
            {
                // A number straight to the feat's script (stored + 1 as it keeps it); the plain button opens its own window.
                int n = Math.Max(0, stored - 1);
                rows.Add(Action(w, pc, FeatRecklessPoints, "Set your recklessness"));
                if (n > 0) rows.Add(Action(w, pc, FeatRecklessPoints, "Recklessness -1") with { Arg = n, NoDrag = true });
                if (n < most) rows.Add(Action(w, pc, FeatRecklessPoints, "Recklessness +1") with { Arg = n + 2, NoDrag = true });
                if (n < most) rows.Add(Action(w, pc, FeatRecklessPoints, "Recklessness to the most") with { Arg = most + 1, NoDrag = true });
                if (n > 0) rows.Add(Action(w, pc, FeatRecklessPoints, "No recklessness") with { Arg = 1 });
            }
        }
        if (Has(w, pc, FeatSingingShout)) rows.Add(Action(w, pc, FeatSingingShout, "Singing Shout", disabled: spent ? "You have no bardic music left today." : ""));
        return new("class:warchanter", "War Chanter", rows);
    }
}
