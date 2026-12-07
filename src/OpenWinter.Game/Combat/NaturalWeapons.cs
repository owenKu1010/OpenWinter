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
/// A row may instead (or also) name a Feat, or a Class and MinLevel, the creature must have: an elemental savant's slam. An optional MaxLevel closes that range: two rows of one class, 3 to 8 at 1d6 and 9 up at 2d6, are never both on.
/// DamageType and DamageDice (iprp_damagetype and iprp_damagecost rows) add damage of another kind to each hit (a fire
/// elemental's 1d6 fire). Iterative 1: bare-handed it is struck like a weapon, in the place of the fist, once for each
/// attack the base attack gives. Classic 1: the row counts under classic rules too.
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
public static partial class NaturalWeapons
{
    public const string Table = "fork_natural";
    public const int SecondaryPenalty = 5;
    const string StrengthLocal = "OW_NATURAL_STR";
    /// <summary>Creature weapon item local int: 1 = a secondary natural attack (-5, half Strength).</summary>
    public const string SecondaryLocal = "OW_NATURAL_SECONDARY";
    /// <summary>Creature weapon item local int: how many times it strikes each round (a thoqqua's claws: one item, 3).</summary>
    public const string CountLocal = "OW_NATURAL_COUNT";
    /// <summary>
    /// Creature weapon item local int (request 376): a group number. Of the creature weapons in the slots with the same number only
    /// one is struck with each round (a crocodile's bite or its tail slap); see <see cref="Alternatives"/>.
    /// </summary>
    public const string AltLocal = "OW_NATURAL_ALT";
    /// <summary>Creature weapon item local int: 1 = this one holds the creature's grab, so against a smaller foe it is the pick.</summary>
    public const string AltGrabLocal = "OW_NATURAL_GRAB";
    /// <summary>
    /// Creature weapon item local int (request 383): a set number within the group of <see cref="AltLocal"/>. The group's choice is a whole set:
    /// all the weapons of the chosen set strike (an elephant's gore, or its slam and two stomps); one without a number is a set of its own.
    /// </summary>
    public const string SetLocal = "OW_NATURAL_SET";
    /// <summary>Creature local int OW_NATURAL_PICK_&lt;group&gt;: the 1-based place, in slot order, of the group's weapon the script or player chose; 0 or none leaves it to the creature.</summary>
    public const string PickLocal = "OW_NATURAL_PICK_";
    /// <summary>Creature local int: Multiattack, secondary natural attacks at -2.</summary>
    public const string MultiattackLocal = "OW_MULTIATTACK";
    public const int MultiattackPenalty = 2;
    /// <summary>Creature local int: the primary natural weapon attacks once more at -5 (an animal companion's, PHB p.36). Tabletop rules.</summary>
    public const string AgainLocal = "OW_PRIMARY_AGAIN";

    /// <summary>Adds that second attack with <paramref name="primary"/> to a round of natural attacks.</summary>
    public static void Again(World w, Creature c, List<PlannedAttack> list, Item? primary)
    {
        if (primary != null && c.Locals.Ints.GetValueOrDefault(AgainLocal) != 0 && ForkClassRules.Pnp(w))
            list.Add(new() { Weapon = primary, Penalty = SecondaryPenalty });
    }

    /// <summary>
    /// Creature local int (request 719 item 7, the arachnoid creature's extra limbs): how many more attacks it makes with a
    /// natural weapon of a limb, at that one's bonus. A weapon item local <see cref="LimbLocal"/> says it is a limb (1) or isn't (-1);
    /// else any is that isn't in the bite slot and isn't a piercing creature weapon. Tabletop rules.
    /// </summary>
    public const string ExtraLimbsLocal = "OW_EXTRA_LIMBS", LimbLocal = "OW_LIMB";
    const int PiercingCreatureWeapon = 70;

    static bool IsLimb(Creature c, Item i) => i.Locals.Ints.GetValueOrDefault(LimbLocal) is not 0 and var said
        ? said > 0
        : i.BaseItem != PiercingCreatureWeapon && c.Equipment.GetValueOrDefault(EquipSlot.CreatureBite) != i;

    /// <summary>Adds the extra limbs' attacks, after the first limb's, to a round of natural attacks.</summary>
    public static void Limbs(World w, Creature c, List<PlannedAttack> list)
    {
        int more = Math.Min(c.Locals.Ints.GetValueOrDefault(ExtraLimbsLocal), 8);
        if (more <= 0 || !ForkClassRules.Pnp(w)) return;
        int at = list.FindIndex(p => p.Weapon != null && IsLimb(c, p.Weapon));
        if (at < 0) return;
        var limb = list[at];
        int after = list.FindLastIndex(p => p.Weapon == limb.Weapon) + 1;
        list.InsertRange(after, Enumerable.Range(0, more).Select(_ => new PlannedAttack { Weapon = limb.Weapon, Penalty = limb.Penalty }));
    }

