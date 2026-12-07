using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 671, Draconomicon table 3-21 (tabletop rules): fork_dragonla.2da (Race, Step, HD, LA, Star, Years), a race's rows in
/// Step order. A row is one step of a dragon's growth: its dragon Hit Dice and total level adjustment afterwards. A Star step
/// raises only the level adjustment: taking it uses up a level (experience, effective character level) and gives nothing
/// else. A race with rows here counts these in place of fork_dragon's LA column.
/// </summary>
public static partial class ForkDragons
{
    public const string LaTable = "fork_dragonla";
    /// <summary>Creature int: the Star steps the dragon has taken.</summary>
    public const string LaStepsLocal = "OW_DRAGON_LASTEPS";

    readonly record struct LaRow(int Hd, int La, bool Star);

    static LaRow[] LaRows(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w)) return [];
        var t = w.Resources.TwoDA(LaTable);
        int race = c.Locals.Ints.GetValueOrDefault(KinLocal, c.Race);
        return Enumerable.Range(0, t.RowCount).Where(i => t.GetInt(i, "Race", -1) == race).OrderBy(i => t.GetInt(i, "Step", 0))
            .Select(i => new LaRow(t.GetInt(i, "HD", 0), t.GetInt(i, "LA", 0), t.GetInt(i, "Star", 0) != 0)).ToArray();
    }

    /// <summary>The index of the step the dragon stands on.</summary>
    static int LaStep(LaRow[] rows, Creature c)
    {
        int dice = Math.Max(CreatureRules.ClassLevel(c, DragonClass), rows[0].Hd), taken = c.Locals.Ints.GetValueOrDefault(LaStepsLocal), stars = 0, at = 0;
        for (int i = 1; i < rows.Length; i++)
        {
            if (rows[i].Hd > dice) break;
            // A star step counts once taken, or when the dragon's Hit Dice have already gone past it.
            if (rows[i].Star && ++stars > taken && dice == rows[i].Hd) break;
            at = i;
        }
        return at;
    }

    /// <summary>The level adjustment of the dragon's present step (the last one's from there on), or null: no table for it.</summary>
    public static int? StepLA(World w, Creature c)
    {
        var rows = LaRows(w, c);
        return rows.Length == 0 ? null : rows[LaStep(rows, c)].La;
    }

    /// <summary>Whether the dragon's next Dragon level is a Star step: level adjustment only.</summary>
    public static bool NextIsStar(World w, Creature c)
    {
        var rows = LaRows(w, c);
        if (rows.Length == 0) return false;
        int next = LaStep(rows, c) + 1;
        return next < rows.Length && rows[next].Star && rows[next].Hd == CreatureRules.ClassLevel(c, DragonClass);
    }

    public static void TakeStarStep(World w, Creature c)
    {
        c.Locals.Ints[LaStepsLocal] = c.Locals.Ints.GetValueOrDefault(LaStepsLocal) + 1;
        c.Locals.Touch(LaStepsLocal);
        w.MarkChanged(c);
    }
}
