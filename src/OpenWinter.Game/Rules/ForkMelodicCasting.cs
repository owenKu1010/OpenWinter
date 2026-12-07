using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// feat.2da <see cref="Column"/> 1 (a fork addition, request 777; Melodic Casting), tabletop rules only: the holder may make
/// a Perform check in place of a Concentration check for casting a spell or keeping one up. The better of the two is rolled.
/// </summary>
public static class ForkMelodicCasting
{
    public const string Column = "ForkPerformConcentration";
    const int SkillConcentration = 1, SkillPerform = 11;

    /// <summary>The skill a casting concentration check of the creature is rolled with.</summary>
    public static int Skill(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return SkillConcentration;
        var t = w.Resources.TwoDA("feat");
        int column = t.ColumnIndex(Column);
        if (column < 0 || !CreatureRules.AllFeats(w, c).Any(f => f < t.RowCount && t.Get(f, column) == "1")) return SkillConcentration;
        return CreatureRules.SkillRank(w, c, SkillPerform) > CreatureRules.SkillRank(w, c, SkillConcentration) ? SkillPerform : SkillConcentration;
    }

    public static bool Check(World w, Creature c, int dc) => CreatureRules.SkillCheck(w, c, Skill(w, c), dc);
}
