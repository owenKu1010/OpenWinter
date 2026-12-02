using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// One smite granted by a power or spell (request 211; Complete Psionic "Planar Champion" and "Exalted Glory": smite evil
/// or good once, adding the manifester level). The attacker's local int <see cref="SmiteOnceLocal"/> is the extra damage
/// and <see cref="SmiteOnceAlignLocal"/> which foes it works on (ALIGNMENT_GOOD 4, ALIGNMENT_EVIL 5, ALIGNMENT_LAWFUL 2,
/// ALIGNMENT_CHAOTIC 3; 0 = anyone). Its next attack uses it up, hit or miss, as a smite on a foe of the wrong
/// alignment is used up for nothing (PHB p.44); on a hit against a foe of that alignment the damage is added to the
/// weapon's damage, multiplied on a critical hit. Tabletop rules only; the script removes the locals when the power ends.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Creature local int: extra damage of its next attack (one smite).</summary>
    public const string SmiteOnceLocal = "OW_SMITE_ONCE";
    /// <summary>Creature local int: the alignment that smite works on (ALIGNMENT_* constant; 0 = any).</summary>
    public const string SmiteOnceAlignLocal = "OW_SMITE_ALIGN";

    /// <summary>Whether <paramref name="t"/> is of alignment <paramref name="align"/> (ALIGNMENT_*; 0 or ALL = anyone).</summary>
    public static bool OfAlignment(GameObject t, int align)
    {
        if (align == NwRules.AlignAll) return true;
        if (t is not Creature c) return false;
        return align is NwRules.AlignGood or NwRules.AlignEvil
            ? CreatureRules.GoodEvil(c.GoodEvil) == align
            : align is NwRules.AlignLawful or NwRules.AlignChaotic
                ? CreatureRules.LawChaos(c.LawfulChaotic) == align
                : CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignNeutral || CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignNeutral;
    }

    /// <summary>The smite's damage joins a hit's damage (when it applies); the label is shown with the attack.</summary>
    void AddSmiteOnce(AttackOutcome o)
    {
        var a = o.Context;
        int bonus = a.Attacker.Locals.Ints.GetValueOrDefault(SmiteOnceLocal);
        if (bonus <= 0 || !ForkClassRules.Pnp(_world) || o.Damage is not { } d) return;
        if (!OfAlignment(a.Target, a.Attacker.Locals.Ints.GetValueOrDefault(SmiteOnceAlignLocal))) return;
        int type = d.ByType.Count > 0 ? d.ByType.MaxBy(kv => kv.Value).Key : CombatK.DamageBludgeoning;
        d.Add(type, bonus * (o.Critical ? Math.Max(1, Rules.Critical(a).Multiplier) : 1));
        o.Feedback.Add("Smite");
    }

    /// <summary>The attack is over: a smite it carried is gone.</summary>
    void SpendSmiteOnce(Creature attacker)
    {
        if (!attacker.Locals.Ints.ContainsKey(SmiteOnceLocal) || !ForkClassRules.Pnp(_world)) return;
        attacker.Locals.Ints.Remove(SmiteOnceLocal);
        attacker.Locals.Ints.Remove(SmiteOnceAlignLocal);
    }
}
