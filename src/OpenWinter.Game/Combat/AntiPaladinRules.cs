using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Anti-Paladin (Dragon Magazine 312; a base class restored from the old class pack): Smite Good, Slaughter the
/// Weak, the Aura of Fear, the daily uses of Turn Outsider and the caster level a Death Knell lends.
/// A feat's strength follows the levels of its class (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class AntiPaladinRules
{
    public const int FeatSmite = 27800, FeatSlaughter = 27802, FeatAura = 27803, FeatTurn = 27805;
    /// <summary>Set on the anti-paladin by its aura's switch: the aura is suppressed.</summary>
    public const string AuraOffLocal = "ZH_AP_AURA_OFF";
    /// <summary>The effect its Death Knell leaves on the anti-paladin.</summary>
    public const string KnellTag = "ZH_APKnell";
    const float AuraFeet = 10f, FeetToMeters = 0.3048f;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static bool Good(GameObject? o) => o is Creature t && CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignGood;

    // ------------------------------------------------------------------ Smite Good

    /// <summary>The anti-paladin's own Smite Good: a melee attack against a good creature.</summary>
    public static bool SmiteApplies(AttackContext a) => a.SpecialFeat == FeatSmite && !a.Ranged && Good(a.Target);

    /// <summary>Damage of that smite: one point for each anti-paladin level.</summary>
    public static int SmiteLevel(AttackContext a) => Math.Max(1, DervishRules.Level(a.World, a.Attacker, FeatSmite));

    // ------------------------------------------------------------------ Slaughter the Weak

    /// <summary>
    /// Slaughter the Weak: +2 (morale) on melee attack and damage rolls against a creature with fewer Hit Dice.
    /// The old class pack never had it, so not under the classic rules.
    /// </summary>
    public static int Slaughter(AttackContext a) =>
        !a.Ranged && a.Target is Creature t && t.TotalLevel < a.Attacker.TotalLevel && !ForkMetaMagic.Classic(a.World)
        && Has(a.World, a.Attacker, FeatSlaughter) ? 2 : 0;

    // ------------------------------------------------------------------ Aura of Fear

    static bool Conscious(Creature c) => !c.IsDead && !c.IsDying && !c.IsDestroyed;

    static bool AuraOn(World w, Creature c) => Conscious(c) && c.Locals.Ints.GetValueOrDefault(AuraOffLocal) == 0 && Has(w, c, FeatAura);

    /// <summary>The anti-paladin is immune to fear while conscious (the aura's switch doesn't turn that off).</summary>
    public static bool Immune(World w, Creature c, int immunity) => immunity == NwRules.ImmunityFear && Conscious(c) && Has(w, c, FeatAura);

    /// <summary>Aura of Fear: -4 (morale) on saves against fear for enemies within 10 feet of a conscious anti-paladin.</summary>
    public static int FearSavePenalty(World w, GameObject target, int saveType)
    {
        if (saveType != NwRules.SaveTypeFear || target is not Creature t || t.Area == null) return 0;
        float reach = AuraFeet * FeetToMeters;
        foreach (var o in t.Area.Objects)
            if (o is Creature c && c != t && System.Numerics.Vector3.Distance(c.Position, t.Position) <= reach + 0.01f && AuraOn(w, c)
                && w.Factions.ReputationOf(c, t) is >= 0 and <= FactionTable.HostileTo) return -4;
        return 0;
    }

    // ------------------------------------------------------------------ Turn Outsider, Death Knell

    /// <summary>Turn Outsider: 3 a day plus the Charisma modifier, and Extra Turning's uses on top.</summary>
    public static int TurnUses(World w, Creature c, int feat, int uses)
    {
        if (feat != FeatTurn) return uses;
        int n = 3 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);
        if (CreatureRules.OwnsFeat(w, c, NwRules.FeatExtraTurning)) n += ForkMetaMagic.Classic(w) ? Ruleset.Int(w, "FEAT_EXTRA_TURNING_BONUS_TURNS", 6) : 4;
        return Math.Max(0, n);
    }

    /// <summary>A Death Knell's stolen life: +1 to the caster level of the anti-paladin's spells while it lasts.</summary>
    public static int KnellCasterLevel(Creature c) => c.Effects.Any(e => e.Tag == KnellTag) ? 1 : 0;
}
