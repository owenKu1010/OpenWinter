using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Class feats described in tables rather than in code (a fork addition; first made for the loremaster's secrets, Dungeon
/// Master's Guide 191-192). A module without the tables is unaffected.
/// </summary>
public static class ForkFeatTables
{
    public const string HitPoints = "HP", Fortitude = "FORT", Reflex = "REF", Will = "WILL", Attack = "ATTACK", Dodge = "DODGE";

    /// <summary>The loremaster's Instant Mastery: the feat, the local its script leaves (skill + 1), and the ranks it gives.</summary>
    const int FeatInstantMastery = 27220, MasteryRanks = 4;
    const string MasteryLocal = "ZH_LM_SKILL";

    /// <summary>Ranks of a skill that no level bought and are still lawful.</summary>
    public static int InstantMastery(Creature c, int skill) =>
        c.Feats.Contains(FeatInstantMastery) && c.Locals.Ints.GetValueOrDefault(MasteryLocal) == skill + 1 ? MasteryRanks : 0;

    static bool Has(World w, Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>fork_featbonus.2da (Feat, Kind, Amount): flat bonuses of feats; different feats add up.</summary>
    public static int Bonus(World w, Creature c, string kind)
    {
        var t = w.Resources.TwoDA("fork_featbonus");
        int bonus = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase) && Has(w, c, t.GetInt(i, "Feat", -1))) bonus += t.GetInt(i, "Amount");
        return bonus;
    }

    /// <summary>fork_extrafeat.2da (Feat): taking this feat at a level gives a general feat to choose at the same level.</summary>
    public static int ExtraFeats(World w, IEnumerable<int> chosen)
    {
        var t = w.Resources.TwoDA("fork_extrafeat");
        if (t.RowCount == 0) return 0;
        var picks = chosen.ToHashSet();
        return Enumerable.Range(0, t.RowCount).Count(i => picks.Contains(t.GetInt(i, "Feat", -1)));
    }

    /// <summary>
    /// fork_slotfeat.2da (Feat, Level): one more spell slot of that level, as a high ability score gives it, so for a class
    /// that has the spell level and the ability for it. The book gives one slot: the class with the highest caster level gets it.
    /// </summary>
    public static int BonusSlots(World w, Creature c, int cls, int level)
    {
        var t = w.Resources.TwoDA("fork_slotfeat");
        int slots = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Level", -1) == level && Has(w, c, t.GetInt(i, "Feat", -1))) slots++;
        return slots > 0 && SlotClass(w, c, level) == cls ? slots : 0;
    }

    static int SlotClass(World w, Creature c, int level)
    {
        int best = -1, bestLevel = 0;
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class) || !HasSpellLevel(w, c, cc.Class, level)) continue;
            int caster = CreatureRules.CasterLevel(w, c, cc.Class);
            if (caster > bestLevel) (best, bestLevel) = (cc.Class, caster);
        }
        return best;
    }

    /// <summary>The class's spell table has the spell level now (a 0 counts) and the casting ability is high enough for it.</summary>
    static bool HasSpellLevel(World w, Creature c, int cls, int level)
    {
        var table = CreatureRules.ClassTable(w, cls, "SpellGainTable");
        int row = Math.Min(CreatureRules.CasterLevel(w, c, cls), table.RowCount) - 1;
        if (row < 0 || !int.TryParse(table.Get(row, $"SpellLevel{level}"), out _)) return false;
        int ability = NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(cls, "SpellcastingAbil"));
        if (ability < 0) ability = PrcCastingAbility.ForBonusSlots(cls);
        return ability < 0 || CreatureRules.AbilityScore(w, c, ability) >= 10 + level;
    }

    /// <summary>
    /// The different spells of a school the creature can cast, and the highest level among them: the spells known or in the
    /// spellbook, or the whole class list for a class that prepares from it, of each level it has slots for. Other classes'
    /// copies of a spell (the same name) count once, and so do the parts of a spell's menu.
    /// </summary>
    public static (int Count, int Highest) SchoolSpells(World w, Creature c, int school)
    {
        var spells = w.Resources.TwoDA("spells");
        var names = new HashSet<string>();
        int highest = -1;
        foreach (var cc in c.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool knows = ProgressionRules.HasKnownTable(w, cc.Class) || ProgressionRules.HasSpellbook(w, cc.Class);
            for (int level = 0; level <= 9; level++)
            {
                if (CreatureRules.SpellSlots(w, c, cc.Class, level) <= 0 && !(level == 0 && HasSpellLevel(w, c, cc.Class, 0))) continue;
                IEnumerable<int> list = knows ? cc.KnownSpells[level] : CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School);
                foreach (int spell in list)
                {
                    if (!SpellTable.Exists(w, spell) || SpellTable.School(w, spell) != school || spells.GetInt(spell, "Master", -1) >= 0) continue;
                    if (!ForkSchools.MayCast(w, c, cc.Class, spell)) continue;
                    names.Add(spells.Get(spell, "Name") is { Length: > 0 } name ? name : $"#{spell}");
                    highest = Math.Max(highest, level);
                }
            }
        }
        return (names.Count, highest);
    }
}
