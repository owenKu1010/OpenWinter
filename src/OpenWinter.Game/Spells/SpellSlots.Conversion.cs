using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Spontaneous conversion: a prepared spell given up for another. By the book a good cleric converts into the cure
/// spells, an evil one into the inflict ones, a neutral one into either as the host chose
/// (<see cref="World.NeutralClericsInflict"/>), and a druid into Summon Nature's Ally (Summon Creature where the rules
/// have no such spell); any prepared spell of the same or a higher level that isn't a domain spell can go.
/// Under classic rules it is the data's (spells.2da SpontaneouslyCast, classes.2da CanCastSpontaneously) and a spell of
/// exactly that level. With 5th edition preparation a use of the level is spent and the prepared spell stays.
/// </summary>
public static partial class SpellSlots
{
    static bool ConvertsInto(World w, Creature c, CreatureClass cc, int spell)
    {
        if (!w.Pnp(PnpRule.Conversion)) return SpellTable.SpontaneouslyCast(w, spell) && CanSpontaneouslyConvert(w, cc.Class);
        if (cc.Class == NwRules.ClassCleric)
        {
            bool inflicts = c.GoodEvil <= 30 || c.GoodEvil < 70 && w.NeutralClericsInflict;
            return Words(w, spell).Contains(inflicts ? "Inflict" : "Cure", StringComparer.OrdinalIgnoreCase);
        }
        if (cc.Class == NwRules.ClassDruid)
        {
            int level = CreatureRules.SpellLevelForClass(w, cc.Class, spell);
            return IsNaturesAlly(w, spell) || IsSummonCreature(w, spell) && level >= 0
                && !ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Any(s => IsNaturesAlly(w, s));
        }
        return SpellTable.SpontaneouslyCast(w, spell) && CanSpontaneouslyConvert(w, cc.Class);
    }

    static string[] Words(World w, int spell) => SpellTable.Get(w, spell, "Label").Split('_');
    static bool IsNaturesAlly(World w, int spell) => SpellTable.Get(w, spell, "Label").Contains("SUMMON_NATURE", StringComparison.OrdinalIgnoreCase);
    static bool IsSummonCreature(World w, int spell) => SpellTable.Get(w, spell, "Label").StartsWith("Summon_Creature_", StringComparison.OrdinalIgnoreCase);

    /// <summary>What can be given up for a conversion that needs a slot of <paramref name="needed"/>, lowest level first: one entry a use.</summary>
    static IEnumerable<(int Level, int Index)> Burnable(World w, Creature c, int ci, int needed, int only = -1)
    {
        int last = w.Pnp(PnpRule.Conversion) ? 9 : needed;
        for (int level = needed; level <= last; level++)
        {
            if (w.FiveESpellPrep)
            {
                for (int n = CreatureRules.SlotsLeft(w, c, ci, level); n > 0; n--) yield return (level, -1);
                continue;
            }
            var list = c.Classes[ci].Memorized[level];
            for (int i = 0; i < list.Count; i++)
                if (list[i].Spell >= 0 && (only < 0 || list[i].Spell == only) && list[i].Ready && !c.DomainSlots.Contains((ci, level, i))) yield return (level, i);
        }
    }

    /// <summary>The spells a prepared class can convert into, with how many prepared spells could go for each.</summary>
    public static List<(int Spell, int Level, int Uses)> Conversions(World w, Creature c, int ci)
    {
        var result = new List<(int, int, int)>();
        var cc = c.Classes[ci];
        if (!CreatureRules.MemorizesSpells(w, cc.Class)) return result;
        // ponytail: the listing only looks at classes that have conversions at all, so wizards' long lists aren't walked
        var feats = ForkSpont.Of(w, c, cc);
        // Request 696 G: a singer is offered every spell of the levels it casts (shown ready: the day's limit only brings the headache).
        if (Rules.ForkSongCast.Has(w, c, cc.Class))
        {
            for (int level = 0; level < 10; level++)
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) > 0 && !Rules.ForkSongCast.Banned(w, c, level))
                    foreach (int spell in ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Distinct())
                        if (SpellTable.Exists(w, spell))
                            result.Add((spell, level, Math.Max(1, CreatureRules.SpellSlots(w, c, cc.Class, level) - Rules.ForkSongCast.Used(w, c, ci, level))));
            return result;
        }
        if (cc.Class is not (NwRules.ClassCleric or NwRules.ClassDruid) && !CanSpontaneouslyConvert(w, cc.Class))
            return feats.Select(x => (x.Spell, x.Level, Burnable(w, c, ci, x.Level, x.From).Count())).ToList();
        for (int level = 0; level < 10; level++)
            foreach (int spell in ProgressionRules.ClassSpells(w, cc.Class, level, cc.School).Distinct())
                if (SpellTable.Exists(w, spell) && ConvertsInto(w, c, cc, spell)) result.Add((spell, level, Burnable(w, c, ci, level).Count()));
        foreach (var (spell, level, from) in feats)
            if (SpellTable.Exists(w, spell) && !result.Any(x => x.Item1 == spell)) result.Add((spell, level, Burnable(w, c, ci, level, from).Count()));
        return result;
    }
}
