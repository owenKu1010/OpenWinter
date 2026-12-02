using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Caster levels a creature has in a spellcasting class beyond its levels in it and in prestige classes: a true dragon's
/// innate sorcerer casting by age (Monster Manual 3.5 dragon entries, Draconomicon p.86-97: "casts spells as an N-level
/// sorcerer", stacking with levels it takes in sorcerer), and whatever a system adds. Both rule sets.
/// <para>
/// They count wherever the class's caster level counts: <see cref="CreatureRules.CasterLevel"/> (so spell slots per day
/// and the caster level of its spells), the row of its spells-known table, and PRC's caster level while its spells run.
/// The creature needs at least one level in that class, which holds its spellbook.
/// </para>
/// <para>
/// A dragon's levels go to Sorcerer, or, with a feat listed in fork_castshift (Feat) — the Draconomicon's divine
/// transformations of the dragon priesthoods — to the first divine spellcasting class it has.
/// </para>
/// </summary>
public static class ForkExtraCasterLevels
{
    public const string ShiftTable = "fork_castshift";
    /// <summary>Module scripts or engine systems: (world, creature, class) → levels added to that class.</summary>
    public static readonly List<Func<World, Creature, int, int>> Providers = new();

    /// <summary>The caster levels the creature has in the class from these sources (0 none).</summary>
    public static int For(World w, Creature c, int cls)
    {
        int n = Dragon(w, c, cls);
        foreach (var p in Providers) n += p(w, c, cls);
        return Math.Max(0, n);
    }

    /// <summary>The class a true dragon's innate casting goes to: Sorcerer, or its divine class after a divine transformation.</summary>
    public static int DragonClass(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ShiftTable);
        bool shifted = false;
        for (int r = 0; r < t.RowCount && !shifted; r++)
            shifted = t.GetInt(r, "Feat", -1) is >= 0 and var f && CreatureRules.HasFeat(w, c, f, ignoreUses: true);
        if (!shifted) return NwRules.ClassSorcerer;
        var classes = w.Resources.TwoDA("classes");
        var divine = c.Classes.FirstOrDefault(k => CreatureRules.IsSpellCaster(w, k.Class) && classes.GetInt(k.Class, "Arcane") == 0);
        return divine?.Class ?? NwRules.ClassSorcerer;
    }

    static int Dragon(World w, Creature c, int cls)
    {
        int levels = ForkDragons.InnateCasterLevel(w, c);
        return levels > 0 && DragonClass(w, c) == cls ? levels : 0;
    }
}
