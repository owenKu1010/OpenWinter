using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Ultimate Ranger, a base class restored from the old class pack (no rulebook has it, so it follows the pack's class
/// description and its old scripts, the same under both rules): the favored enemy bonus by class level, Improved Favored
/// Enemy, Favored Power Attack, Grace, the totem and sneak attack choices, and the animal companion at full class level.
/// Hawk, Owl and Viper Totem, Track and Snare Mastery are scripts. A feat's strength follows the levels of its class
/// (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class UltimateRangerRules
{
    public const int FeatTrack = 27838, FeatGrace = 27839, FeatFavored = 27840, FeatSneak = 27842, FeatArmoredGrace = 27843,
        FeatDodgeFoe = 27844, FeatResistFoe = 27845, FeatHide = 27849, FeatImprovedFoe = 27850, FeatFoePower = 27851;

    const int LightArmour = 3, MediumArmour = 5;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static CreatureCombatRules? Rules(World w) => w.System<CombatSystem>().Rules as CreatureCombatRules;

    /// <summary>The favored enemy bonus the Ultimate Ranger's levels give: +1 at level 2, and 1 more every five levels (7, 12, 17...).</summary>
    public static int FoeBonus(World w, Creature c) =>
        DervishRules.Level(w, c, FeatFavored) is >= 2 and var level ? (level + 3) / 5 : 0;

    /// <summary>The favored enemy bonus against this target, or 0 if it is not a favored enemy.</summary>
    static int Against(World w, Creature c, GameObject? target) =>
        target != null && FoeBonus(w, c) is > 0 and var bonus && Rules(w)?.FavoredEnemy(c, target) == true ? bonus : 0;

    /// <summary>
    /// Favored enemy damage with what the class adds: the better of the ranger's bonus and the Ultimate Ranger's, 3 more
    /// with Improved Favored Enemy, and with Favored Power Attack the Power Attack penalty once more.
    /// </summary>
    public static int FoeDamage(AttackContext a, int ranger, int powerAttack)
    {
        var (w, c) = (a.World, a.Attacker);
        int damage = Math.Max(ranger, FoeBonus(w, c));
        if (Has(w, c, FeatImprovedFoe)) damage += 3;
        if (powerAttack > 0 && Has(w, c, FeatFoePower)) damage += powerAttack;
        return damage;
    }

    /// <summary>Grace: +1 on Reflex saves at level 3, 1 more every five levels to +4; light armor at most (medium with Armored Grace).</summary>
    public static int Grace(World w, Creature c)
    {
        int level = DervishRules.Level(w, c, FeatGrace);
        if (level < 3) return 0;
        int most = Has(w, c, FeatArmoredGrace) ? MediumArmour : LightArmour;
        return CreatureRules.ArmourBaseAC(w, c) > most ? 0 : Math.Min(4, (level + 2) / 5);
    }

    /// <summary>Dodge Favored Enemy: the favored enemy bonus as a dodge bonus to AC against that enemy.</summary>
    public static int DodgeAgainst(World w, Creature c, GameObject? versus) =>
        versus != null && Has(w, c, FeatDodgeFoe) ? Against(w, c, versus) : 0;

    /// <summary>Resist Favored Enemy: the favored enemy bonus on saves against that enemy's spells.</summary>
    public static int SaveAgainst(World w, Creature c, GameObject? caster) =>
        caster != null && Has(w, c, FeatResistFoe) ? Against(w, c, caster) : 0;

    public static int SneakDice(World w, Creature c) => Has(w, c, FeatSneak) ? 3 : 0;

    /// <summary>Hide in Plain Sight in natural surroundings (outdoors, above ground).</summary>
    public static bool HidesInPlainSight(World w, Creature c) =>
        c.Area is { IsNatural: true, IsInterior: false, IsUnderground: false } && Has(w, c, FeatHide) || OpenWinter.Game.Rules.ForkHideRule.HidesInPlainSight(w, c);   // request 609: a feat's own table row

    /// <summary>From level 5 the animal companion counts every Ultimate Ranger level.</summary>
    public static int CompanionLevels(World w, Creature c) => DervishRules.Level(w, c, FeatTrack) is >= 5 and var level ? level : 0;
}
