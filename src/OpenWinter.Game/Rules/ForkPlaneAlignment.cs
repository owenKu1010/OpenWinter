using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A plane's alignment trait on the checks of those who don't share it (DMG 3.5 p.149, "Alignment Traits"; tabletop rule
/// PlaneTraits). Mildly aligned: a creature of the opposed alignment takes -2 on Charisma-based checks. Strongly aligned: a
/// creature not of that alignment (neutral ones too) takes -2 on Charisma-, Intelligence- and Wisdom-based checks. The two
/// axes stack. Strongly neutral: -2 for each axis on which the creature isn't neutral; mildly neutral (the Material Plane):
/// nothing. Here on skill checks, by the skill's key ability, and on the ability checks that ask (<see cref="Penalty"/>).
/// </summary>
public static class ForkPlaneAlignment
{
    const int Mild = 1, Strong = 2, OpposedMild = 3, OpposedStrong = 4, NeutralMild = 5, NeutralStrong = 6;

    /// <summary>The penalty (0 or negative) where the creature stands on checks based on an ability.</summary>
    public static int Penalty(World w, Creature c, int ability)
    {
        if (ability is not (NwRules.AbilityCha or NwRules.AbilityInt or NwRules.AbilityWis) || c.Area is not { } area
            || !w.Pnp(PnpRule.PlaneAlignment)) return 0;
        int goodEvil = ForkPlaneSystem.TraitOf(w, area, ForkPlaneSystem.TraitGoodEvil) ?? 0;
        int lawChaos = ForkPlaneSystem.TraitOf(w, area, ForkPlaneSystem.TraitLawChaos) ?? 0;
        if (goodEvil == 0 && lawChaos == 0) return 0;
        int side(int value, int high, int low) => value >= 70 ? high : value <= 30 ? low : NwRules.AlignNeutral;
        return Axis(goodEvil, side(c.GoodEvil, NwRules.AlignGood, NwRules.AlignEvil), NwRules.AlignGood, NwRules.AlignEvil, ability)
            + Axis(lawChaos, side(c.LawfulChaotic, NwRules.AlignLawful, NwRules.AlignChaotic), NwRules.AlignLawful, NwRules.AlignChaotic, ability);
    }

    /// <summary>One axis: the plane's trait (1 first side mild … 6 neutral strong) against the creature's side of it.</summary>
    static int Axis(int trait, int own, int first, int second, int ability)
    {
        bool cha = ability == NwRules.AbilityCha;
        return trait switch
        {
            Mild => cha && own == second ? -2 : 0,
            OpposedMild => cha && own == first ? -2 : 0,
            Strong => own != first ? -2 : 0,
            OpposedStrong => own != second ? -2 : 0,
            NeutralStrong => own != NwRules.AlignNeutral ? -2 : 0,
            _ => 0,   // none, mildly neutral
        };
    }
}
