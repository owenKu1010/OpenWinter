using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What a weapon is to the maneuvers (tabletop rules): how its wielder holds it, and fork_weaponuse.2da (BaseItem, Trip,
/// Disarm, Drop, TwoHand): whether it can trip, its bonus on opposed rolls to disarm, and whether a tripper who would be tripped
/// in turn can drop it instead; TwoHand is read by <see cref="TwoHandedWeapons.Larger"/>. ReachFeet, Adjacent, NoThreat and
/// Provokes are a reach weapon's (see <see cref="ExtraReach"/>); Reload and RapidReload a crossbow's (CombatSystem.Reload).
/// This is the one place that answers; a weapon with a rule of its own is added here.
/// </summary>
public static class ForkWeapons
{
    /// <summary>
    /// Light, one-handed or two-handed for this wielder; bare hands are light. <paramref name="otherEnd"/> is a double
    /// weapon's second end, which is light to a wielder of both.
    /// </summary>
    public static ForkSunder.Grip GripOf(World w, Creature wielder, Item? weapon, bool otherEnd = false)
    {
        if (weapon == null || otherEnd || ForkWeaponRange.LightShooter(w, weapon.BaseItem)) return ForkSunder.Grip.Light;
        if (ForkWeaponRange.OneHanded(w, weapon.BaseItem)) return ForkSunder.Grip.OneHanded;   // a crossbow shot from one hand (request 504)
        var t = w.Resources.TwoDA("baseitems");
        if (SoulknifeRules.TwoHanded(w, wielder, weapon) is { } blade)   // a mind blade is its wielder's size
            return blade ? ForkSunder.Grip.TwoHanded : weapon.BaseItem is 0 or SoulknifeRules.ThrownBlade ? ForkSunder.Grip.Light : ForkSunder.Grip.OneHanded;
        if (TwoHandedWeapons.NeedsBothHands(w, weapon.BaseItem, wielder.WieldSize, TwoHandedWeapons.UsesMonkeyGrip(w, wielder))) return ForkSunder.Grip.TwoHanded;
        return t.GetInt(weapon.BaseItem, "WeaponSize") >= wielder.WieldSize ? ForkSunder.Grip.OneHanded : ForkSunder.Grip.Light;
    }

    static int Use(World w, Item? weapon, string column)
    {
        if (weapon == null) return 0;
        var t = w.Resources.TwoDA("fork_weaponuse");
        // 586-3: a row may name its own weapon (optional column Weapon, a fork_weapons Label), so weapons made as the same base item keep their own rules;
        // a row that names none stays the base item's.
        int named = t.ColumnIndex("Weapon");
        string label = named >= 0 ? OpenWinter.Game.Rules.ForkWeaponKind.Label(w, weapon) : "";
        if (label.Length > 0)
            for (int i = 0; i < t.RowCount; i++)
                if (t.GetInt(i, "BaseItem", -1) == weapon.BaseItem && string.Equals(t.Get(i, "Weapon").Trim(), label, StringComparison.OrdinalIgnoreCase)) return t.GetInt(i, column, 0);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == weapon.BaseItem && (named < 0 || t.Get(i, "Weapon").Trim() is "" or "****")) return t.GetInt(i, column, 0);
        return 0;
    }

    public static bool Trips(World w, Item? weapon) => Use(w, weapon, "Trip") == 1;
    public static int DisarmBonus(World w, Item? weapon) => Use(w, weapon, "Disarm");
    public static bool DropsToStayUp(World w, Item? weapon) => Use(w, weapon, "Drop") == 1;

    /// <summary>
    /// Whether the weapon's damage is nonlethal by nature rather than by a script's local int (fork_weaponuse Nonlethal):
    /// a sap, a whip, bolas or a net, PHB p.113. Read only under the tabletop rules, so the classics keep hitting for
    /// lethal damage with a sap.
    /// </summary>
    public static bool Nonlethal(World w, Item? weapon) =>
        weapon != null && ForkClassRules.Pnp(w) && Use(w, weapon, "Nonlethal") == 1;

    /// <summary>
    /// -4 on the attack roll to deal nonlethal damage with a weapon that deals lethal damage (PHB 3.5 p.146; request 142): a weapon a
    /// script marked OW_NONLETHAL_WEAPON, unless it is nonlethal by nature (a sap, a whip: <see cref="Nonlethal"/>). Tabletop rules only.
    /// A creature's own weapons and bare hands, and a merciful weapon, are not weapons that deal lethal damage by choice.
    /// </summary>
    public static int LethalAsNonlethalPenalty(World w, AttackContext a) =>
        ForkClassRules.Pnp(w) && a.Weapon is { } weapon && !a.CreatureWeapon
        && weapon.Locals.Ints.GetValueOrDefault(CombatSystem.NonlethalWeaponLocal) != 0 && !Nonlethal(w, weapon) ? -4 : 0;

    const float MetresPerFoot = 0.3048f;

    /// <summary>fork_weaponuse ReachFeet under the tabletop rules: how far the weapon reaches in a Medium wielder's hands (10; a whip 15). 0: no reach weapon.</summary>
    public static int ReachFeet(World w, Item? weapon) =>
        weapon == null || NaturalWeapons.Is(weapon) || !ForkClassRules.Pnp(w) ? 0 : Math.Max(0, Use(w, weapon, "ReachFeet"));

    /// <summary>A creature's natural reach in 5-foot squares (PHB p.149, tall creatures): what a reach weapon multiplies.</summary>
    public static int NaturalReachSquares(int size) => size switch { <= 3 => 1, 4 => 2, 5 => 3, 6 => 4, _ => 6 };

    /// <summary>
    /// How much farther than its bare reach a creature hits with this weapon, in metres: a reach weapon doubles the natural
    /// reach (ReachFeet 10) or triples it (15), so a Large wielder's glaive reaches 20 feet.
    /// </summary>
    public static float ExtraReach(World w, Creature wielder, Item? weapon)
    {
        int feet = ReachFeet(w, weapon);
        return feet <= 5 ? 0 : (feet - 5) * NaturalReachSquares(CreatureRules.CreatureSize(w, wielder)) * MetresPerFoot;
    }

    /// <summary>A reach weapon that can't strike inside its wielder's natural reach (all but the spiked chain and the whip: Adjacent 1).</summary>
    public static bool ReachOnly(World w, Item? weapon) => ReachFeet(w, weapon) > 5 && Use(w, weapon, "Adjacent") != 1;

    /// <summary>A weapon that threatens nothing around its wielder (the whip: NoThreat 1), so makes no attack of opportunity.</summary>
    public static bool NoThreat(World w, Item? weapon) => weapon != null && ForkClassRules.Pnp(w) && Use(w, weapon, "NoThreat") == 1;

    /// <summary>A melee weapon whose use draws attacks of opportunity as a shot does (the whip: Provokes 1).</summary>
    public static bool ProvokesLikeAShot(World w, Item? weapon) => weapon != null && ForkClassRules.Pnp(w) && Use(w, weapon, "Provokes") == 1;

    /// <summary>
    /// The melee weapon a creature has to hand right now: the main hand's if that isn't a shooter; under the tabletop rules
    /// the off hand's beside a shooter held in one hand (a hand crossbow and a short sword). <paramref name="armed"/> is
    /// false when it holds a shooter and nothing to strike with; a null weapon with armed true is a natural weapon or fist.
    /// </summary>
    public static Item? MeleeInHand(World w, CreatureCombatRules rules, Creature c, out bool armed)
    {
        var (main, off, _) = rules.Weapons(c);
        armed = true;
        if (main == null || !rules.Stats(main).Ranged) return main;
        if (ForkClassRules.Pnp(w) && off != null && off != main && !rules.Stats(off).Ranged && IsMelee(w, off)) return off;
        armed = false;
        return null;
    }

    /// <summary>No reloading; a free action; a move action; a full-round action.</summary>
    public const int ReloadNone = 0, ReloadFree = 1, ReloadMove = 2, ReloadFullRound = 3;

    /// <summary>
    /// What loading this weapon again costs its wielder after each shot (tabletop rules; fork_weaponuse Reload: 1 a move
    /// action, 2 a full-round action). Rapid Reload makes each one step cheaper, unless the row's RapidReload is 0.
    /// </summary>
    public static int ReloadCost(World w, Creature c, Item? weapon)
    {
        if (weapon == null || !ForkClassRules.Pnp(w)) return ReloadNone;
        if (Magazine(w, weapon) > 0) return ReloadFullRound;   // a new magazine: a full-round action (PHB repeating crossbow)
        int kind = Use(w, weapon, "Reload");
        if (kind is not (1 or 2)) return ReloadNone;
        bool rapid = CreatureRules.HasFeat(w, c, CombatK.FeatRapidReload, ignoreUses: true) && UseOr(w, weapon, "RapidReload", 1) != 0;
        return kind + 1 - (rapid ? 1 : 0);
    }

    /// <summary>The shots a magazine holds (fork_weaponuse Magazine: 5 for a repeating crossbow); 0 for a weapon without one, and under the classic rules.</summary>
    public static int Magazine(World w, Item? weapon) => weapon == null || !ForkClassRules.Pnp(w) ? 0 : Math.Max(0, UseOr(w, weapon, "Magazine", 0));

    /// <summary>Item local int: a composite bow's Strength rating (request 522): each point wants one point of Strength modifier.</summary>
    public const string CompositeLocal = "OW_COMPOSITE_RATING";

    /// <summary>The Strength rating of a composite bow (0 for none, and under the classic rules).</summary>
    public static int CompositeRating(World w, Item? weapon) =>
        weapon == null || !ForkClassRules.Pnp(w) ? 0 : Math.Max(0, weapon.Locals.Ints.GetValueOrDefault(CompositeLocal));

    /// <summary>fork_weaponuse SetAgainstCharge 1: a weapon that may be set against a charge (PHB p.113: spear, longspear and the like); tabletop only.</summary>
    public static bool SetsAgainstCharge(World w, Item? weapon) =>
        weapon != null && ForkClassRules.Pnp(w) && (UseOr(w, weapon, "SetAgainstCharge", 0) == 1 || BayonetSetsAgainstCharge(w, weapon));

    /// <summary>Request 586 item 11: a crossbow with a bayonet (fork_gear Blade names the spear it counts as) may be set against a charge when that spear may.</summary>
    static bool BayonetSetsAgainstCharge(World w, Item weapon)
    {
        int blade = Rules.ForkGear.BladeBase(w, weapon);
        if (blade < 0) return false;
        var t = w.Resources.TwoDA("fork_weaponuse");
        if (t.ColumnIndex("SetAgainstCharge") < 0) return false;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == blade) return t.GetInt(i, "SetAgainstCharge", 0) == 1;
        return false;
    }

    static int UseOr(World w, Item weapon, string column, int otherwise)
    {
        var t = w.Resources.TwoDA("fork_weaponuse");
        if (t.ColumnIndex(column) < 0) return otherwise;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == weapon.BaseItem) return t.GetInt(i, column, otherwise);
        return otherwise;
    }

    /// <summary>A weapon of melee: held, not shot or thrown.</summary>
    public static bool IsMelee(World w, Item weapon)
    {
        var t = w.Resources.TwoDA("baseitems");
        return t.GetInt(weapon.BaseItem, "WeaponType") != 0 && t.IsEmpty(weapon.BaseItem, "RangedWeapon");
    }

    /// <summary>
    /// fork_stable.2da (Race, Feat, Bonus, Overrun): the bonus on the checks against being tripped, overrun or bull rushed
    /// of a creature with more than two legs or otherwise stable: the best that applies, by race or feat. A row with
    /// Overrun 0 doesn't count against an overrun (the dwarf's stability is against bull rushes and trips alone).
    /// </summary>
    public static int Stability(World w, Creature c, bool overrun = false)
    {
        // Four legs steady nobody in the air.
        if (CreatureRules.IsFlying(c)) return 0;
        int gear = Rules.ForkGear.StableBonus(w, c);   // 586-9: stability weights
        var t = w.Resources.TwoDA("fork_stable");
        int best = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (overrun && t.GetInt(i, "Overrun", 1) == 0) continue;
            else if (t.GetInt(i, "Race", -1) == Rules.ForkRaceOverlay.TraitRace(c) && !t.IsEmpty(i, "Race")
                || t.GetInt(i, "Appearance", -1) is >= 0 and var look && c.AppearanceType == look
                || t.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) best = Math.Max(best, t.GetInt(i, "Bonus", 4));
        return best + gear;
    }
}
