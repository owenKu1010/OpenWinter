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
    }
}
