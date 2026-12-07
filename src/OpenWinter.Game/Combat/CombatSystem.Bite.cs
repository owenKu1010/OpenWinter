using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 365 (lycanthropes), tabletop rules only: what a creature's natural weapon does when it hurts in melee, by
/// creature local ints (a form's Specials set them, ForkForms):
/// OW_TRIP_BITE = 1: a free trip at once, +2 on the opposed check, no touch attack, nothing provoked, no trip back (the
/// wolf werewolf's bite); a target already down, or too large, is left alone.
/// OW_BITE_DISEASE = a disease.2da row: the target saves against that disease with a Fortitude save at DC
/// OW_BITE_DISEASE_DC when that is above 0, else 10 + half the biter's levels + its Constitution modifier (the book's DC
/// of an extraordinary disease), and a creature that is diseased already is not diseased again (EffectSystem.Afflictions).
/// Which natural weapon bites: the one marked OW_GRAB_TRIGGER = 1 when any is, else any creature weapon but a rake claw.
/// </summary>
public sealed partial class CombatSystem
{
    public const string TripBiteLocal = "OW_TRIP_BITE", BiteDiseaseLocal = "OW_BITE_DISEASE", BiteDiseaseDcLocal = "OW_BITE_DISEASE_DC";

    /// <summary>Index of the disease effect's integer that holds a Fortitude DC of its own (0: disease.2da's).</summary>
    public const int DiseaseDcSlot = 5;

    void BiteHit(AttackOutcome o)
    {
        var a = o.Context;
        var att = a.Attacker;
        if (o.Dealt <= 0 || a.Ranged || a.Target is not Creature t || t.IsDead || att == t || !ForkClassRules.Pnp(_world)) return;
        var ints = att.Locals.Ints;
        if (!ints.ContainsKey(TripBiteLocal) && !ints.ContainsKey(BiteDiseaseLocal)) return;
        if (a.Unarmed || !(a.CreatureWeapon || NaturalWeapons.Is(a.Weapon)) || !GrabTriggers(att, a.Weapon, HitNatural)) return;
        if (ints.GetValueOrDefault(TripBiteLocal) == 1 && !HasKnockdown(t) && !InGrapple(att)) TripOnHit(att, t, 2);
        if (t.IsDead || !ints.TryGetValue(BiteDiseaseLocal, out int row) || row < 0) return;
        int dc = ints.GetValueOrDefault(BiteDiseaseDcLocal);
        if (dc <= 0) dc = 10 + att.TotalLevel / 2 + CreatureRules.AbilityModifier(_world, att, NwRules.AbilityCon);
        var e = MakeEffect("DISEASE", att, row);
        e.Ints[DiseaseDcSlot] = dc;
        ApplyEffect(e, t, -1);
    }
}
