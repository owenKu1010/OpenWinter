using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>Request 358: a blow of a creature with a template that spreads (lycanthropy, a vampire's drain) makes the target save Fortitude or take that template (<see cref="ForkTemplates.SpreadFrom"/>).</summary>
    void TemplateSpreadHit(AttackOutcome o)
    {
        var a = o.Context;
        if (a.Ranged || o.Dealt <= 0 || a.Target is not Creature t || t.IsDead) return;
        ForkTemplates.SpreadFrom(_world, a.Attacker, t, a.Weapon, a.CreatureWeapon, o.Dealt,
            dc => SavingThrow(t, NwRules.SaveFort, dc, NwRules.SaveTypeAll, a.Attacker) != 0);
        TemplateOnHit(a.Attacker, t, o);
    }

    /// <summary>Request 707: fork_template OnHit, a script run on the creature at every melee blow of it that deals damage, with the OW_ONATTACK_ locals of a WhenHit script.</summary>
    void TemplateOnHit(Creature c, Creature t, AttackOutcome o)
    {
        if (_world.Scripts == null) return;
        foreach (var script in ForkTemplates.HitScripts(_world, c))
        {
            c.Locals.Objects[ForkOnAttackSystem.TargetLocal] = t.Id;
            c.Locals.Ints[ForkOnAttackSystem.DamageLocal] = o.Dealt;
            c.Locals.Ints[ForkOnAttackSystem.CritLocal] = o.Critical ? 1 : 0;
            _world.Scripts.Run(script, c.Id);
            c.Locals.Objects.Remove(ForkOnAttackSystem.TargetLocal);
            c.Locals.Ints.Remove(ForkOnAttackSystem.DamageLocal);
            c.Locals.Ints.Remove(ForkOnAttackSystem.CritLocal);
        }
    }
}
