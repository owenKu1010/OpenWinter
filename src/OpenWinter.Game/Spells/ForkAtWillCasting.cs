using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Known spells cast at will (request 362): classes.2da ForkAtWill = 1 marks a class (Warlock, Truenamer, Shadowcaster
/// and their prestige classes in PRC8) whose known spells (Creature class KnownSpells, as for a sorcerer) are cast without
/// a spell slot and without preparing: the engine spends nothing and limits nothing. Uses per day and checks are the
/// spell script's own business (PRC's UseInvocation, UseUtterance, UseMystery). The class needn't be a spell caster in
/// classes.2da (SpellCaster 0). A known spell with sub-radial spells (spells.2da SubRadSpell1..5) casts any of them.
/// Metamagic does not apply. The ordinary cast request carries it: its class is the class to cast as.
/// </summary>
public static class ForkAtWillCasting
{
    public const string Column = "ForkAtWill";

    public static bool Is(World w, int cls) =>
        cls >= 0 && cls < w.Resources.TwoDA("classes").RowCount && w.Resources.TwoDA("classes").GetInt(cls, Column, 0) != 0;

    /// <summary>The level at which the class knows the spell (itself or as a sub-radial of a known one), else -1.</summary>
    public static int KnownLevel(World w, CreatureClass cc, int spell)
    {
        for (int level = 0; level < cc.KnownSpells.Length; level++)
        {
            var known = cc.KnownSpells[level];
            if (known.Contains(spell)) return level;
            var spells = w.Resources.TwoDA("spells");
            foreach (int parent in known)
                for (int i = 1; i <= 5; i++)
                    if (parent >= 0 && parent < spells.RowCount && spells.GetInt(parent, "SubRadSpell" + i, -1) == spell) return level;
        }
        return -1;
    }

    /// <summary>The slot-free cast of <paramref name="spell"/> as class position <paramref name="ci"/>, or null.</summary>
    public static SpellSlot? Find(World w, Creature c, int ci, int spell, int meta)
    {
        var cc = c.Classes[ci];
        if (!Is(w, cc.Class) || meta is not (SpellSlots.MetaAny or NwRules.MetaNone)) return null;
        int level = KnownLevel(w, cc, spell);
        if (level < 0) return null;
        int cl = SpellSlots.ClassCasterLevel(w, c, cc.Class);
        return new SpellSlot
        {
            Kind = SlotKind.Known, ClassIndex = ci, Class = cc.Class, SlotLevel = level, SpellLevel = level, Meta = NwRules.MetaNone,
            AtWill = true, CasterLevel = Math.Max(1, cl > 0 ? cl : cc.Level + Rules.ForkLevelBoost.Caster(c)),
        };
    }
}
