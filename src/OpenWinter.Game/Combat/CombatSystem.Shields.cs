using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Damage shields (EffectDamageShield: fire shield, elemental shield, death armor; both rule sets). When a melee blow
/// lands, each shield on the one struck deals its damage to the attacker: the flat amount plus a roll of the
/// iprp_damagecost.2da row (DAMAGE_BONUS_*), of the shield's damage type. A shield tagged OW_SHIELD_TAKEN (TagEffect)
/// instead gives back the damage the blow did, at most its amount (no limit when 0): Empathic Feedback.
/// </summary>
public sealed partial class CombatSystem
{
    public const string ShieldTakenTag = "OW_SHIELD_TAKEN", ShieldTag = "OW_SHIELD";

    /// <summary>
    /// Request 456 item 22: limits written after the tag, split by ';' (the tag itself is OW_SHIELD or OW_SHIELD_TAKEN): BARE, only
    /// blows struck with bare hands or a natural weapon bring the shield's damage back; REFLEX=dc, the attacker takes half when it
    /// makes a Reflex save against that DC; REFLEXNONE=dc, none at all.
    /// </summary>
    static (bool Shield, bool Taken, bool Bare, int Half, int None, bool NoReach) ShieldTagOf(string tag)
    {
        if (!tag.StartsWith(ShieldTag, StringComparison.Ordinal)) return default;
        var parts = tag.Split(';');
        if (parts[0] != ShieldTag && parts[0] != ShieldTakenTag) return default;
        bool bare = false, noReach = false; int half = 0, none = 0;
        foreach (var part in parts.Skip(1))
        {
            if (part == "BARE") bare = true;
            else if (part == "NOREACH") noReach = true;   // request 740-4
            else if (part.StartsWith("REFLEX=", StringComparison.Ordinal) && int.TryParse(part.AsSpan(7), out int h)) half = h;
            else if (part.StartsWith("REFLEXNONE=", StringComparison.Ordinal) && int.TryParse(part.AsSpan(11), out int z)) none = z;
        }
        return (true, parts[0] == ShieldTakenTag, bare, half, none, noReach);
    }

    void DamageShields(AttackOutcome o)
    {
        Rend(o);   // request 340
        BiteHit(o);   // request 365
        ForkElementals.OnHit(_world, o.Context, o.Dealt);   // request 424
        ForkGrisgol.Defend(_world, o.Context, o.Dealt);   // request 438
        ForkGolems.Defend(_world, o.Context, o.Dealt);   // request 440
        ForkGolems.OnHit(_world, o.Context, o.Dealt);
        ForkDissolve.Struck(_world, o.Context);          // request 514
        ForkDissolve.OnHit(_world, o.Context, o.Dealt);
        if (o.Dealt > 0) LegacyAbilities.OnHit(_world, o);   // request 718: a charged blow
        if (o.Dealt > 0) ForkLivingSpell.OnHit(_world, o);    // request 719
        if (o.Dealt > 0) ForkRods.OnHit(_world, o);   // request 397: Withering, the Viper
        var a = o.Context;
        if (a.Ranged || a.Target is not Creature tc || a.Attacker == tc || a.Attacker.IsDead) return;
        int shield = EffectConstants.Of(_world)["EFFECT_TYPE_ELEMENTALSHIELD"];
        var shields = tc.Effects.Where(e => e.Type == shield).ToList();
        foreach (var e in shields)
        {
            if (a.Attacker.IsDead) break;
            var tag = ShieldTagOf(e.Tag);
            bool taken = e.Tag == ShieldTakenTag || tag.Taken;
            if (tag.NoReach && a.Weapon != null && !NaturalWeapons.Is(a.Weapon) && ForkWeapons.ReachFeet(_world, a.Weapon) > 5) continue;
            if (tag.Bare && !(a.Weapon == null || a.CreatureWeapon || NaturalWeapons.Is(a.Weapon))) continue;
            int amount = taken
                ? (e.Ints[0] > 0 ? Math.Min(o.Dealt, e.Ints[0]) : o.Dealt)
                : e.Ints[0] + (Creature?.RollDamageCost(a.Dice, e.Ints[1]) ?? 0);
            if (amount <= 0) continue;
            if (tag.Half > 0 && CreatureRules.RollSave(_world, a.Attacker, NwRules.SaveReflex, tag.Half, NwRules.SaveTypeAll, tc) != CreatureRules.SaveFailed) amount /= 2;
            else if (tag.None > 0 && CreatureRules.RollSave(_world, a.Attacker, NwRules.SaveReflex, tag.None, NwRules.SaveTypeAll, tc) != CreatureRules.SaveFailed) continue;
            if (amount <= 0) continue;
            int type = e.Ints[2] > 0 ? e.Ints[2] : 1;
            HitPoints.Damage(_world, a.Attacker, tc.Id, amount, type);
        }
        // Request 335: retaliation a script granted; a reach weapon's blow is out of its range.
        if (a.Weapon != null && !NaturalWeapons.Is(a.Weapon) && ForkWeapons.ReachFeet(_world, a.Weapon) > 5) return;
        foreach (var r in ForkCombatGrants.RetaliationsOf(tc).ToList())
        {
            if (a.Attacker.IsDead) break;
            int amount = 0;
            for (int i = 0; i < r.Count; i++) amount += a.Dice.Roll(r.Faces);
            if (amount > 0) HitPoints.Damage(_world, a.Attacker, tc.Id, amount, r.DamageType);
        }
    }
}
