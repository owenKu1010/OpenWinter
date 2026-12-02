using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The claws and bites of a race (a fork addition, tabletop rules: OW_RULES_CLASSIC turns them off; they use no item slot).
/// fork_natural.2da, one row for each kind: Race, Name (a strref; **** for the base item's), BaseItem (a baseitems.2da creature weapon), Count, NumDice, Die,
/// Secondary (1: a secondary attack of the race) and Armed (how many of them also strike beside held weapons).
/// 3.5 (Monster Manual, natural weapons): bare-handed they are the attacks, the primary ones at the full bonus and with
/// Strength (half as much again for a creature's only one), the secondary ones at -5 and with half Strength, however high
/// the base attack. Beside a melee weapon, or the fists of one trained to use them, all are secondary. Haste gives one
/// more of the first. A creature with creature weapons in its slots (a form, a monster) uses those.
/// <para>Creature weapons in the slots (request 230): when any of them has the item local int
/// <see cref="SecondaryLocal"/> or <see cref="CountLocal"/>, the round is the 3.5 one too: each slot's weapon strikes
/// <see cref="CountLocal"/> times (default 1; 0 = not at all), whatever the base attack, the primary ones at the full
/// bonus, the secondary ones (<see cref="SecondaryLocal"/> 1) at -5 and with half Strength unless OW_NATURAL_STR says
/// otherwise. Without those locals the slots are used as before (one weapon a swing of the base attack's iterations).
/// A creature with the local int <see cref="MultiattackLocal"/> (Multiattack, MM p.304) takes -2 on its secondary
/// natural attacks instead of -5, from the slots and from fork_natural alike.</para>
/// </summary>
public static class NaturalWeapons
{
    public const string Table = "fork_natural";
    public const int SecondaryPenalty = 5;
    const string StrengthLocal = "OW_NATURAL_STR";
    /// <summary>Creature weapon item local int: 1 = a secondary natural attack (-5, half Strength).</summary>
    public const string SecondaryLocal = "OW_NATURAL_SECONDARY";
    /// <summary>Creature weapon item local int: how many times it strikes each round (a thoqqua's claws: one item, 3).</summary>
    public const string CountLocal = "OW_NATURAL_COUNT";
    /// <summary>Creature local int: Multiattack, secondary natural attacks at -2.</summary>
    public const string MultiattackLocal = "OW_MULTIATTACK";
    public const int MultiattackPenalty = 2;

    /// <summary>The penalty of the creature's secondary natural attacks: -5, or -2 with Multiattack.</summary>
    public static int SecondaryOf(Creature c) => c.Locals.Ints.GetValueOrDefault(MultiattackLocal) != 0 ? MultiattackPenalty : SecondaryPenalty;

    static bool Marked(Item i) => i.Locals.Ints.ContainsKey(SecondaryLocal) || i.Locals.Ints.ContainsKey(CountLocal);
    static bool IsSecondary(Item i) => i.Locals.Ints.GetValueOrDefault(SecondaryLocal) != 0;

    /// <summary>
    /// The 3.5 round of the creature weapons in the slots, when they are marked (tabletop rules); null when they aren't
    /// and the slots are used as before.
    /// </summary>
    public static List<PlannedAttack>? Slots(World w, Creature c, IReadOnlyList<Item> slots, int extra, bool single)
    {
        if (slots.Count == 0 || !ForkClassRules.Pnp(w) || !slots.Any(Marked)) return null;
        int secondary = SecondaryOf(c);
        var list = new List<PlannedAttack>();
        foreach (var item in slots.OrderBy(IsSecondary))
            for (int i = 0, n = Math.Max(0, item.Locals.Ints.GetValueOrDefault(CountLocal, 1)); i < n; i++)
                list.Add(new() { Weapon = item, Penalty = IsSecondary(item) ? secondary : 0 });
        if (list.Count == 0) return null;
        if (single) list.RemoveRange(1, list.Count - 1);
        for (int i = 0; i < extra; i++) list.Add(new() { Weapon = list[0].Weapon, Extra = true });
        return list;
    }
    const int HalfStrength = 1, FullStrength = 2, MoreStrength = 3;

    public sealed record Kind(int Row, int Count, bool Secondary, int Armed);

    static readonly ConditionalWeakTable<World, Dictionary<(int, int), Item>> Made = new();

