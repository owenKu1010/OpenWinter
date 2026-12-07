using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 624 items 3 and 4 (Complete Mage, Eldritch Disciple and Eldritch Theurge), natively with the native invocations (system INVOCATIONS on): a spell and the eldritch blast joined. The player arms one way
/// (OW_EldritchArm); the next spell that fits is cast that way, taking a full-round action (the spell's own, and the move action). A spell that does not fit goes off as usual and the arming stays.
/// <list type="bullet">
/// <item><see cref="Weave"/> (5th level, disciple with a divine spell, theurge with an arcane one): the spell, at a creature other than the caster, of a level at least the essence's, goes off and then the essence chosen has its own effect
/// (with its save at the blast's DC) on that creature, and an essence of an energy type changes the spell's energy damage to that creature into it. An essence with neither fits no spell. 3 + Charisma modifier times a day (at least 1), until a rest.</item>
/// <item><see cref="Spellblast"/> (theurge 3rd level; neither it nor Greatreach takes a casting longer than a standard action): an arcane spell with an area (spells.2da TargetShape) aimed at a creature: the blast is thrown at it, and on a hit the spell goes off centred where it stands. A miss loses the spell.</item>
/// <item><see cref="Greatreach"/> (theurge 10th level): an arcane spell with range touch aimed at a creature: the blast is thrown at it, and on a hit the spell takes effect on it. A miss loses the spell.</item>
/// </list>
/// </summary>
public static class ForkEldritchSpell
{
    public const int Disciple = ForkDivineGift.Class, Theurge = 185;
    public const int Weave = 1, Spellblast = 2, Greatreach = 3;
    public const string ArmLocal = "OW_ELDRITCH_ARM", UsedLocal = "OW_UNTIL_REST_WEAVE";

    static int WeavesLeft(World w, Creature c) =>
        Math.Max(1, 3 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha)) - c.Locals.Ints.GetValueOrDefault(UsedLocal);

    static bool Has(World w, Creature c, int mode) => mode switch
    {
        Weave => (CreatureRules.ClassLevel(c, Disciple) >= 5 || CreatureRules.ClassLevel(c, Theurge) >= 5) && WeavesLeft(w, c) > 0,
        Spellblast => CreatureRules.ClassLevel(c, Theurge) >= 3,
        Greatreach => CreatureRules.ClassLevel(c, Theurge) >= 10,
        _ => false,
    };

    /// <summary>Arms (or with 0 disarms). False when the creature can't use that way.</summary>
    public static bool Arm(World w, Creature c, int mode)
    {
        if (mode == 0) { c.Locals.Ints.Remove(ArmLocal); return true; }
        if (!ForkInvocations.On(w) || !Has(w, c, mode)) return false;
        c.Locals.Ints[ArmLocal] = mode;
        return true;
    }

    /// <summary>
    /// Called as a spell cast from a spellbook is about to go off. True when it was joined to the blast here (the caller must not run it again). <paramref name="fullRound"/>: this casting takes the whole round
    /// (metamagic on a spontaneous spell). Spellblast and Greatreach Blast take only spells of a standard action or less (that, and fork_casttime).
    /// </summary>
    public static bool Cast(World w, Creature c, SpellCastInfo info, bool fullRound = false)
    {
        int mode = c.Locals.Ints.GetValueOrDefault(ArmLocal);
        if (mode == 0 || !ForkInvocations.On(w) || !Has(w, c, mode)) return false;
        if (info.CastItem != GameObject.InvalidId || info.FeatId >= 0 || info.ClassType < 0 || info.ClassType == NwRules.ClassInvalid) return false;
        if (w.Get(info.Target) is not Creature target || target == c) return false;
        bool arcane = Progression.ForkVariantEffects.IsArcane(w, c, info.ClassType);
        int essence = c.Locals.Ints.GetValueOrDefault(PrcKnownControls.Essence1);
        var spells = w.Resources.TwoDA("spells");
        if (mode != Weave && (fullRound || ForkCastTimes.Of(w, info.SpellId, -1, c).Seconds > 6f)) return false;
        int energy = 0;
        switch (mode)
        {
            case Weave:
                if (!(arcane ? CreatureRules.ClassLevel(c, Theurge) >= 5 : CreatureRules.ClassLevel(c, Disciple) >= 5)) return false;
                if (essence == 0 || info.SpellLevel < ForkInvocationsCast.EssenceLevel(w, essence)
                    || ForkInvocationsCast.PlanFor(w, c, essence, ForkInvocationsCast.BlastSpell) is not { } plan) return false;
                energy = ForkInvocationsCast.DamageType(plan.Damage);
                if (!ForkMetaMagic.IsEnergyDamage(energy)) energy = 0;
                if (plan.Effect.Length == 0 && energy == 0) return false;
                break;
            case Spellblast:
                string shape = spells.Get(info.SpellId, "TargetShape").Trim();
                if (!arcane || shape.Length == 0 || shape == "****") return false;
                break;
            case Greatreach:
                if (!arcane || !spells.Get(info.SpellId, "Range").Trim().Equals("T", StringComparison.OrdinalIgnoreCase)) return false;
                break;
        }
        c.Locals.Ints.Remove(ArmLocal);
        TurnEconomy.Spend(w, c, TurnEconomy.Move);   // the whole thing is a full-round action
        var system = w.System<SpellSystem>();
        if (mode == Weave)
        {
            if (!ForkCheat.NoCost(c)) c.Locals.Ints[UsedLocal] = c.Locals.Ints.GetValueOrDefault(UsedLocal) + 1;
            // an essence that changes the damage changes the woven spell's energy damage to this creature too
            int outer = system.EnergyOverride;
            if (energy != 0) { system.EnergyOverride = energy; system.EnergyOnly = target.Id; }
            try { system.RunImpact(c, info); }
            finally { system.EnergyOverride = outer; system.EnergyOnly = 0; }
            if (!target.IsDestroyed && !HitPoints.IsDead(target)) ForkInvocationsCast.ApplyEssence(w, c, target, essence);
            return true;
        }
        bool thrown = ForkInvocationsCast.ThrowAt(w, c, target, hit =>
        {
            if (mode == Spellblast) { info.Target = GameObject.InvalidId; info.TargetLocation = hit.Location; }
            else { info.Target = hit.Id; info.TargetLocation = hit.Location; }
            var combat = w.System<CombatSystem>();
            if (mode == Greatreach) combat.SureTouch = (c.Id, hit.Id);   // the blast was the touch
            try { system.RunImpact(c, info); }
            finally { combat.SureTouch = null; }
        });
        if (!thrown) system.RunImpact(c, info);   // no blast to ride: the spell goes off as cast
        return true;
    }

    /// <summary>EldritchArm (push the creature, 0 disarm, 1 weave, 2 spellblast, 3 greatreach; pops 1 when done).</summary>
    [NwnxFunc("OpenWinter", "EldritchArm")]
    static void Call(NwnxCall n)
    {
        int mode = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Arm(n.World, c, mode) ? 1 : 0);
    }
}
