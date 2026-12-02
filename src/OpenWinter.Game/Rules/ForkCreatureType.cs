using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A character whose creature type a class or a feat has changed (an elemental savant's tenth level makes it an
/// elemental). fork_creaturetype.2da: Feat, Class, MinLevel (who), Race (the racialtypes.2da row it now counts as:
/// 16 an elemental), Type (the type's name, one of CreatureRules.TypeNames; nothing: what the Race row stands for),
/// Classic (1: under classic rules too). Or the creature local OW_CREATURE_TYPE, a racialtypes.2da row (not 0).
/// What sees the new type: effects and item properties against a race, favoured enemies, the trainings against a
/// race, the creature type (spells for one type, humanoid or not) and the need to breathe. GetRacialType, what the
/// character may wear or learn, and everything its race gives stay with its own race.
/// </summary>
public static class ForkCreatureType
{
    public const string Table = "fork_creaturetype", Local = "OW_CREATURE_TYPE";

    static int Row(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return -1;
        bool tabletop = ForkRaceGaps.Tabletop(w);
        int found = -1;
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (feat < 0 && cls < 0) continue;
            if (!tabletop && t.GetInt(r, "Classic", 0) == 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            found = r;                                                      // the last one that fits
        }
        return found;
    }

    /// <summary>The racialtypes.2da row the creature counts as instead of its own, or -1 when its type is its race's.</summary>
    public static int Of(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(Local) is > 0 and var own) return own;
        return Row(w, c) is >= 0 and var r ? w.Resources.TwoDA(Table).GetInt(r, "Race", -1) : -1;
    }

    /// <summary>The name of the type it changed into, or "" when it didn't.</summary>
    public static string Name(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(Local) is > 0 and var own) return CreatureRules.TypeOfRow(own);
        if (Row(w, c) is not (>= 0 and var r)) return "";
        var t = w.Resources.TwoDA(Table);
        string name = t.Get(r, "Type");
        return name.Length > 0 ? name : t.GetInt(r, "Race", -1) is >= 0 and var race ? CreatureRules.TypeOfRow(race) : "";
    }
}