    /// <summary>The penalty of the creature's secondary natural attacks: -5, or -2 with Multiattack.</summary>
    public static int SecondaryOf(Creature c) => c.Locals.Ints.GetValueOrDefault(MultiattackLocal) != 0 ? MultiattackPenalty : SecondaryPenalty;

    /// <summary>The average of a weapon's monster damage dice (iprp_monstcost); 0 when it has none.</summary>
    static double Average(World w, Item i)
    {
        var costs = w.Resources.TwoDA("iprp_monstcost");
        foreach (var p in i.Properties)
            if (p.Type == CombatK.IpMonsterDamage && p.CostTableValue >= 0 && p.CostTableValue < costs.RowCount)
                return costs.GetInt(p.CostTableValue, "NumDice", 0) * (costs.GetInt(p.CostTableValue, "Die", 0) + 1) / 2.0;
        return 0;
    }

    /// <summary>
    /// Request 376 (tabletop rules): of the creature weapons that share an <see cref="AltLocal"/> number, each round strikes with one: the
    /// one the creature's <see cref="PickLocal"/> names, else (the one holding the grab, if the foe is smaller and it isn't grappling),
    /// else the one with the higher average damage. The others' attacks go; an extra attack (haste) that was theirs is the pick's.
    /// </summary>
    public static List<PlannedAttack> Alternatives(World w, Creature c, List<PlannedAttack> plan, Creature? foe)
    {
        if (!ForkClassRules.Pnp(w) || !plan.Any(p => p.Weapon != null && p.Weapon.Locals.Ints.GetValueOrDefault(AltLocal) > 0)) return plan;
        var chosen = new Dictionary<int, List<Item>>();
        foreach (var group in plan.Where(p => p.Weapon != null).Select(p => p.Weapon!).Distinct().GroupBy(i => i.Locals.Ints.GetValueOrDefault(AltLocal)).Where(g => g.Key > 0))
        {
            var members = group.ToList();
            // the sets: the weapons that share a number are one, each of the rest is alone
            var sets = members.Select((i, k) => (Item: i, Key: i.Locals.Ints.GetValueOrDefault(SetLocal) is > 0 and var n ? n : -(k + 1)))
                .GroupBy(x => x.Key).Select(g => (Numbered: g.Key > 0, Items: g.Select(x => x.Item).ToList())).ToList();
            int pick = c.Locals.Ints.GetValueOrDefault(PickLocal + group.Key);
            List<Item> best;
            if (pick >= 1 && pick <= members.Count) best = sets.First(s => s.Items.Contains(members[pick - 1])).Items;
            else
            {
                bool grab = foe != null && foe.Size < c.Size && w.System<CombatSystem>().GrappleHeldBy(c) == null;
                // a numbered set is worth all its strikes; a lone weapon, one
                double Worth((bool Numbered, List<Item> Items) s) => s.Items.Sum(i => Average(w, i) * (s.Numbered ? Math.Max(1, i.Locals.Ints.GetValueOrDefault(CountLocal, 1)) : 1));
                best = sets.OrderByDescending(s => grab && s.Items.Any(i => i.Locals.Ints.GetValueOrDefault(AltGrabLocal) != 0) ? 1 : 0).ThenByDescending(Worth).First().Items;
            }
            chosen[group.Key] = best;
        }
        var result = new List<PlannedAttack>();
        foreach (var p in plan)
        {
            int g = p.Weapon?.Locals.Ints.GetValueOrDefault(AltLocal) ?? 0;
            if (g <= 0 || !chosen.TryGetValue(g, out var keep) || keep.Contains(p.Weapon!)) { result.Add(p); continue; }
            if (p.Extra) { p.Weapon = keep[0]; result.Add(p); }
        }
        return result;
    }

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
        else
        {
            Again(w, c, list, list[0].Weapon);
            Limbs(w, c, list);
            BesideSlots(w, c, list);                    // 735-4
        }
        for (int i = 0; i < extra; i++) list.Add(new() { Weapon = list[0].Weapon, Extra = true });
        return list;
    }
    const int HalfStrength = 1, FullStrength = 2, MoreStrength = 3;

    /// <summary>Fixed is the dice of the row's Dice7 cell for the creature's size (NdM as N * 1000 + M; 0: none), StrHalves its Strength in halves (0: the usual).</summary>
    public sealed record Kind(int Row, int Count, bool Secondary, int Armed, bool Iterative = false, int Extra = 0, int Steps = 0, int Fixed = 0, int StrHalves = 0, ForkCombatGrants.NaturalSpec? Spec = null, bool Granted = false);

    static readonly ConditionalWeakTable<World, Dictionary<(int, int, int, int, int), Item>> Made = new();

    /// <summary>
    /// Request 735-4 (claws of darkness): natural attacks that hold no slot, written on the creature as "BaseItem,Count,NdM[,secondary]"
    /// with ';' between them. They strike even when all three creature weapon slots are taken. Tabletop rules only.
    /// </summary>
    public const string ExtraLocal = "OW_EXTRA_NATURAL";

    public static List<ForkCombatGrants.NaturalSpec> ExtraSpecs(Creature c)
    {
        var list = new List<ForkCombatGrants.NaturalSpec>();
        if (!c.Locals.Strings.TryGetValue(ExtraLocal, out var text)) return list;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = part.Split(',', StringSplitOptions.TrimEntries);
            if (p.Length < 3 || !int.TryParse(p[0], out int item) || !int.TryParse(p[1], out int count) || count is < 1 or > 8) continue;
            var dice = p[2].Split('d', 'D');
            if (dice.Length != 2 || !int.TryParse(dice[0], out int number) || !int.TryParse(dice[1], out int die) || number < 1 || die < 1) continue;
            // Then, in any order: "secondary", "full" (all of the Strength modifier), an energy all of its damage is (a name or DAMAGE_TYPE_*).
            bool secondary = false, full = false;
            int energy = 0;
            foreach (var word in p.Skip(3))
                if (word.Equals("secondary", StringComparison.OrdinalIgnoreCase)) secondary = true;
                else if (word.Equals("full", StringComparison.OrdinalIgnoreCase)) full = true;
                else if (Rules.ForkBonuses.DamageTypes.FirstOrDefault(d => d.Name.Equals(word, StringComparison.OrdinalIgnoreCase) || word == d.Type.ToString()).Type is > 0 and var type) energy = type;
            list.Add(new(item, count, number, die, Secondary: secondary, StrHalves: full ? FullStrength : 0, AllEnergy: energy));
        }
        return list;
    }

    /// <summary>
    /// Adds the slotless attacks to a round made of the creature weapons in the slots: the script's own claws (request 735-4), and
    /// the natural attacks with limbs the slots don't have. Slots holding only PRC8's unarmed strike are the fists: <see cref="Beside"/>
    /// gives everything then.
    /// </summary>
    public static void BesideSlots(World w, Creature c, List<PlannedAttack> list)
    {
        if (!ForkClassRules.Pnp(w)) return;
        var slots = BodySlots(w, c);
        if (slots.Count == 0 && list.Any(p => p.Weapon != null && KensaiRules.PrcUnarmed(p.Weapon))) return;
        int steps = StepUp(w, c, "");
        foreach (var spec in ExtraSpecs(c))
        {
            var k = new Kind(-1, spec.Count, spec.Secondary, 0, Steps: steps, Spec: spec);
            for (int i = 0; i < spec.Count; i++)
                list.Add(new() { Weapon = MakeOf(w, k, spec.StrHalves > 0 ? spec.StrHalves : spec.Secondary ? HalfStrength : FullStrength), Penalty = spec.Secondary ? SecondaryOf(c) : 0 });
        }
        list.AddRange(OtherLimbs(w, c, slots));
    }

    /// <summary>What the creature's race has, primary attacks first.</summary>
    public static List<Kind> Of(World w, Creature c) => Of(w, c, extras: true);

    static List<Kind> Of(World w, Creature c, bool extras)
    {
        ForkForms.EnsureNaturals(w, c);          // the shape's own are not saved: given again after a load
        var kinds = new List<Kind>();
        var t = w.Resources.TwoDA(Table);
        bool tabletop = ForkClassRules.Pnp(w);
        for (int r = 0; r < t.RowCount; r++)
        {
            int race = t.GetInt(r, "Race", -1), feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (race < 0 && feat < 0 && cls < 0) continue;
            if (!tabletop && t.GetInt(r, "Classic", 0) == 0) continue;
            if (race >= 0 && race != Rules.ForkRaceOverlay.TraitRace(c)) continue;   // a race laid over takes its own away
            if (race >= 0 && Rules.ForkTemplates.NoOldNatural(c)) continue;          // request 780: a template leaves none of them
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.EffectiveClassLevel(c, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            if (cls >= 0 && t.ColumnIndex("MaxLevel") >= 0 && !t.IsEmpty(r, "MaxLevel") && CreatureRules.EffectiveClassLevel(c, cls) > t.GetInt(r, "MaxLevel", int.MaxValue)) continue;   // request 560: MinLevel to MaxLevel is a range
            kinds.Add(new(r, Math.Max(0, t.GetInt(r, "Count", 1)), t.GetInt(r, "Secondary", 0) != 0, Math.Max(0, t.GetInt(r, "Armed", 0)), t.GetInt(r, "Iterative", 0) != 0, 0, Steps(w, t, r, c), FixedDice(t, r, c), StrHalves(t, r)));
        }
        // Request 651: a relic's claws, the rows whose Relic column names a code the creature has.
        if (c.Equipment.Count > 0 && tabletop && Array.IndexOf(t.Columns, "Relic") >= 0)
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Relic") is { Length: > 0 } code && code != "****" && Rules.ForkRelicEffects.Has(w, c, code))
                    kinds.Add(new(r, Math.Max(0, t.GetInt(r, "Count", 1)), t.GetInt(r, "Secondary", 0) != 0, Math.Max(0, t.GetInt(r, "Armed", 0)), t.GetInt(r, "Iterative", 0) != 0, 0, SizeSteps(t, r, c), FixedDice(t, r, c), StrHalves(t, r)));
        int specSteps = tabletop ? StepUp(w, c, "") : 0;
        if (extras)
            foreach (var spec in ExtraSpecs(c))   // request 735-4
                kinds.Add(new(-1, spec.Count, spec.Secondary, 0, false, 0, specSteps, 0, spec.StrHalves, spec));
        // Granted by a script (request 335): as if the race had it.
        foreach (var g in ForkCombatGrants.NaturalsOf(c))
            if (g.Spec is { } spec)
                kinds.Add(new(-1, Math.Max(0, spec.Count), spec.Secondary, Math.Max(0, spec.Armed), false, 0, specSteps, 0, spec.StrHalves, spec, Granted: true));   // request 626: the spec is the row
            else if (g.Row < t.RowCount)
                kinds.Add(new(g.Row, Math.Max(0, t.GetInt(g.Row, "Count", 1)), t.GetInt(g.Row, "Secondary", 0) != 0, Math.Max(0, t.GetInt(g.Row, "Armed", 0)), t.GetInt(g.Row, "Iterative", 0) != 0, g.ExtraDice, Steps(w, t, g.Row, c), FixedDice(t, g.Row, c), StrHalves(t, g.Row), Granted: true));
        return kinds.OrderBy(k => k.Secondary).ToList();
    }

    /// <summary>Whether any of the creature's fork_natural kinds has Grab 1 (request 409): then only those blows start its grab (a dragon's bite, not its claws).</summary>
    public static bool GrabMarked(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        return t.RowCount > 0 && Of(w, c).Any(k => k.Count > 0 && k.Row >= 0 && t.GetInt(k.Row, "Grab", 0) != 0);
    }

    /// <summary>
    /// The natural weapons the creature's race, feats, class or a script give it (no item slot holds them), primary ones first, each with how many
    /// blows it gets: for the natural items window, which shows them beside the skin.
    /// </summary>
    public static List<(Item Item, int Count, bool Secondary)> Items(World w, Creature c)
    {
        var kinds = Of(w, c).Where(k => k.Count > 0).ToList();
        if (ForkClassRules.Pnp(w)) kinds = NotInSlots(w, c, kinds);
        bool only = kinds.Count == 1 && kinds[0].Count == 1;
        return kinds.Select(k => (MakeOf(w, k, k.StrHalves > 0 ? k.StrHalves : k.Secondary ? HalfStrength : only ? MoreStrength : FullStrength), k.Count, k.Secondary)).ToList();
    }

    /// <summary>The fists are weapons: the creature strikes with them and with its natural weapons after.</summary>
    static bool TrainedFists(World w, Creature c) =>
        CreatureRules.EffectiveClassLevel(c, NwRules.ClassMonk) > 0 || CreatureRules.HasFeat(w, c, CombatK.FeatImprovedUnarmedStrike, ignoreUses: true);

    /// <summary>The attacks that replace the bare fists, the extra ones (haste and the like) last; null when they don't.</summary>
    public static List<PlannedAttack>? Round(World w, CreatureCombatRules rules, Creature c, int extra, bool single)
    {
        var kinds = Of(w, c).Where(k => k.Count > 0).ToList();
        // an Iterative one alone is no routine (it is the fist's weapon); beside a race's primary ones it is one more of them
        if (!kinds.Any(k => !k.Iterative && !k.Secondary) || rules.Weapons(c) is not (null, _, { Count: 0 }) || TrainedFists(w, c)) return null;
        bool only = kinds.Count == 1 && kinds[0].Count == 1;
        int secondary = SecondaryOf(c);
        var list = new List<PlannedAttack>();
        foreach (var k in kinds)
            for (int i = 0; i < k.Count; i++)
                list.Add(new()
                {
                    Weapon = MakeOf(w, k, k.StrHalves > 0 ? k.StrHalves : k.Secondary ? HalfStrength : only ? MoreStrength : FullStrength),
                    Penalty = k.Secondary ? secondary : 0,
                });
        if (single) list.RemoveRange(1, list.Count - 1);
        else
        {
            Again(w, c, list, list[0].Weapon);
            Limbs(w, c, list);
        }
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
            if (k.Iterative) fist ??= MakeOf(w, k, k.StrHalves > 0 ? k.StrHalves : FullStrength);
        }
        return fist;
    }

    /// <summary>The secondary attacks beside melee weapons or trained fists.</summary>
    public static IEnumerable<PlannedAttack> Beside(World w, CreatureCombatRules rules, Creature c)
    {
        var kinds = Of(w, c);
        if (kinds.Count == 0) yield break;
        var (main, _, creature) = rules.Weapons(c);
        // PRC8 puts a monk's or brawler's unarmed strike in a creature weapon slot: that is the fist, and the natural weapons still follow it.
        if (creature.Any(x => !KensaiRules.PrcUnarmed(x)) || (main != null && rules.Stats(main).Ranged)) yield break;
        bool struck = main == null && Fist(w, rules, c) != null;          // an Iterative one is already the round's weapon
        // Beside a weapon in hand, the slots' own bite or tail already strikes (SlotsBesideHeld).
        var held = main != null && ForkClassRules.Pnp(w) ? BodySlots(w, c).Select(s => s.Limb).Where(l => !IsArm(l)).ToHashSet() : [];
        foreach (var k in kinds.Where(k => held.Count == 0 || !Covered(held, LimbOf(w, k))))
            for (int i = 0; i < (main == null ? k.Iterative && struck ? 0 : k.Count : k.Armed); i++)
                yield return new() { Weapon = MakeOf(w, k, k.StrHalves > 0 ? k.StrHalves : HalfStrength), Penalty = SecondaryOf(c) };
    }

    /// <summary>
    /// The weapon of a single attack (an attack of opportunity): the main hand's, else (tabletop rules) the primary creature
    /// weapon of the slots, else the first natural one, else the fist (null).
    /// </summary>
    public static Item? Single(World w, CreatureCombatRules rules, Creature c)
    {
        var (main, _, creature) = rules.Weapons(c);
        if (main != null) return main;
        if (creature.Count > 0 && ForkClassRules.Pnp(w) && PrimarySlot(w, c, creature) is { } slot) return slot;
        return Round(w, rules, c, 0, single: true)?[0].Weapon ?? Fist(w, rules, c);
    }

    public static bool Is(Item? weapon) => weapon != null && weapon.Locals.Ints.ContainsKey(StrengthLocal);

    /// <summary>Request 706-3: a weapon marked OW_ALSO_NATURAL (item int) is handled as a weapon but counts as a natural one for what rides on natural attacks.</summary>
    public const string AlsoLocal = "OW_ALSO_NATURAL";
    public static bool CountsAs(Item? weapon) => Is(weapon) || weapon != null && weapon.Locals.Ints.GetValueOrDefault(AlsoLocal) != 0;

    /// <summary>
    /// Request 706-4: all of a natural weapon's damage is one energy: DAMAGE_TYPE_* in the creature int local OW_NATURAL_ENERGY, or in the
    /// weapon's OW_DAMAGE_AS (fork_natural column AllEnergy writes it).
    /// </summary>
    public const string CreatureEnergyLocal = "OW_NATURAL_ENERGY", ItemEnergyLocal = "OW_DAMAGE_AS";

    /// <summary>Item ints a fork_natural row sets (request 780): Dexterity on the attack roll, no Strength on damage, a flat damage bonus.</summary>
    public const string DexAttackLocal = "OW_NATURAL_DEXATK", NoStrengthLocal = "OW_NATURAL_NOSTR", FlatDamageLocal = "OW_NATURAL_FLAT";

    /// <summary>Item int a fork_natural row's ReachBonus sets (request 780, a voidmind's tentacles): this weapon alone reaches that many feet farther.</summary>
    public const string ReachBonusLocal = "OW_NATURAL_REACH";

    /// <summary>The metres this weapon reaches beyond the creature's own reach.</summary>
    public static float ReachOf(Item? weapon) => (weapon?.Locals.Ints.GetValueOrDefault(ReachBonusLocal) ?? 0) * 0.3048f;

    /// <summary>The most any of the creature's natural weapons reaches beyond its own reach, in metres.</summary>
    public static float LongestReach(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.ColumnIndex("ReachBonus") < 0) return 0;
        int most = 0;
        foreach (var k in Of(w, c))
            if (k.Count > 0 && k.Row >= 0) most = Math.Max(most, t.GetInt(k.Row, "ReachBonus", 0));
        return most * 0.3048f;
    }

    /// <summary>A natural weapon's Strength part of its damage, from the creature's modifier; null for other weapons.</summary>
    public static int? Strength(Item? weapon, int modifier)
    {
        if (weapon == null) return null;
        if (weapon.Locals.Ints.GetValueOrDefault(NoStrengthLocal) == 1) return 0;
        if (!weapon.Locals.Ints.TryGetValue(StrengthLocal, out int part))
        {
            if (!IsSecondary(weapon)) return null;
            part = HalfStrength;   // a secondary creature weapon in a slot (request 230)
        }
        return modifier <= 0 ? modifier : modifier * part / 2;
    }

    /// <summary>Creature local string such as 1d4 (request 340): the damage of each of its two rake attacks while it grapples.</summary>
    public const string RakeLocal = "OW_RAKE";
    /// <summary>Base item of a creature slashing weapon (baseitems.2da).</summary>
    const int SlashingCreatureWeapon = 69;
    /// <summary>Item local int on the rake's claw: it is no weapon of the creature's own (no grab or rend from it).</summary>
    public const string RakeMark = "OW_RAKE_CLAW";
    static readonly ConditionalWeakTable<World, Dictionary<(int, int, int), Item>> Raked = new();

    /// <summary>
    /// The two rake attacks (request 340; MM "Rake"), when the creature has <see cref="RakeLocal"/> (tabletop rules) and, with
    /// <paramref name="onlyHolding"/>, is grappling someone it grabbed: each at the creature's full attack bonus, its dice
    /// and half its Strength, slashing. A charge's pounce asks for them without the grapple. Empty when it has none.
    /// </summary>
    public static List<PlannedAttack> Rake(World w, Creature c, bool onlyHolding)
    {
        var none = new List<PlannedAttack>();
        if (c.Locals.Strings.GetValueOrDefault(RakeLocal) is not { Length: > 0 } cell || !ForkClassRules.Pnp(w)
            || Rules.ForkAging.Dice(cell.Trim()) is not { } dice) return none;
        if (onlyHolding && !(w.System<CombatSystem>() is { } combat && combat.GrappleHeldBy(c) != null)) return none;
        var made = Raked.GetOrCreateValue(w);
        if (!made.TryGetValue((dice.Count, dice.Faces, 0), out var item))
        {
            made[(dice.Count, dice.Faces, 0)] = item = MakeWeapon(w, SlashingCreatureWeapon, dice.Count, dice.Faces, HalfStrength);
            item.Locals.Ints[RakeMark] = 1;
        }
        return [new() { Weapon = item, Rake = true }, new() { Weapon = item, Rake = true }];
    }

    /// <summary>The 3.5 natural-attack damage ladder (MM "Natural Attacks"): each size larger is one step up, each smaller one step down.</summary>
    static readonly (int N, int D)[] Ladder = [(1, 2), (1, 3), (1, 4), (1, 6), (1, 8), (2, 6), (3, 6), (4, 6), (6, 6), (8, 6), (12, 6)];

    /// <summary>The row's dice moved <paramref name="steps"/> along the ladder; a die that isn't on it stays as it is.</summary>
    public static (int, int) Scaled(int n, int d, int steps)
    {
        int at = Array.IndexOf(Ladder, (n, d));
        return steps == 0 || at < 0 ? (n, d) : Ladder[Math.Clamp(at + steps, 0, Ladder.Length - 1)];
    }

    /// <summary>Request 571: a step on the weapon damage ladder the creature gets for this fork_natural row, over and above its size (MM p.304 Improved Natural Attack).</summary>
    public const string StepLocal = "OW_NATURAL_STEP", StepTable = "fork_naturalup";

    /// <summary>The steps up for this row: the creature's local int <see cref="StepLocal"/> (every natural weapon), and the rows of fork_naturalup.2da (Feat the creature has; Kind the row's Kind cell it is for, **** all of them; Steps, 1 if blank).</summary>
    public static int StepUp(World w, Creature c, TwoDA natural, int row) => StepUp(w, c, natural.Get(row, "Kind").Trim());

    /// <summary>The same for a natural weapon that has no row (a creature weapon in a slot, a script's spec), by its kind ("": only the rows for all of them).</summary>
    public static int StepUp(World w, Creature c, string kind)
    {
        int steps = c.Locals.Ints.GetValueOrDefault(StepLocal);
        var up = w.Resources.TwoDA(StepTable);
        for (int i = 0; i < up.RowCount; i++)
        {
            if (!up.IsEmpty(i, "Feat") && !CreatureRules.HasFeat(w, c, up.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            if (!up.IsEmpty(i, "Kind") && !string.Equals(up.Get(i, "Kind").Trim(), kind, StringComparison.OrdinalIgnoreCase)) continue;
            steps += up.IsEmpty(i, "Steps") ? 1 : up.GetInt(i, "Steps", 1);
        }
        return steps;
    }

    static int Steps(World w, TwoDA t, int row, Creature c) => (FixedDice(t, row, c) > 0 ? 0 : SizeSteps(t, row, c)) + (ForkClassRules.Pnp(w) ? StepUp(w, c, t, row) : 0);

    /// <summary>SizeScale 1 on a fork_natural row: the dice are the Medium ones, and the creature's size moves them (request 359 of K's).</summary>
    static int SizeSteps(TwoDA t, int row, Creature c) => t.GetInt(row, "SizeScale", 0) != 0 ? Math.Clamp(c.WieldSize, 1, 6) - 3 : 0;   // a size change moves the dice at the roll (WeaponDiceOf)

    /// <summary>
    /// Request 409: a cell that lists a value for each of the seven creature sizes, Tiny to Colossal ("1d4/1d6/1d8/2d6/2d8/3d6/4d6", the
    /// separators / or ,), and the one of this size; a cell with one value gives it to every size; **** or - or nothing is none.
    /// </summary>
    public static string BySize(string cell, int size)
    {
        var parts = cell.Split(['/', ','], StringSplitOptions.TrimEntries);
        string one = parts.Length == 1 ? parts[0] : size >= 1 && size <= parts.Length ? parts[size - 1] : "";
        return one is "****" or "-" ? "" : one;
    }

    /// <summary>Dice7 on a fork_natural row: the dice of the creature's size from the book's table, which beat SizeScale's ladder (NdM as N * 1000 + M; 0: none).</summary>
    static int FixedDice(TwoDA t, int row, Creature c) =>
        t.Get(row, "Dice7") is { Length: > 0 } cell && Rules.ForkAging.Dice(BySize(cell, Math.Clamp(c.WieldSize, 1, 7))) is { } d ? d.Count * 1000 + d.Faces : 0;

    /// <summary>StrHalves on a fork_natural row: how much of the Strength modifier the damage gets, in halves (1 half, 2 all, 3 one and a half; 0 or none: as it is for the kind of attack).</summary>
    static int StrHalves(TwoDA t, int row) => Math.Clamp(t.GetInt(row, "StrHalves", 0), 0, 4);

    /// <summary>iprp_onhit row of an on hit poison (the poison.2da row in Param1).</summary>
    public const int PoisonOnHit = 19;

    /// <summary>Item local string NdM (request 409): the dice a natural weapon strikes with, read before its monster damage property (which only has the dice iprp_monstcost lists).</summary>
    public const string DiceLocal = "OW_NATURAL_DICE";

    /// <summary>Item local int (fork_natural SaveHalf Will): a Will save (10 + half Hit Dice + Charisma) halves its damage.</summary>
    public const string SaveHalfLocal = "OW_NATURAL_SAVEHALF";

    // Not in the world: a creature weapon with the row's dice as its monster damage.
    static Item Make(World w, int row, int strength, int extra = 0, int steps = 0, int fixedDice = 0)
    {
        var made = Made.GetOrCreateValue(w);
        if (made.TryGetValue((row, strength, extra, steps, fixedDice), out var item)) return item;
        var t = w.Resources.TwoDA(Table);
        int baseItem = t.GetInt(row, "BaseItem", 70);
        var (nDice, die) = fixedDice > 0 ? Scaled(fixedDice / 1000 + extra, fixedDice % 1000, steps) : Scaled(t.GetInt(row, "NumDice", 1) + extra, t.GetInt(row, "Die", 3), steps);
        item = MakeWeapon(w, baseItem, nDice, die, strength, t.GetInt(row, "Name", w.Resources.TwoDA("baseitems").GetInt(baseItem, "Name", -1)));
        item.Locals.Strings[DiceLocal] = $"{nDice}d{die}";
        // Request 704: this weapon's own enhancement (attack and damage), keen edge, and what it counts as against damage reduction.
        if (t.ColumnIndex("Enh") >= 0 && t.GetInt(row, "Enh", 0) is > 0 and var enhance) item.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTable = 2, CostTableValue = enhance });
        if (t.ColumnIndex("Keen") >= 0 && t.GetInt(row, "Keen", 0) == 1) item.Properties.Add(new ItemProperty { Type = CombatK.IpKeen });
        if (t.ColumnIndex("Bypass") >= 0 && t.Get(row, "Bypass") is { Length: > 0 } counts && counts != "****") item.Locals.Strings[ForkReduction.CountsAsLocal] = counts.Trim();
        if (t.ColumnIndex("AllEnergy") >= 0 && Rules.ForkBonuses.DamageTypes.FirstOrDefault(d => d.Name.Equals(t.Get(row, "AllEnergy").Trim(), StringComparison.OrdinalIgnoreCase)).Type is > 0 and var energy)
            item.Locals.Ints[ItemEnergyLocal] = energy;   // request 706-4
        if (t.GetInt(row, "Grab", 0) != 0) item.Locals.Ints[CombatSystem.GrabTriggerLocal] = 1;
        if (t.GetInt(row, "Touch", 0) != 0) item.Locals.Ints[ForkTouchWeapon.Local] = 1;   // request 533b: a lich's touch strikes as a touch attack (MM p.166)
        // Request 780: an incorporeal touch (Dexterity to hit, no Strength to damage), a flat bonus to the damage (a lich's 1d8+5).
        if (t.ColumnIndex("ReachBonus") >= 0 && t.GetInt(row, "ReachBonus", 0) is > 0 and var longer) item.Locals.Ints[ReachBonusLocal] = longer;
        if (t.ColumnIndex("DexAttack") >= 0 && t.GetInt(row, "DexAttack", 0) != 0) item.Locals.Ints[DexAttackLocal] = 1;
        if (t.ColumnIndex("NoStr") >= 0 && t.GetInt(row, "NoStr", 0) != 0) item.Locals.Ints[NoStrengthLocal] = 1;
        if (t.ColumnIndex("FlatDamage") >= 0 && t.GetInt(row, "FlatDamage", 0) is > 0 and var flatDamage) item.Locals.Ints[FlatDamageLocal] = flatDamage;
        if (Array.IndexOf(t.Columns, "Relic") >= 0 && t.Get(row, "Relic") is { Length: > 0 } relic && relic != "****") item.Locals.Ints[Rules.ForkRelicEffects.ClawLocal] = 1;
        if (t.ColumnIndex("SaveHalf") >= 0 && t.Get(row, "SaveHalf").Trim().Equals("Will", StringComparison.OrdinalIgnoreCase)) item.Locals.Ints[SaveHalfLocal] = 1;   // request 672: the lich's damaging touch
        // Request 470 item 4: Poison, a poison.2da row the bite carries (a viper's); each hit poisons as an on hit poison property does.
        if (t.GetInt(row, "Poison", -1) is >= 0 and var poison) item.Properties.Add(new ItemProperty { Type = CombatK.IpOnHit, SubType = PoisonOnHit, Param1Value = poison });
        if (t.GetInt(row, "DamageType", -1) is >= 0 and var kind && t.GetInt(row, "DamageDice", 0) is > 0 and var more)
            item.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = kind, CostTableValue = more });
        if (t.Get(row, "Kind") is { } kind2 && kind2 != "****" && kind2.Trim() != "")
            item.Locals.Strings[ForkTemplates.HitKindLocal] = kind2.Trim();     // what a template's SpreadHit calls this weapon (request 358)
        return made[(row, strength, extra, steps, fixedDice)] = item;
    }

    /// <summary>The weapon of a kind: its fork_natural row's, or the one a script's spec describes (request 626).</summary>
    static Item MakeOf(World w, Kind k, int strength) =>
        k.Spec is { } spec ? MakeSpec(w, spec, strength, k.Steps) : Make(w, k.Row, strength, k.Extra, k.Steps, k.Fixed);

    static readonly ConditionalWeakTable<World, Dictionary<(ForkCombatGrants.NaturalSpec, int, int), Item>> MadeSpecs = new();

    /// <summary>
    /// A natural weapon from a spec: the dice of its own, an enhancement bonus (equal attack and damage bonus) or the two apart, and energy
    /// dice of a damage type (iprp_damagecost rows, as many as needed for the dice).
    /// </summary>
    static Item MakeSpec(World w, ForkCombatGrants.NaturalSpec spec, int strength, int steps = 0)
    {
        var made = MadeSpecs.GetOrCreateValue(w);
        if (made.TryGetValue((spec, strength, steps), out var item)) return item;
        var (number, faces) = steps == 0 ? (spec.NumDice, spec.Die) : ForkSizeChange.Dice(spec.NumDice, spec.Die, steps);
        item = MakeWeapon(w, spec.BaseItem, number, faces, strength);
        item.Locals.Strings[DiceLocal] = $"{number}d{faces}";
        if (spec.AllEnergy > 0) item.Locals.Ints[ItemEnergyLocal] = spec.AllEnergy;
        if (spec.AttackBonus > 0 && spec.AttackBonus == spec.DamageBonus)
            item.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = spec.AttackBonus });
        else
        {
            if (spec.AttackBonus > 0) item.Properties.Add(new ItemProperty { Type = CombatK.IpAttackBonus, CostTableValue = spec.AttackBonus });
            if (spec.DamageBonus > 0 && CostRow(w, 0, spec.DamageBonus) is > 0 and var flat)
                item.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = BaseDamageType(w, spec.BaseItem), CostTableValue = flat });
        }
        for (int left = spec.EnergyDice; left > 0 && spec.EnergyType >= 0;)
        {
            int take = Math.Min(left, 2);                                  // iprp_damagecost has rows up to 2 dice of a size; more are more rows
            int row = CostRow(w, take, spec.EnergyDie);
            if (row <= 0 && take > 1) { take = 1; row = CostRow(w, 1, spec.EnergyDie); }
            if (row <= 0) break;
            item.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = spec.EnergyType, CostTableValue = row });
            left -= take;
        }
        return made[(spec, strength, steps)] = item;
    }

    /// <summary>The iprp_damagecost row for <paramref name="dice"/>d<paramref name="die"/> (0 dice: the flat amount in Die), or 0.</summary>
    static int CostRow(World w, int dice, int die)
    {
        var t = w.Resources.TwoDA("iprp_damagecost");
        for (int r = 1; r < t.RowCount; r++)
            if (t.GetInt(r, "NumDice", -1) == dice && t.GetInt(r, "Die", -1) == die) return r;
        return 0;
    }

    /// <summary>The iprp_damagetype row of a weapon's own damage (baseitems.2da WeaponType: 1 piercing, 2 bludgeoning, 3 slashing, 4 piercing and slashing).</summary>
    static int BaseDamageType(World w, int baseItem) => w.Resources.TwoDA("baseitems").GetInt(baseItem, "WeaponType", 2) switch { 1 or 4 => 1, 3 => 2, _ => 0 };

    static Item MakeWeapon(World w, int baseItem, int dice, int die, int strength, int name = -2)
    {
        var costs = w.Resources.TwoDA("iprp_monstcost");
        int cost = -1;
        for (int r = 1; r < costs.RowCount && cost < 0; r++)
            if (costs.GetInt(r, "NumDice", -1) == dice && costs.GetInt(r, "Die", -1) == die) cost = r;
        if (name == -2) name = w.Resources.TwoDA("baseitems").GetInt(baseItem, "Name", -1);
        var item = new Item { BaseItem = baseItem, Name = new LocString { StrRef = name }, Identified = true, Droppable = false };
        if (cost > 0) item.Properties.Add(new ItemProperty { Type = CombatK.IpMonsterDamage, CostTableValue = cost });
        item.Locals.Ints[StrengthLocal] = strength;
        return item;
    }
}
