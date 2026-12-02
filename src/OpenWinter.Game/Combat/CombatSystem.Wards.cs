using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What a ward does to a creature attacking its bearer, before the attack roll (request 213). Tabletop rules only.
/// <list type="bullet">
/// <item>Bearer's local int <see cref="WardSummonedLocal"/> = an alignment (ALIGNMENT_EVIL 5, ALIGNMENT_GOOD 4, ...): a
/// summoned creature of that alignment can't touch it, so its melee attack with natural weapons or none fails
/// (PHB p.266 "Protection from Evil", third effect). The ward doesn't stop weapons or ranged attacks.</item>
/// <item>Bearer's local int <see cref="WardNauseaDcLocal"/> &gt; 0: an attacker of the alignment in
/// <see cref="WardNauseaAlignLocal"/> (0 = evil) makes a Fortitude save against that DC or is nauseated for 1d4
/// rounds, and that attack is lost (Complete Psionic "Exalted Glory"). A nauseated creature (an EFFECT_TYPE_DAZED
/// tagged <see cref="NauseatedTag"/>) makes no further saves until it wears off.</item>
/// <item>Any script: OW_ON_ATTACKED_BEFORE runs with OBJECT_SELF the bearer and ATTACKER; skipping it makes the attack
/// fail (feedback "Warded").</item>
/// </list>
/// The script that grants the ward sets and later removes the locals.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Bearer's local int: the alignment of summoned creatures that can't touch it (0 = no ward).</summary>
    public const string WardSummonedLocal = "OW_WARD_SUMMONED";
    /// <summary>Bearer's local int: the Fortitude DC an attacker of <see cref="WardNauseaAlignLocal"/> makes or is nauseated.</summary>
    public const string WardNauseaDcLocal = "OW_WARD_NAUSEA_DC";
    /// <summary>Bearer's local int: which attackers save against nausea (ALIGNMENT_*; 0 = evil).</summary>
    public const string WardNauseaAlignLocal = "OW_WARD_NAUSEA_ALIGN";
    /// <summary>The tag of the dazed effect a failed save gives: nauseated.</summary>
    public const string NauseatedTag = "OW_NAUSEATED";
    public const string AttackedEvent = "OW_ON_ATTACKED";

    /// <summary>A ward on the target stops this attack before the roll: true when the attack fails.</summary>
    bool Warded(AttackOutcome o, Creature target)
    {
        var a = o.Context;
        var att = a.Attacker;
        if (!ForkClassRules.Pnp(_world) || att == target) return false;
        var ev = Nwnx.NwnxEvent.Begin(_world, AttackedEvent, target)?.AddObject("ATTACKER", att.Id);
        if (ev != null)
        {
            bool go = ev.Before();
            ev.After();
            if (!go) { o.Feedback.Add("Warded"); return true; }
        }
        int summoned = target.Locals.Ints.GetValueOrDefault(WardSummonedLocal);
        if (summoned != 0 && !a.Ranged && att.AssociateType == AssociateService.Summoned && OfAlignment(att, summoned)
            && (a.Weapon == null || (Creature is { } r && r.Stats(a.Weapon).Creature)))
        {
            o.Feedback.Add("Warded");
            return true;
        }
        int dc = target.Locals.Ints.GetValueOrDefault(WardNauseaDcLocal);
        if (dc > 0 && OfAlignment(att, target.Locals.Ints.GetValueOrDefault(WardNauseaAlignLocal) is var al and not 0 ? al : NwRules.AlignEvil)
            && !att.Effects.Any(e => e.Tag == NauseatedTag)
            && SavingThrow(att, NwRules.SaveFort, dc, NwRules.SaveTypeAll, target) == 0)
        {
            var e = MakeEffect("DAZED", target);
            e.Tag = NauseatedTag;
            ApplyEffect(e, att, Dice.Roll(4) * RoundSeconds);
            o.Feedback.Add("Nauseated");
            return true;
        }
        return false;
    }
}
