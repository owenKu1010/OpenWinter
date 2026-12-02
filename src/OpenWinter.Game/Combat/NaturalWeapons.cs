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
/// A row may instead (or also) name a Feat, or a Class and MinLevel, the creature must have: an elemental savant's slam.
/// DamageType and DamageDice (iprp_damagetype and iprp_damagecost rows) add damage of another kind to each hit (a fire
/// elemental's 1d6 fire). Iterative 1: bare-handed it is struck like a weapon, in the place of the fist, once for each
/// attack the base attack gives. Classic 1: the row counts under classic rules too.
/// 3.5 (Monster Manual, natural weapons): bare-handed they are the attacks, the primary ones at the full bonus and with
/// Strength (half as much again for a creature's only one), the secondary ones at -5 and with half Strength, however high
/// the base attack. Beside a melee weapon, or the fists of one trained to use them, all are secondary. Haste gives one
/// more of the first. A creature with creature weapons in its slots (a form, a monster) uses those.
/// </summary>
public static class NaturalWeapons
{
    public const string Table = "fork_natural";
    public const int SecondaryPenalty = 5;
    const string StrengthLocal = "OW_NATURAL_STR";
    const int HalfStrength = 1, FullStrength = 2, MoreStrength = 3;

    public sealed record Kind(int Row, int Count, bool Secondary, int Armed, bool Iterative = false);

    static readonly ConditionalWeakTable<World, Dictionary<(int, int), Item>> Made = new();

    /// <summary>What the creature's race has, primary attacks first.</summary>
    public static List<Kind> Of(World w, Creature c)
    {
        var kinds = new List<Kind>();
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return kinds;
        bool tabletop = ForkClassRules.Pnp(w);
        for (int r = 0; r < t.RowCount; r++)
        {
            int race = t.GetInt(r, "Race", -1), feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (race < 0 && feat < 0 && cls < 0) continue;
            if (!tabletop && t.GetInt(r, "Classic", 0) == 0) continue;
            if (race >= 0 && race != Rules.ForkRaceOverlay.TraitRace(c)) continue;   // a race laid over takes its own away
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            kinds.Add(new(r, Math.Max(0, t.GetInt(r, "Count", 1)), t.GetInt(r, "Secondary", 0) != 0, Math.Max(0, t.GetInt(r, "Armed", 0)), t.GetInt(r, "Iterative", 0) != 0));
        }
        return kinds.OrderBy(k => k.Secondary).ToList();
    }

    /// <summary>The fists are weapons: the creature strikes with them and with its natural weapons after.</summary>
    static bool TrainedFists(World w, Creature c) =>
        CreatureRules.ClassLevel(c, NwRules.ClassMonk) > 0 || CreatureRules.HasFeat(w, c, CombatK.FeatImprovedUnarmedStrike, ignoreUses: true);

    /// <summary>The attacks that replace the bare fists, the extra ones (haste and the like) last; null when they don't.</summary>
    public static List<PlannedAttack>? Round(World w, CreatureCombatRules rules, Creature c, int extra, bool single)
    {
        var kinds = Of(w, c).Where(k => k.Count > 0).ToList();
        // an Iterative one alone is no routine (it is the fist's weapon); beside a race's primary ones it is one more of them
        if (!kinds.Any(k => !k.Iterative && !k.Secondary) || rules.Weapons(c) is not (null, _, { Count: 0 }) || TrainedFists(w, c)) return null;
        bool only = kinds.Count == 1 && kinds[0].Count == 1;
        var list = new List<PlannedAttack>();
        foreach (var k in kinds)
            for (int i = 0; i < k.Count; i++)
                list.Add(new()
                {
                    Weapon = Make(w, k.Row, k.Secondary ? HalfStrength : only ? MoreStrength : FullStrength),
                    Penalty = k.Secondary ? SecondaryPenalty : 0,
                });
        if (single) list.RemoveRange(1, list.Count - 1);
        for (int i = 0; i < extra; i++) list.Add(new() { Weapon = list[0].Weapon, Extra = true });
        return list;
    }

    /// <summary>The natural weapon a bare-handed creature strikes with as with a weapon (an Iterative row), in the place of its fist; null when none.</summary>
    public static Item? Fist(World w, CreatureCombatRules rules, Creature c)
    {
        if (rules.Weapons(c) is not (null, _, { Count: 0 }) || TrainedFists(w, c)) return null;
        Item? fist = null;
        foreach (var k in Of(w, c))
        {
            if (k.Count == 0) continue;
            if (!k.Iterative && !k.Secondary) return null;                 // the race's own routine
            if (k.Iterative) fist ??= Make(w, k.Row, FullStrength);
        }
        return fist;
    }

    /// <summary>The secondary attacks beside melee weapons or trained fists.</summary>
    public static IEnumerable<PlannedAttack> Beside(World w, CreatureCombatRules rules, Creature c)
    {
        var kinds = Of(w, c);
        if (kinds.Count == 0) yield break;
        var (main, _, creature) = rules.Weapons(c);
        if (creature.Count > 0 || (main != null && rules.Stats(main).Ranged)) yield break;
        bool struck = main == null && Fist(w, rules, c) != null;          // an Iterative one is already the round's weapon
        foreach (var k in kinds)
            for (int i = 0; i < (main == null ? k.Iterative && struck ? 0 : k.Count : k.Armed); i++)
                yield return new() { Weapon = Make(w, k.Row, HalfStrength), Penalty = SecondaryPenalty };
    }

    /// <summary>The weapon of a single attack (an attack of opportunity): the main hand's, else the first natural one, else the fist (null).</summary>
    public static Item? Single(World w, CreatureCombatRules rules, Creature c) =>
        rules.Weapons(c).Main ?? Round(w, rules, c, 0, single: true)?[0].Weapon ?? Fist(w, rules, c);

    public static bool Is(Item? weapon) => weapon != null && weapon.Locals.Ints.ContainsKey(StrengthLocal);

    /// <summary>A natural weapon's Strength part of its damage, from the creature's modifier; null for other weapons.</summary>
    public static int? Strength(Item? weapon, int modifier) =>
        weapon == null || !weapon.Locals.Ints.TryGetValue(StrengthLocal, out int part) ? null : modifier <= 0 ? modifier : modifier * part / 2;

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
        if (t.GetInt(row, "DamageType", -1) is >= 0 and var kind && t.GetInt(row, "DamageDice", 0) is > 0 and var more)
            item.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = kind, CostTableValue = more });
        item.Locals.Ints[StrengthLocal] = strength;
        return made[(row, strength)] = item;
    }
}
