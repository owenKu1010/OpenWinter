using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Hunter of the Dead (Complete Warrior 42-44; a fork addition): the Scar of Unlife it takes to become one (prerequisite type
/// UNLIFESCAR), Smite Undead, Spurn Death's Touch, True Death, Extra Turning and Sealed Life; and the Disrupting Weapon spell of its list.
/// </summary>
public static class HunterOfTheDeadRules
{
    public const int FeatSmite = 27304, FeatSpurn = 27305, FeatTrueDeath = 27306, FeatTurning = 27307, FeatSealed = 27309;
    /// <summary>An item property a Disrupting Weapon spell put on a melee weapon: ZH_Disrupt:caster level:save DC.</summary>
    public const string DisruptTag = "ZH_Disrupt:";
    const string ScarLocal = "ZH_HD_SCAR", DestroyedLocal = "ZH_HD_DESTROYED";

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static bool Undead(GameObject? o) => o is Creature { Race: NwRules.RacialTypeUndead };

    static Creature? By(World w, uint id)
    {
        var o = w.Get(id);
        return (o is AreaOfEffect area ? w.Get(area.Creator) : o) as Creature;
    }

    static bool Spell(World w, int spell) => spell >= 0 && w.Resources.TwoDA("spells").GetInt(spell, "UserType", 0) == 1;

    // ------------------------------------------------------------------ the Scar of Unlife

    static Item? Skin(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);

    /// <summary>
    /// An undead's drain: a negative level, or a lasting loss of ability points that isn't a spell's penalty.
    /// Poison and disease damage carry their own mark (Ints[2]).
    /// </summary>
    static bool Drain(World w, Effect e) => e.Type is NwRules.EffectNegativeLevel or NwRules.EffectAbilityDecrease && Undead(By(w, e.Creator))
        && (e.Type == NwRules.EffectNegativeLevel ? e.Ints[0] > 0
            : e.Ints[1] > 0 && e.Ints[2] == 0 && e.DurationType == EffectConstants.Of(w).Permanent && !Spell(w, e.SpellId));

    /// <summary>An effect has landed: the drained keep the scar for good, on their skin too (variables don't travel between modules).</summary>
    public static void Landed(World w, GameObject target, Effect e)
    {
        if (target is not Creature c || c.Locals.Ints.GetValueOrDefault(ScarLocal) == 1 || !Drain(w, e)) return;
        c.Locals.Ints[ScarLocal] = 1;
        if (Skin(c) is { } skin) skin.Locals.Ints[ScarLocal] = 1;
    }

    public static bool Scarred(World w, Creature c)
    {
        var skin = Skin(c);
        if (c.Locals.Ints.GetValueOrDefault(ScarLocal) != 1)
            return skin?.Locals.Ints.GetValueOrDefault(ScarLocal) == 1 || c.Effects.Any(e => Drain(w, e));
        if (skin != null) skin.Locals.Ints[ScarLocal] = 1;
        return true;
    }

    // ------------------------------------------------------------------ Smite Undead

    /// <summary>Two smites ordered for the same attack: Smite Evil and Smite Undead go together, anything else replaces.</summary>
    public static bool Together(int pending, int feat) =>
        pending == NwRules.FeatSmiteEvil && feat == FeatSmite || pending == FeatSmite && feat == NwRules.FeatSmiteEvil;

    static bool SmiteApplies(AttackContext a) => a.SmiteUndead && !a.Ranged && Undead(a.Target);

    public static int SmiteAttack(AttackContext a) =>
        SmiteApplies(a) ? Math.Max(0, CreatureRules.AbilityModifier(a.World, a.Attacker, NwRules.AbilityWis)) : 0;

    public static int SmiteDamage(AttackContext a) => SmiteApplies(a) ? DervishRules.Level(a.World, a.Attacker, FeatSmite) : 0;

    // ------------------------------------------------------------------ the other abilities

    /// <summary>Spurn Death's Touch: a positive Wisdom modifier on saves against spells and special effects used by undead.</summary>
    public static int SaveBonus(World w, GameObject target, GameObject? versus) =>
        target is Creature c && versus != null && Undead(By(w, versus.Id)) && Has(w, c, FeatSpurn)
            ? Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis)) : 0;

    /// <summary>True Death: an undead felled by the hunter's melee attack or spell can't be brought back.</summary>
    public static void TrueDeath(World w, GameObject victim, GameObject? killer)
    {
        if (Undead(victim) && HitPoints.IsDead(victim) && killer is Creature hunter && Has(w, hunter, FeatTrueDeath))
            victim.Locals.Ints[DestroyedLocal] = 1;
    }

    /// <summary>An instant effect has been applied to a target that was alive before it.</summary>
    public static void SpellDealt(World w, GameObject victim, Effect e)
    {
        if (Undead(victim) && HitPoints.IsDead(victim) && Spell(w, e.SpellId)) TrueDeath(w, victim, By(w, e.Creator));
    }

    /// <summary>Magic can't bring it back. What a module's own scripts do (a respawn button) isn't a spell.</summary>
    public static bool Destroyed(GameObject target, int spell) => spell >= 0 && target.Locals.Ints.GetValueOrDefault(DestroyedLocal) == 1;

    /// <summary>Extra Turning, the hunter's own, on top of the feat anyone can take: 4 a day, under classic rules what the original's feat gives.</summary>
    public static int TurningUses(World w, Creature c) =>
        !CreatureRules.OwnsFeat(w, c, FeatTurning) ? 0 : ForkClassRules.Pnp(w) ? 4 : Ruleset.Int(w, "FEAT_EXTRA_TURNING_BONUS_TURNS", 6);

    /// <summary>
    /// Sealed Life: the levels an energy drain takes are never really lost. By the book negative levels still come, and go after
    /// a day without a saving throw; under classic rules, where they stay until restored, they don't take hold (<see cref="Immune"/>).
    /// Returns how long (seconds) a lasting negative level stays, or null for as long as it was meant to.
    /// </summary>
    public static float? DrainSeconds(World w, GameObject target, Effect e) =>
        e.Type == NwRules.EffectNegativeLevel && target is Creature c && ForkClassRules.Pnp(w) && Has(w, c, FeatSealed)
            ? 24f * w.Clock.HourMs / 1000f : null;

    public static bool Immune(World w, Creature c, int immunity) =>
        immunity == NwRules.ImmunityNegativeLevel && !ForkClassRules.Pnp(w) && Has(w, c, FeatSealed);

    // ------------------------------------------------------------------ Disrupting Weapon

    /// <summary>
    /// The save DC a Disrupting Weapon's hit forces, 0 for none: undead with no more Hit Dice than the caster's level
    /// save (Will) or are destroyed.
    /// </summary>
    public static int DisruptDc(AttackContext a)
    {
        if (a.Ranged || a.Weapon == null || a.Target is not Creature t || !Undead(t)) return 0;
        int dc = 0;
        foreach (var p in a.Weapon.Properties)
        {
            if (!p.Valid || !p.Tag.StartsWith(DisruptTag, StringComparison.Ordinal)) continue;
            var parts = p.Tag[DisruptTag.Length..].Split(':');
            if (parts.Length >= 2 && int.TryParse(parts[0], out int level) && int.TryParse(parts[1], out int d) && t.TotalLevel <= level) dc = Math.Max(dc, d);
        }
        return dc;
    }
}
