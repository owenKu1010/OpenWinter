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
    public const string ShieldTakenTag = "OW_SHIELD_TAKEN";

    void DamageShields(AttackOutcome o)
    {
        Rend(o);   // request 340
        BiteHit(o);   // request 365
        ForkElementals.OnHit(_world, o.Context, o.Dealt);   // request 424
        ForkGrisgol.Defend(_world, o.Context, o.Dealt);   // request 438
        ForkGolems.Defend(_world, o.Context, o.Dealt);   // request 440
        ForkGolems.OnHit(_world, o.Context, o.Dealt);
        if (o.Dealt > 0) ForkRods.OnHit(_world, o);   // request 397: Withering, the Viper
        var a = o.Context;
        if (a.Ranged || a.Target is not Creature tc || a.Attacker == tc || a.Attacker.IsDead) return;
        int shield = EffectConstants.Of(_world)["EFFECT_TYPE_ELEMENTALSHIELD"];
        var shields = tc.Effects.Where(e => e.Type == shield).ToList();
        foreach (var e in shields)
        {
            if (a.Attacker.IsDead) break;
            int amount = e.Tag == ShieldTakenTag
                ? (e.Ints[0] > 0 ? Math.Min(o.Dealt, e.Ints[0]) : o.Dealt)
                : e.Ints[0] + (Creature?.RollDamageCost(a.Dice, e.Ints[1]) ?? 0);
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