    /// <summary>What the creature's race has, primary attacks first.</summary>
    public static List<Kind> Of(World w, Creature c)
    {
        var kinds = new List<Kind>();
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !ForkClassRules.Pnp(w)) return kinds;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Race", -1) == c.Race)
                kinds.Add(new(r, Math.Max(0, t.GetInt(r, "Count", 1)), t.GetInt(r, "Secondary", 0) != 0, Math.Max(0, t.GetInt(r, "Armed", 0))));
        return kinds.OrderBy(k => k.Secondary).ToList();
    }

    /// <summary>The fists are weapons: the creature strikes with them and with its natural weapons after.</summary>
    static bool TrainedFists(World w, Creature c) =>
        CreatureRules.ClassLevel(c, NwRules.ClassMonk) > 0 || CreatureRules.HasFeat(w, c, CombatK.FeatImprovedUnarmedStrike, ignoreUses: true);

    /// <summary>The attacks that replace the bare fists, the extra ones (haste and the like) last; null when they don't.</summary>
    public static List<PlannedAttack>? Round(World w, CreatureCombatRules rules, Creature c, int extra, bool single)
    {
        var kinds = Of(w, c).Where(k => k.Count > 0).ToList();
        if (kinds.Count == 0 || kinds[0].Secondary || rules.Weapons(c) is not (null, _, { Count: 0 }) || TrainedFists(w, c)) return null;
        bool only = kinds.Count == 1 && kinds[0].Count == 1;
        int secondary = SecondaryOf(c);
        var list = new List<PlannedAttack>();
        foreach (var k in kinds)
            for (int i = 0; i < k.Count; i++)
                list.Add(new()
                {
                    Weapon = Make(w, k.Row, k.Secondary ? HalfStrength : only ? MoreStrength : FullStrength),
                    Penalty = k.Secondary ? secondary : 0,
                });
        if (single) list.RemoveRange(1, list.Count - 1);
        for (int i = 0; i < extra; i++) list.Add(new() { Weapon = list[0].Weapon, Extra = true });
        return list;
    }

    /// <summary>The secondary attacks beside melee weapons or trained fists.</summary>
    public static IEnumerable<PlannedAttack> Beside(World w, CreatureCombatRules rules, Creature c)
    {
        var kinds = Of(w, c);
        if (kinds.Count == 0) yield break;
        var (main, _, creature) = rules.Weapons(c);
        if (creature.Count > 0 || (main != null && rules.Stats(main).Ranged)) yield break;
        foreach (var k in kinds)
            for (int i = 0; i < (main == null ? k.Count : k.Armed); i++)
                yield return new() { Weapon = Make(w, k.Row, HalfStrength), Penalty = SecondaryOf(c) };
    }

    /// <summary>The weapon of a single attack (an attack of opportunity): the main hand's, else the first natural one, else the fist (null).</summary>
    public static Item? Single(World w, CreatureCombatRules rules, Creature c) =>
        rules.Weapons(c).Main ?? Round(w, rules, c, 0, single: true)?[0].Weapon;

    public static bool Is(Item? weapon) => weapon != null && weapon.Locals.Ints.ContainsKey(StrengthLocal);

    /// <summary>A natural weapon's Strength part of its damage, from the creature's modifier; null for other weapons.</summary>
    public static int? Strength(Item? weapon, int modifier)
    {
        if (weapon == null) return null;
        if (!weapon.Locals.Ints.TryGetValue(StrengthLocal, out int part))
        {
            if (!IsSecondary(weapon)) return null;
            part = HalfStrength;   // a secondary creature weapon in a slot (request 230)
        }
        return modifier <= 0 ? modifier : modifier * part / 2;
    }

    // Not in the world: a creature weapon with the row's dice as its monster damage.
    static Item Make(World w, int row, int strength)
    {
        var made = Made.GetOrCreateValue(w);
        if (made.TryGetValue((row, strength), out var item)) return item;
        var t = w.Resources.TwoDA(Table);
        var costs = w.Resources.TwoDA("iprp_monstcost");
        int dice = t.GetInt(row, "NumDice", 1), die = t.GetInt(row, "Die", 3), cost = -1;
        for (int r = 1; r < costs.RowCount && cost < 0; r++)
            if (costs.GetInt(r, "NumDice", -1) == dice && costs.GetInt(r, "Die", -1) == die) cost = r;
        int baseItem = t.GetInt(row, "BaseItem", 70), name = t.GetInt(row, "Name", w.Resources.TwoDA("baseitems").GetInt(baseItem, "Name", -1));
        item = new Item { BaseItem = baseItem, Name = new LocString { StrRef = name }, Identified = true, Droppable = false };
        if (cost > 0) item.Properties.Add(new ItemProperty { Type = CombatK.IpMonsterDamage, CostTableValue = cost });
        item.Locals.Ints[StrengthLocal] = strength;
        return made[(row, strength)] = item;
    }
}
