using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 726: a race that casts as a class of so many levels (the yuan-ti anathema's kin and the like: Monster Manual
/// "casts spells as a 6th-level bard"). racialtypes.2da optional column <see cref="Column"/> = "class row:levels"; classic
/// rules only (the tabletop rules give it through the monster class, fork_monclass CastLevel). A creature without a level in
/// that class carries it at level 0 for its spellbook; levels taken in it add to the race's.
/// </summary>
public static class ForkRaceCast
{
    public const string Column = "ForkRaceCast";

    /// <summary>The class and levels the creature's race casts with; (-1, 0) none.</summary>
    public static (int Class, int Levels) Of(World w, Creature c)
    {
        if (ForkClassRules.Pnp(w)) return (-1, 0);
        var t = w.Resources.TwoDA("racialtypes");
        if (c.Race < 0 || c.Race >= t.RowCount || t.ColumnIndex(Column) < 0) return (-1, 0);
        var p = t.Get(c.Race, Column).Split(':', StringSplitOptions.TrimEntries);
        return p.Length == 2 && int.TryParse(p[0], out int cls) && int.TryParse(p[1], out int levels) && cls >= 0 && levels > 0
            ? (cls, levels) : (-1, 0);
    }

    public static int Levels(World w, Creature c, int cls) => Of(w, c) is var (of, levels) && of == cls ? levels : 0;

    /// <summary>Gives a creature that has class levels the (level 0) entry its race's casting needs.</summary>
    public static void Sync(World w, Creature c)
    {
        var (cls, _) = Of(w, c);
        if (cls < 0 || c.TotalLevel <= 0 || c.Classes.Any(k => k.Class == cls)) return;
        c.Classes.Add(new CreatureClass { Class = cls });
        w.MarkChanged(c);
    }

    /// <summary>The last class the creature has a level in (null none): a level 0 entry is none to lose.</summary>
    public static CreatureClass? LastLevelled(Creature c) => c.Classes.LastOrDefault(k => k.Level > 0);

    /// <summary>The classes the creature has levels in.</summary>
    public static int Count(Creature c) => c.Classes.Count(k => k.Level > 0);
}
