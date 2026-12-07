using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Sight for combat purposes: whether an attacker can see its target (concealment from invisibility
/// and the target's darkness) and whether a defender can see its attacker (denied Dexterity, +2 to hit).
/// Hiding creatures count as unseen until the observer's perception has noticed them.
/// </summary>
public static class CombatVision
{
    public static bool Has(GameObject o, int effectType)
    {
        foreach (var e in o.Effects) if (e.Type == effectType) return true;
        return false;
    }

    /// <param name="darkness">Whether darkness on the target hides it (it does for concealment, not for the +2 of an unseen attacker).</param>
    public static bool CanSee(World world, Creature observer, GameObject target, bool darkness = true)
    {
        if (target is not Creature t) return !Has(observer, CombatK.EffectBlindness);
        if (Has(observer, CombatK.EffectBlindness)) return false;
        if (ForkGaze.Guard(world, observer) == ForkGaze.Shut) return false;   // request 771: eyes shut against a gaze
        if (observer is Creature mind && ForkUnaware.Of(mind, t)) return false;   // 接口 287
        if (!ForkPlaneLayer.Sees(world, observer, t)) return false;   // 接口 330
        if (observer is Creature walled && walled != t && ForkEncase.Has(walled, ForkEncase.Opaque)) return false;   // 接口 307
        // Nothing sees through the ground, either way.
        if (CreatureRules.IsBurrowing(t) || observer is Creature under && CreatureRules.IsBurrowing(under)) return false;
        // nondetection on the target: the observer's True Seeing or See Invisibility may not reach it
        // 接口 156: true seeing within a range (clear sight) counts as true seeing for what it reaches.
        bool trueSeeing = ForkNondetection.Sees(world, observer, t, CombatK.EffectTrueSeeing) || observer is Creature seer && t.Area == seer.Area
            && OpenWinter.Game.Rules.ForkAuras.TrueSightReaches(seer, System.Numerics.Vector3.Distance(seer.Position, t.Position));
        bool seeInvisible = trueSeeing || ForkNondetection.Sees(world, observer, t, CombatK.EffectSeeInvisible)
            || OpenWinter.Game.Rules.ForkPsiSenses.SteadfastSight(observer);   // 接口 175
        bool ultravision = trueSeeing || Has(observer, CombatK.EffectUltravision);
        // Blindsight (a race's ForkBlindsight): invisible creatures and darkness don't hide a creature this close.
        if (CreatureRules.BlindsightFeet(world, observer) is > 0 and var blind
            && System.Numerics.Vector3.Distance(observer.Position, t.Position) <= blind * (double)CreatureRules.FeetToMeters)
            seeInvisible = ultravision = true;
        // 接口 262: a zone turned pitch dark hides what stands in it from one whose darkvision or blindsight doesn't reach.
        if (darkness && !ultravision && OpenWinter.Game.Rules.ForkAreaLight.Hides(world, observer, t)) return false;
        // (Darkness on the observer itself doesn't stop it fighting, as on nwserver.)
        foreach (var e in t.Effects)
        {
            switch (e.Type)
            {
                case CombatK.EffectInvisibility or CombatK.EffectImprovedInvisibility:
                {
                    int kind = e.Ints[0] != 0 ? e.Ints[0] : e.Type == CombatK.EffectImprovedInvisibility ? CombatK.InvisibilityImproved : CombatK.InvisibilityNormal;
                    if (kind == CombatK.InvisibilityDarkness ? !ultravision : !seeInvisible) return false;
                    break;
                }
                case CombatK.EffectDarkness when !ultravision && darkness:
                    return false;
                case CombatK.EffectEthereal when !CreatureRules.SeesEthereal(world, observer):
                    return false;
            }
        }
        // A hiding creature is unseen until perception has spotted it.
        if (t.StealthMode && !trueSeeing && !observer.Society.Seen.Contains(t.Id)) return false;
        return true;
    }

    /// <summary>A helpless creature: paralysed, stunned, asleep, petrified, frozen in time.</summary>
    public static bool Helpless(GameObject o)
    {
        if (o is Creature { OutOfTime: true }) return true;
        foreach (var e in o.Effects)
            if (e.Type is CombatK.EffectParalyze or CombatK.EffectStunned or CombatK.EffectSleep or CombatK.EffectPetrify
                or CombatK.EffectCutsceneParalyze) return true;
        return false;
    }

    /// <summary>Has any of the Uncanny Dodge feats (keeps Dexterity when flat-footed or against unseen attackers).</summary>
    /// <summary>Creature local int: 1 = Uncanny Dodge, 2 = Improved Uncanny Dodge for as long as it is set (a power's or spell's script sets and clears it).</summary>
    public const string UncannyLocal = "OW_UNCANNY";

    /// <summary>Request 722: creature local int, uncanny dodge only against attackers mind-affecting could reach (XPH read hostility). Tabletop rules.</summary>
    public const string UncannyMindLocal = "OW_UNCANNY_MIND";

    /// <summary>Whether <paramref name="t"/> keeps its Dexterity against this attacker because it reads its mind.</summary>
    public static bool ReadsMind(World w, Creature t, Creature attacker) =>
        t.Locals.Ints.GetValueOrDefault(UncannyMindLocal) >= 1 && ForkClassRules.Pnp(w) && !ForkTurning.Cowering(t)
        && attacker.Race is not (CombatK.RaceConstruct or 24 or 25 or 29)   // construct, undead, vermin, ooze
        && !CreatureRules.IsImmune(w, attacker, NwRules.ImmunityMind, t);

    public static bool UncannyDodge(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(UncannyLocal) >= 1) return true;
        if (CreatureRules.HasFeat(w, c, CombatK.FeatUncannyDodge1, ignoreUses: true)) return true;
        if (CreatureRules.HasFeat(w, c, ForkDeadFeats.FeatDefensiveAwareness1, ignoreUses: true)) return true;   // the dwarven defender's
        for (int f = CombatK.FeatUncannyDodge2; f <= CombatK.FeatUncannyDodge6; f++)
            if (CreatureRules.HasFeat(w, c, f, ignoreUses: true)) return true;
        return false;
    }

    /// <summary>Uncanny Dodge 2 or better: can't be flanked (except by much stronger rogues).</summary>
    public static bool ImprovedUncannyDodge(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(UncannyLocal) >= 2) return true;
        if (CreatureRules.HasFeat(w, c, ForkDeadFeats.FeatDefensiveAwareness2, ignoreUses: true)) return true;
        for (int f = CombatK.FeatUncannyDodge2; f <= CombatK.FeatUncannyDodge6; f++)
            if (CreatureRules.HasFeat(w, c, f, ignoreUses: true)) return true;
        // Tabletop rules: Uncanny Dodge from a second class turns it into the improved one.
        return ForkClassRules.Pnp(w) && ForkClassRules.UncannyDodgeSources(w, c).Classes >= 2;
    }
}
