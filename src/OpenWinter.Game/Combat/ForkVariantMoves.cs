using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>Request 740 (class variants, tabletop rules only): what of them the fight has to do.</summary>
public sealed partial class CombatSystem
{
    /// <summary>740-3: an effect with this tag goes once its bearer has been out of the fight for two rounds (ferocity's sickness).</summary>
    public const string UntilEncounterEndTag = "OW_UNTIL_ENCOUNTER_END";
    /// <summary>740-8: creature int local, how many free blows it gives back to those that strike at it in melee.</summary>
    public const string CounterattackLocal = "OW_COUNTERATTACK";
    const string QuietLocal = "OW_ENCOUNTER_QUIET";

    /// <summary>Once a round for each creature.</summary>
    internal void EncounterRound(Creature c)
    {
        if (!c.Effects.Any(e => e.Tag == UntilEncounterEndTag)) return;
        bool fighting = IsInCombat(c) || c.Area?.Objects.OfType<Creature>().Any(o => !o.IsDead && TargetOf(o) == c.Id) == true;
        int quiet = fighting ? 0 : c.Locals.Ints.GetValueOrDefault(QuietLocal) + 1;
        if (quiet >= 2)
        {
            _world.System<OpenWinter.Game.Rules.EffectSystem>().RemoveWhere(c, e => e.Tag == UntilEncounterEndTag);
            quiet = 0;
        }
        c.Locals.Ints[QuietLocal] = quiet;
    }

    /// <summary>740-8: after a melee attack, hit or miss, its target may strike back at once.</summary>
    void Counterattacks(AttackContext a)
    {
        if (a.Ranged || a.Kind == AttackKind.Opportunity || a.Target is not Creature t || t == a.Attacker || !ForkClassRules.Pnp(_world)) return;
        int left = t.Locals.Ints.GetValueOrDefault(CounterattackLocal);
        if (left <= 0 || !Threatens(t, a.Attacker)) return;
        t.Locals.Ints[CounterattackLocal] = left - 1;
        t.Locals.Touch(CounterattackLocal);
        var foe = a.Attacker;
        _world.After(0, () => { if (!foe.IsDestroyed && !t.IsDestroyed) FreeMeleeAttack(t, foe); });
    }

    /// <summary>740-6: a full-round action, one melee attack at full bonus on each of two creatures. False when it cannot be made.</summary>
    public bool StrikeTwo(Creature c, Creature first, Creature second)
    {
        if (!ForkClassRules.Pnp(_world) || c.IsDead || first == second || !Threatens(c, first) || !Threatens(c, second)
            || !TurnEconomy.Spend(_world, c, TurnEconomy.FullRound)) return false;
        FreeMeleeAttack(c, first);
        FreeMeleeAttack(c, second);
        return true;
    }

    [Nwnx.NwnxFunc("OpenWinter", "StrikeTwo")]
    static void StrikeTwoCall(Nwnx.NwnxCall n)
    {
        var second = n.PopObject<Creature>();
        var first = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } c && first != null && second != null && n.World.System<CombatSystem>().StrikeTwo(c, first, second) ? 1 : 0);
    }
}
