using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Caster levels a creature has in a spellcasting class beyond its levels in it and in prestige classes: a true dragon's
/// innate sorcerer casting by age (Monster Manual 3.5 dragon entries, Draconomicon p.86-97: "casts spells as an N-level
/// sorcerer", stacking with levels it takes in sorcerer), and whatever a system adds. Both rule sets.
/// <para>
/// They count wherever the class's caster level counts: <see cref="CreatureRules.CasterLevel"/> (so spell slots per day
/// and the caster level of its spells), the row of its spells-known table, and PRC's caster level while its spells run.
/// The creature needs at least one level in that class, which holds its spellbook (a dragon has its racial class).
/// </para>
/// <para>
/// A dragon's levels go to Sorcerer when it has sorcerer levels; a dragon without any casts with its racial class
/// (classes.2da row 18, <see cref="DragonRow"/>, whose levels are its Hit Dice), which a module gives the sorcerer's
/// tables (SpellCaster, SpellGainTable, SpellKnownTable, SpellTableColumn, SpellcastingAbil, MemorizesSpells, Arcane).
/// That row's own levels never count as caster levels, so a dragon the table doesn't know casts nothing with it. Its
/// first sorcerer level takes the spells the dragon knew with that row (<see cref="MoveToSorcerer"/>). With a feat listed
/// in fork_castshift (Feat) — the Draconomicon's divine transformations of the dragon priesthoods — they go to the first
/// divine spellcasting class it has instead, or the one the player chose (request 445: the creature int
/// <see cref="ChoiceLocal"/> holds the class row + 1; the request and notify "cast-shift", the NWNX functions CastShiftClass
/// and ChooseCastShiftClass; a choice the creature no longer fits, or none, means the first one; a divine class taken later can be chosen too).
/// </para>
/// </summary>
public static class ForkExtraCasterLevels
{
    public const string ShiftTable = "fork_castshift", ChoiceLocal = "OW_CASTSHIFT_CLASS", NotifyKind = "cast-shift";
    /// <summary>Module scripts or engine systems: (world, creature, class) → levels added to that class.</summary>
    public static readonly List<Func<World, Creature, int, int>> Providers = new();

    /// <summary>The caster levels the creature has in the class from these sources (0 none).</summary>
    public static int For(World w, Creature c, int cls)
    {
        int n = Dragon(w, c, cls) + ForkRaceCast.Levels(w, c, cls);
        foreach (var p in Providers) n += p(w, c, cls);
        return Math.Max(0, n);
    }

    /// <summary>The racial class of dragons (classes.2da row 18): a pure dragon's innate casting goes to it.</summary>
    public const int DragonRow = ForkDragons.DragonClass;

    /// <summary>
    /// The class a true dragon's innate casting goes to: its divine class after a divine transformation; else Sorcerer
    /// when it has sorcerer levels; else its racial class when the module made that a spellcasting class.
    /// </summary>
    public static int DragonClass(World w, Creature c)
    {
        if (Shifted(w, c))
        {
            var divine = DivineClasses(w, c);
            int chosen = c.Locals.Ints.GetValueOrDefault(ChoiceLocal) - 1;
            if (divine.Contains(chosen)) return chosen;
            if (divine.Count > 0) return divine[0];
        }
        if (CreatureRules.ClassLevel(c, NwRules.ClassSorcerer) <= 0 && CreatureRules.ClassLevel(c, DragonRow) > 0
            && CreatureRules.IsSpellCaster(w, DragonRow)) return DragonRow;
        return NwRules.ClassSorcerer;
    }

