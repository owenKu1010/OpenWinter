using OpenWinter.Game.Scripting;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    const int DisruptionDc = 14, ThunderDc = 14, MercyCushion = 10000, Magical = 8;

    bool HasDeafness(Creature c) => c.Effects.Any(e => e.Type == EffectConstants.Of(_world)["EFFECT_TYPE_DEAF"]);

    /// <summary>A hit with a signature weapon: vorpal, wounding and disruption (Dungeon Master's Guide 224-226).</summary>
    void KensaiHit(AttackOutcome o)
    {
        var a = o.Context;
        // A vicious weapon bites its wielder too: 1d6, not reduced by anything.
        if (KensaiRules.Vicious(a) && a.Attacker is Creature self && !self.IsDead)
            ApplyEffect(MakeEffect("DAMAGE", self, a.Dice.Roll(1, 6), Magical, 0), self, 0);
        if (a.Target is not Creature t || t.IsDead || Creature is not { } r) return;
        if (KensaiRules.Release(a) is { } stored && a.Attacker is Creature caster)
            _world.System<OpenWinter.Game.Spells.SpellSystem>().RunImpact(caster, stored);
        if (o.Critical && KensaiRules.Thunders(a) && !HasDeafness(t)
            && SavingThrow(t, NwRules.SaveFort, ThunderDc, NwRules.SaveTypeSonic, a.Attacker) == 0)
        {
            var deaf = MakeEffect("DEAF", a.Attacker);
            deaf.SubType = EffectConstants.Of(_world).Supernatural;
            ApplyEffect(deaf, t, -1);
        }
        // tabletop: a creature without a head can't lose it (classic: only immunity to critical hits, as NWN)
        if (KensaiRules.Vorpal(o) && (!ForkRaceGaps.Tabletop(_world) || ForkRaceGaps.HasHead(_world, t))
            || KensaiRules.Disrupts(a) && SavingThrow(t, NwRules.SaveWill, DisruptionDc, NwRules.SaveTypeAll, a.Attacker) == 0)
        {
            ApplyEffect(MakeEffect("DEATH", a.Attacker, 1, 1), t, 0);
            o.Killed = HitPoints.IsDead(t);
        }
        else if (!r.IsCriticalImmune(a) && KensaiRules.Wounds(a))
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, NwRules.AbilityCon, 1), t, -1);
    }
}
