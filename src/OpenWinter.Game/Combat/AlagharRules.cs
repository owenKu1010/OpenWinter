using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Alaghar, priest-warrior of Clangeddin Silverbeard (a prestige class restored from the old class pack; no rulebook has
/// it, so the numbers follow the pack's class description, and the classic rules its old scripts): Silverbeard and
/// Clangeddin's Strike. Clangeddin's Might and Rockburst are scripts. A feat's strength follows the levels of its class
/// (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class AlagharRules
{
    public const int FeatSilverbeard = 27828, FeatStrike = 27829;
    public const int Battleaxe = 2;

    /// <summary>Whether the creature holds a battleaxe in its main hand.</summary>
    public static bool HoldsAxe(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.RightHand)?.BaseItem == Battleaxe;

    /// <summary>Silverbeard: +1 natural armor at level 2, +2 at 5, +3 at 8, and one more every three levels after.</summary>
    public static int NaturalArmor(World w, Creature c) => (DervishRules.Level(w, c, FeatSilverbeard) + 1) / 3;

    static bool Striking(AttackContext a) => a.SpecialFeat == FeatStrike && !a.Ranged && a.Weapon?.BaseItem == Battleaxe;

    /// <summary>
    /// Clangeddin's Strike on a hit: triple damage. Tabletop rules: multipliers add as the rulebooks add them (a x3 critical
    /// makes it x5). Classic rules, as the old script: three times whatever the hit would deal, a critical one included.
    /// </summary>
    public static int Multiplier(AttackContext a, int mult) =>
        !Striking(a) ? mult : ForkMetaMagic.Classic(a.World) ? mult * 3 : mult + 2;

    /// <summary>Classic rules only, as the old script: the strike's attack roll gets the Strength modifier plus 1 once more.</summary>
    public static int StrikeAttack(AttackContext a) =>
        Striking(a) && ForkMetaMagic.Classic(a.World) ? CreatureRules.AbilityModifier(a.World, a.Attacker, NwRules.AbilityStr) + 1 : 0;

    /// <summary>Clangeddin's Strike ordered without a battleaxe in hand: the use comes back and nothing is queued.</summary>
    public static bool Refused(World w, Creature c, int feat)
    {
        if (feat != FeatStrike || HoldsAxe(c)) return false;
        CreatureRules.AdjustFeatUses(w, c, feat, 1);
        if (c.IsPC) w.Output?.SendMessage(c, "要手持战斧才能用克朗吉丁之击。");
        return true;
    }
}
