using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The one place that answers "what does this creature strike with" across the creature weapon slots, the natural attacks that
/// hold no slot and PRC8's unarmed strike (a creature weapon), and which limb a natural weapon is, so that the slots and a
/// race's attacks go together without one limb striking twice (3.5, Monster Manual "Natural Weapons"). Tabletop rules;
/// the classic game keeps what it had.
/// </summary>
public static partial class NaturalWeapons
{
    /// <summary>
    /// The weapon of one melee blow outside the round (an attack of opportunity, a charge, a cleave ...): the one in hand,
    /// else (tabletop rules) the primary natural weapon of the slots or of the race, else the fist (null). PRC8's unarmed
    /// strike is returned as the creature weapon it is. Classic rules: the one in hand only.
    /// </summary>
    public static Item? Melee(World w, CreatureCombatRules rules, Creature c) =>
        ForkClassRules.Pnp(w) ? Single(w, rules, c) : rules.Weapons(c).Main;

    /// <summary>No weapon but the body's unarmed strike: nothing, or (tabletop rules) PRC8's unarmed strike.</summary>
    public static bool IsUnarmedStrike(World w, Item? weapon) =>
        weapon == null || KensaiRules.PrcUnarmed(weapon) && ForkClassRules.Pnp(w);

    /// <summary>Nothing in hand but a natural weapon to strike with: such a creature is armed (tabletop rules).</summary>
    public static bool ArmedByNature(World w, CreatureCombatRules rules, Creature c) =>
        ForkClassRules.Pnp(w) && rules.Weapons(c).Main == null && !IsUnarmedStrike(w, Single(w, rules, c));

    /// <summary>The primary of the creature weapons in the slots: the first that isn't secondary, of one-or-the-other the pick.</summary>
    static Item? PrimarySlot(World w, Creature c, IReadOnlyList<Item> slots)
    {
        var plan = slots.Where(i => i.Locals.Ints.GetValueOrDefault(CountLocal, 1) > 0).OrderBy(IsSecondary)
            .Select(i => new PlannedAttack { Weapon = i }).ToList();
        return plan.Count == 0 ? null : Alternatives(w, c, plan, null).FirstOrDefault()?.Weapon;
    }

    /// <summary>fork_natural column (optional): which limb the row's attack is made with, for <see cref="LimbOf(World, Kind)"/>.</summary>
    public const string LimbColumn = "Limb";

    static readonly (string Word, string Limb)[] LimbWords =
    [
        ("claw", "claw"), ("talon", "claw"), ("bite", "bite"), ("gore", "gore"), ("horn", "gore"), ("slam", "slam"),
        ("hoof", "hoof"), ("tent", "tentacle"), ("sting", "tail"), ("tail", "tail"), ("wing", "wing"),
    ];

    static string? LimbWord(string text) =>
        LimbWords.FirstOrDefault(x => text.Contains(x.Word, StringComparison.OrdinalIgnoreCase)).Limb;

    /// <summary>The limb of a creature weapon in a slot: by its tag or blueprint name, else a bite in the bite slot or when piercing, else a claw.</summary>
    static string LimbOf(Item item, int slot) =>
        LimbWord(item.Tag) ?? LimbWord(item.Template.GetString("TemplateResRef"))
        ?? (slot == EquipSlot.CreatureBite || item.BaseItem == PiercingCreatureWeapon ? "bite" : "claw");

    /// <summary>
    /// The limb of a natural attack that holds no slot: the row's Limb cell or its Label, else by base item (piercing a bite,
    /// slashing a claw, a primary bludgeoning one a slam); "" for one that can't be told (a secondary bludgeoning one is a
    /// wing or a tail), which never counts as the same limb as another.
    /// </summary>
    static string LimbOf(World w, Kind k)
    {
        var t = w.Resources.TwoDA(Table);
        if (k.Spec == null && k.Row >= 0)
        {
            if (t.ColumnIndex(LimbColumn) >= 0 && t.Get(k.Row, LimbColumn).Trim() is { Length: > 0 } cell && cell != "****") return cell.ToLowerInvariant();
            if (t.ColumnIndex("Label") >= 0 && LimbWord(t.Get(k.Row, "Label")) is { } named) return named;
        }
        int baseItem = k.Spec?.BaseItem ?? t.GetInt(k.Row, "BaseItem", PiercingCreatureWeapon);
        return baseItem switch { PiercingCreatureWeapon => "bite", 71 => k.Secondary ? "" : "slam", _ => "claw" };
    }