    /// <summary>The creature holds a feat of fork_castshift (a divine transformation).</summary>
    public static bool Shifted(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ShiftTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var f && CreatureRules.HasFeat(w, c, f, ignoreUses: true)) return true;
        return false;
    }

    /// <summary>The divine spellcasting classes the creature has levels in, in the order it took them.</summary>
    public static List<int> DivineClasses(World w, Creature c) =>
        c.Classes.Where(k => k.Level > 0 && k.Class != DragonRow && CreatureRules.IsSpellCaster(w, k.Class) && !Progression.ForkVariantEffects.IsArcane(w, c, k.Class))
            .Select(k => k.Class).Distinct().ToList();

    /// <summary>Chooses the divine class the transformed dragon's levels go to (-1 back to the first). False when it is not one the creature has.</summary>
    public static bool Choose(World w, Creature c, int cls)
    {
        if (cls >= 0 && !DivineClasses(w, c).Contains(cls)) return false;
        if (cls < 0) c.Locals.Ints.Remove(ChoiceLocal); else c.Locals.Ints[ChoiceLocal] = cls + 1;
        c.Locals.Touch(ChoiceLocal);
        w.MarkChanged(c);
        CreatureRules.SyncHitPoints(w, c);
        return true;
    }

    public static Dictionary<string, object?> Describe(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        var options = DivineClasses(w, c).Select(k => new { @class = k, name = w.Resources.TlkString((uint)classes.GetInt(k, "Name")), level = CreatureRules.ClassLevel(c, k) }).ToList();
        bool shifted = Shifted(w, c);
        return new Dictionary<string, object?> { ["shifted"] = shifted, ["options"] = options, ["chosen"] = shifted && options.Count > 0 ? DragonClass(w, c) : -1 };
    }

    [ClientRequest(NotifyKind)]
    static void Ask(Request r)
    {
        if (r.Str("action").Equals("choose", StringComparison.OrdinalIgnoreCase) && !Choose(r.World, r.Player, r.Int("class", -1)))
            r.World.Output?.SendMessage(r.Player, "You can't do that.");
        r.World.Output?.Notify(NotifyKind, r.Player, Describe(r.World, r.Player), r.Player);
    }

    /// <summary>The creature's own levels in the class that count as caster levels: none for the dragons' racial class.</summary>
    public static int OwnLevels(Creature c, int cls) => cls == DragonRow ? 0 : CreatureRules.ClassLevel(c, cls);

    /// <summary>
    /// As <see cref="OwnLevels(Creature,int)"/>, and a monster class that casts at part of its level (fork_monclass CastLevel: the winged
    /// serpent casts as a bard of half its class level, Planar Handbook p.25) counts the row's caster levels instead (request 561; tabletop rules).
    /// </summary>
    public static int OwnLevels(World w, Creature c, int cls) => ForkMonsterClass.CasterLevel(w, c, cls) is >= 0 and var part ? part : OwnLevels(c, cls);

    /// <summary>Whether the class casts for this creature: any spellcasting class but the dragons' racial class, which casts only with innate levels.</summary>
    public static bool Casts(World w, Creature c, int cls) => cls != DragonRow || For(w, c, cls) > 0;

    /// <summary>
    /// A dragon that just took its first sorcerer level: the spells it knew with its racial class become the sorcerer's
    /// (the same spellbook, not a second one). Called as the level is planned and as it is taken.
    /// </summary>
    public static void MoveToSorcerer(World w, Creature c)
    {
        var from = c.Classes.FirstOrDefault(k => k.Class == DragonRow);
        var to = c.Classes.FirstOrDefault(k => k.Class == NwRules.ClassSorcerer);
        if (from == null || to == null || to.Level <= 0 || DragonClass(w, c) != NwRules.ClassSorcerer) return;
        for (int l = 0; l < 10; l++)
        {
            foreach (int sp in from.KnownSpells[l]) if (!to.KnownSpells[l].Contains(sp)) to.KnownSpells[l].Add(sp);
            from.KnownSpells[l].Clear();
        }
    }

    static int Dragon(World w, Creature c, int cls)
    {
        int levels = ForkDragons.InnateCasterLevel(w, c);
        return levels > 0 && DragonClass(w, c) == cls ? levels : 0;
    }
}
