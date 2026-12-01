using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>A five-foot step doesn't give up a readied attack; more does.</summary>
    const float ReadyStep = 1.6f;

    /// <summary>
    /// Vicious Strike (the Occult Slayer): readies an attack against a caster for a round. It takes the round's own attacks, and is
    /// given up by moving away or attacking.
    /// </summary>
    public bool ReadyViciousStrike(Creature c, Creature target)
    {
        if (c == target || c.IsDead || target.IsDead || c.Area == null || c.Area != target.Area || !CanAttack(c)
            || !CreatureRules.HasFeat(_world, c, OccultSlayerRules.FeatVicious, ignoreUses: true)) return false;
        var s = State(c);
        BeginSpellRound(c, RoundSeconds, endRoundEvent: false);
        s.Ready = (target.Id, _world.RuleTime + RoundSeconds, c.Position);
        return true;
    }

    public bool HasReadied(Creature c) => TryState(c) is { Ready: not null };

    /// <summary>
    /// A creature starts to cast: whoever has readied a Vicious Strike against it, and reaches and sees it, makes it now, for
    /// double damage. A readied attack isn't one of opportunity and comes whether the caster is on the defensive or not.
    /// </summary>
    public void StrikeCaster(Creature caster)
    {
        if (caster.Area is not { } area || Creature is not { } r) return;
        foreach (var o in area.Objects.ToArray())
        {
            if (caster.IsDead || caster.Area != area) return;
            if (o is not Creature c || TryState(c) is not { Ready: { } ready } s || ready.Target != caster.Id) continue;
            if (_world.RuleTime > ready.Until || c.IsDead || Vector3.Distance(c.Position, ready.From) > ReadyStep)
            {
                s.Ready = null;
                continue;
            }
            if (!CanAttack(c) || !CombatHooks.CanSee(_world, c, caster)) continue;
            if (Distance2(c, caster) > (Shoots(c) ? MaxAttackRange(c, caster) : MeleeReach(c, caster))) continue;
            s.Ready = null;
            bool idle = TargetOf(c) == GameObject.InvalidId && !(c.Actions.Count > 0 && c.Actions[0] is AttackAction);
            var a = Rules.Context(c, caster, NaturalWeapons.Single(_world, r, c), false, Dice);
            a.ViciousStrike = true;
            Resolve(a);
            if (idle && !c.IsDead && !caster.IsDead && !HitPoints.IsDead(caster))
                c.Actions.Insert(0, new AttackAction { Target = caster.Id });
        }
    }
}
