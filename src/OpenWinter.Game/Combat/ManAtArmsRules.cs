using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Man-at-Arms (a prestige class restored from the old class pack; no rulebook has it, so the tabletop rules follow the
/// pack's class description, and the classic rules its old scripts prc_manatarms, prc_maa_dam): General Specialization,
/// Master Critical, Focused Strike, Strike at the Core and Legendary Prowess. Furious Assault is a script. A feat's
/// strength follows the levels of its class (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class ManAtArmsRules
{
    public const int FeatGeneralSpec = 27832, FeatMasterCritical = 27833, FeatFocusedStrike = 27834, FeatStrikeCore = 27835,
        FeatFuriousAssault = 27836, FeatLegendaryProwess = 27837;
    const int Gloves = 36;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>A blow struck with a weapon: not a bare hand (gloves included) and not a claw, bite or slam.</summary>
    public static bool WithWeapon(AttackContext a) => a.Weapon is { } w && w.BaseItem != Gloves && !a.CreatureWeapon;

    /// <summary>
    /// General Specialization +1 with any weapon, +2 more with Legendary Prowess (+3), to attack and damage rolls alike
    /// (the old script: +1, or +3 with Legendary Prowess).
    /// </summary>
    public static int Prowess(AttackContext a)
    {
        if (!WithWeapon(a)) return 0;
        int n = Has(a.World, a.Attacker, FeatGeneralSpec) ? 1 : 0;
        return n + (Has(a.World, a.Attacker, FeatLegendaryProwess) ? 2 : 0);
    }

    /// <summary>Legendary Prowess: +2 AC.</summary>
    public static int ArmorClass(World w, Creature c) => Has(w, c, FeatLegendaryProwess) ? 2 : 0;

    /// <summary>Master Critical: Improved Critical with every weapon the creature has Weapon Focus in.</summary>
    public static bool MasterCritical(World w, Creature c, bool focused) => focused && Has(w, c, FeatMasterCritical);

    /// <summary>Focused Strike: with Power Attack on, more damage equal to the Dexterity modifier, at most what Power Attack takes off the attack.</summary>
    public static int FocusedStrike(AttackContext a, int powerAttack) =>
        powerAttack > 0 && Has(a.World, a.Attacker, FeatFocusedStrike)
            ? Math.Clamp(CreatureRules.AbilityModifier(a.World, a.Attacker, NwRules.AbilityDex), 0, powerAttack) : 0;

    /// <summary>
    /// Strike at the Core's Fortitude DC. Tabletop rules, the class description: 10 + class level to level 10, then 1 more every
    /// five levels after. Classic rules, the old script: 10 + class level.
    /// </summary>
    public static int CoreDc(World w, Creature c)
    {
        int level = DervishRules.Level(w, c, FeatStrikeCore);
        if (level <= 0) return 0;
        return ForkMetaMagic.Classic(w) || level <= 10 ? 10 + level : 20 + (level - 10) / 5;
    }

    /// <summary>The Fortitude DC of Strike at the Core for this blow, or 0 when it doesn't strike at the core.</summary>
    public static int StrikesCore(AttackContext a) => WithWeapon(a) ? CoreDc(a.World, a.Attacker) : 0;
}
