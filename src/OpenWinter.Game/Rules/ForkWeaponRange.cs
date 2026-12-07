using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// How far a shooter's weapon carries and what it takes to hold it. fork_weaponrange.2da: BaseItem, Feet (the range
/// increment), Increments (how many of them it reaches), OneHand (1: shot from one hand, and light in either), SizeWeight
/// (1: baseitems has a Medium creature's, half for a Small one and double for a Large one). Holding is the same under
/// both rule sets; the rest is tabletop only (OW_RULES_CLASSIC off). Weapons the table doesn't name are as they were.
/// </summary>
public static class ForkWeaponRange
{
    public const string Table = "fork_weaponrange";
    const float MetresPerFoot = 0.3048f;
    const int PenaltyPerIncrement = 2;
    const int SizeSmall = 2, SizeLarge = 4;

    static int Value(TwoDA t, int baseItem, string column)
    {
        if (baseItem < 0) return 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == baseItem) return t.ColumnIndex(column) < 0 ? 0 : t.GetInt(i, column, 0);
        return 0;
    }

    static int PnpValue(World w, int baseItem, string column)
    {
        int value = Value(w.Resources.TwoDA(Table), baseItem, column);
        return value != 0 && ForkClassRules.Pnp(w) ? value : 0;
    }

    /// <summary>
    /// This weapon's range increment in metres for this shooter: a thrown mind blade's own (30 feet, though it is carried as
    /// a throwing axe), else the fork_weapons.2da row's (request 480), else its base item's. 0 when it has none (or the rules are classic).
    /// </summary>
    public static float Increment(World w, Creature shooter, Item weapon) =>
        OwnIncrement(w, shooter, weapon) is > 0 and var metres ? metres + ForkDragonCraft.RangeAddFeet(w, weapon) * MetresPerFoot : 0;

    static float OwnIncrement(World w, Creature shooter, Item weapon) =>
        SoulknifeRules.RangeFeet(w, shooter, weapon) is > 0 and var feet ? (ForkClassRules.Pnp(w) ? feet * MetresPerFoot : 0)
        : ForkClassRules.Pnp(w) && ForkWeaponKind.RangeFeet(w, weapon) is > 0 and var kindFeet ? kindFeet * MetresPerFoot   // request 480: a supplement weapon's own increment
        : Increment(w, weapon.BaseItem);

    /// <summary>A base item's range increment in metres; 0 when it has none (or the rules are classic).</summary>
    public static float Increment(World w, int baseItem) => Math.Max(0, PnpValue(w, baseItem, "Feet")) * MetresPerFoot;

    /// <summary>The farthest a base item shoots in metres; 0 when the table doesn't say (or the rules are classic).</summary>
    public static float MaxRange(World w, int baseItem) => Increment(w, baseItem) * Math.Max(0, PnpValue(w, baseItem, "Increments"));

    /// <summary>How many range increments a weapon reaches when the table leaves Increments empty (PHB p.158).</summary>
    public const int DefaultIncrements = 10, ThrownIncrements = 5;

    /// <summary>
    /// The farthest this shooter reaches with this weapon in metres (request 233): Increments (when empty 10, or 5 for a
    /// thrown weapon) of the range increment, multiplied as the increment is (<see cref="ForkShooting.RangeMultiplier(World, Creature, Item?, Item?, bool)"/>:
    /// Far Shot, Distance). 0 when the table has no increment for it (or the rules are classic).
    /// </summary>
    public static float MaxRange(World w, Creature shooter, Item weapon, Item? ammo, bool thrown)
    {
        float increment = Increment(w, shooter, weapon);
        if (increment <= 0) return 0;
        int count = PnpValue(w, weapon.BaseItem, "Increments");
        if (count <= 0) count = thrown ? ThrownIncrements : DefaultIncrements;
        return increment * count * ForkShooting.RangeMultiplier(w, shooter, weapon, ammo, thrown);   // gravity is in RangeMultiplier (request 168)
    }

    /// <summary>What an attack's distance does to its roll: 0 or less.</summary>
    public static int AttackModifier(World w, AttackContext a)
    {
        if (!a.Ranged || a.Weapon is not { } weapon) return 0;
        int wind = ForkPlaneHazards.RangedPenalty(w, a.Attacker);   // Pandemonium's winds (DMG p.159)
        float increment = Increment(w, a.Attacker, weapon) * ForkShooting.RangeMultiplier(w, a) * (KensaiRules.Distant(a) ? 2 : 1);
        return wind + (increment <= 0 ? 0 : -PenaltyPerIncrement * (int)(a.Distance / increment));
    }

    /// <summary>Shot from one hand: the other may hold a weapon, a shield or another of these, which count as light weapons.</summary>
    public static bool OneHanded(World w, int baseItem) => OneHanded(w.Resources.TwoDA(Table), baseItem);

    public static bool OneHanded(TwoDA table, int baseItem) => Value(table, baseItem, "OneHand") == 1;

    /// <summary>What a weapon's base weight is for its owner's size.</summary>
    public static float WeightFactor(World w, int baseItem, Creature? owner) =>
        owner == null || PnpValue(w, baseItem, "SizeWeight") != 1 ? 1
        : owner.Size <= SizeSmall ? 0.5f : owner.Size >= SizeLarge ? 2 : 1;
}