    /// <summary>Claws and slams use the arms: the same limbs, and the ones a held weapon keeps busy.</summary>
    static bool IsArm(string limb) => limb is "claw" or "slam";

    static bool Covered(IReadOnlyCollection<string> limbs, string limb) =>
        limb.Length > 0 && (limbs.Contains(limb) || IsArm(limb) && limbs.Any(IsArm));

    /// <summary>The natural weapons in the creature weapon slots with their limbs; PRC8's unarmed strike is not one.</summary>
    static List<(Item Item, string Limb)> BodySlots(World w, Creature c)
    {
        var list = new List<(Item, string)>();
        if (c.Equipment.Count == 0 || c.Locals.Ints.GetValueOrDefault(ForkForms.NoNaturalLocal) != 0) return list;
        foreach (int slot in new[] { EquipSlot.CreatureRight, EquipSlot.CreatureLeft, EquipSlot.CreatureBite })
            if (c.Equipment.TryGetValue(slot, out var item) && !KensaiRules.PrcUnarmed(item)
                && !(slot == EquipSlot.CreatureBite && ForkBeholder.Sang(w, c)))
                list.Add((item, LimbOf(item, slot)));
        return list;
    }

    /// <summary>Changed into another shape: the race's own limbs are gone with the old one.</summary>
    static bool Shaped(Creature c) => c.PolymorphForm != null || ForkForms.Current(c).Length > 0;

    /// <summary>
    /// The kinds that still strike with creature weapons in the slots: not those of a limb a slot has, nor (in another shape)
    /// the old body's; a script's extra ones always.
    /// </summary>
    static List<Kind> NotInSlots(World w, Creature c, List<Kind> kinds)
    {
        var slots = BodySlots(w, c);
        if (slots.Count == 0) return kinds;
        var limbs = slots.Select(s => s.Limb).ToHashSet();
        bool shaped = Shaped(c);
        return kinds.Where(k => k.Spec != null && !k.Granted || !(shaped && !k.Granted) && !Covered(limbs, LimbOf(w, k))).ToList();
    }

    /// <summary>
    /// Beside the creature weapons in the slots, the race's, feats' and scripts' natural attacks with other limbs (a lizard's
    /// claws in the slots and a template's tail). With a primary weapon in the slots they are secondary. In another shape
    /// only what a script or the shape itself gave.
    /// </summary>
    static IEnumerable<PlannedAttack> OtherLimbs(World w, Creature c, List<(Item Item, string Limb)> slots)
    {
        if (slots.Count == 0) yield break;
        var limbs = slots.Select(s => s.Limb).ToHashSet();
        bool primary = slots.Any(s => !IsSecondary(s.Item));
        bool shaped = Shaped(c);
        foreach (var k in Of(w, c, extras: false))
        {
            if (k.Count == 0 || shaped && !k.Granted || Covered(limbs, LimbOf(w, k))) continue;
            bool secondary = k.Secondary || primary;
            var weapon = MakeOf(w, k, k.StrHalves > 0 ? k.StrHalves : secondary ? HalfStrength : FullStrength);
            for (int i = 0; i < k.Count; i++)
                yield return new() { Weapon = weapon, Penalty = secondary ? SecondaryOf(c) : 0 };
        }
    }

    /// <summary>
    /// Beside a melee weapon in hand, the natural weapons of the slots that the hands don't make (a bite, a tail, hooves):
    /// secondary attacks, with half Strength.
    /// </summary>
    public static IEnumerable<PlannedAttack> SlotsBesideHeld(World w, CreatureCombatRules rules, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) yield break;
        var main = rules.Weapons(c).Main;
        if (main == null || rules.Stats(main).Ranged) yield break;
        foreach (var (item, limb) in BodySlots(w, c))
        {
            if (IsArm(limb)) continue;
            for (int i = 0, n = Math.Max(0, item.Locals.Ints.GetValueOrDefault(CountLocal, 1)); i < n; i++)
                yield return new() { Weapon = item, Penalty = SecondaryOf(c), Secondary = true };
        }
    }
}
