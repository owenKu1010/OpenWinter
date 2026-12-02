using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What a module played without the class and race expansion pack lacks. The fork's systems read their tables from the
/// pack's rules hak; a module without it plays PRC8's versions or nothing, and a character built with the pack finds its
/// powers or classes gone. The server tells the player's client once it is in the game ("pack-missing").
/// </summary>
public static class ForkPackNotice
{
    public const string NotifyKind = "pack-missing";

    /// <summary>A table only the pack brings, what is missing without it, and whether only the tabletop rules use it.</summary>
    static readonly (string Table, string Text, bool Tabletop)[] Systems =
    {
        ("fork_classfeat", "The pack's new classes and races, and the redone abilities of old classes", false),
        ("fork_psionics", "New psionics (PRC8's psionics are played instead)", true),
        ("fork_race_pnp", "Race data and race abilities by the 3.5 books", true),
        ("fork_splvl_pnp", "Spell levels and domain spells by the 3.5 books", true),
        ("fork_metamagic", "The added metamagic feats", true),
        ("fork_maneuver", "The added combat actions and the engine's own grapple, trip, disarm and charge", true),
        ("fork_grab", "The special grabs of races and monsters", true),
        ("fork_language", "Languages", true),
        ("fork_age", "Aging", true),
        ("fork_dragon", "Dragon player races growing through their age categories", false),
        ("fork_prcsw_pnp", "PRC8's spells set to work by the books", true),
    };

    /// <summary>What the module lacks under the rules in force; empty with the pack.</summary>
    public static List<string> Missing(World w) => Systems
        .Where(s => (!s.Tabletop || ForkClassRules.Pnp(w))
            && w.Resources.TwoDA(s.Table).RowCount == 0)
        .Select(s => s.Text).ToList();

    /// <summary>
    /// What of this character the module can't play: classes whose stored powers it doesn't show (the new psionics and
    /// the like keep them where a class without spells has none), and levels or a race it doesn't have at all.
    /// </summary>
    public static (List<string> HiddenPowers, int UnknownLevels, bool UnknownRace) Lost(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        var races = w.Resources.TwoDA("racialtypes");
        var hidden = new List<string>();
        int unknown = 0;
        foreach (var k in c.Classes)
        {
            if (k.Level <= 0) continue;
            if (k.Class >= classes.RowCount || classes.IsEmpty(k.Class, "Label")) { unknown += k.Level; continue; }
            if (k.KnownSpells.Any(l => l.Count > 0) && !CreatureRules.IsSpellCaster(w, k.Class)
                && !ForkPsionics.IsManifester(w, k.Class) && !PrcManeuvers.Exists(w, k.Class))
                hidden.Add(ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)classes.GetInt(k.Class, "Name", 0)))));
        }
        return (hidden, unknown, c.Race >= races.RowCount || races.IsEmpty(c.Race, "Label"));
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Creature, object> Told = new();

    /// <summary>Tells the player's client, once per character, what the module lacks.</summary>
    public static void Offer(World w, Creature pc)
    {
        if (!pc.IsPC || Told.TryGetValue(pc, out _)) return;
        Told.Add(pc, new object());
        var missing = Missing(w);
        if (missing.Count == 0) return;
        var (hidden, unknown, race) = Lost(w, pc);
        w.Output?.Notify(NotifyKind, pc, new { systems = missing, hiddenPowers = hidden, unknownLevels = unknown, unknownRace = race }, pc);
    }
}
