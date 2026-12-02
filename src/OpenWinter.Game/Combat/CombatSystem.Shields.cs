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
    }
}
