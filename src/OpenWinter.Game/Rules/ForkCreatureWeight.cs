using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 596 item 6 (a creature's weight in pounds, for effects that carry or drag a living thing): the creature's local int OW_WEIGHT if set, else the ForkWeight column of
/// appearance.2da (pounds), else the PHB average of its size (Tiny 5, Small 40, Medium 150, Large 1000, Huge 8000). It counts what the creature wears and carries no more than its own body.
/// </summary>
public static class ForkCreatureWeight
{
    public const string Local = "OW_WEIGHT", Column = "ForkWeight";
    static readonly int[] BySize = [5, 5, 40, 150, 1000, 8000];

    public static int Pounds(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(Local) is > 0 and var own) return own;
        var t = w.Resources.TwoDA("appearance");
        if (Array.IndexOf(t.Columns, Column) >= 0 && int.TryParse(t.Get(c.AppearanceType, Column), out int listed) && listed > 0) return listed;
        return BySize[Math.Clamp(c.Size, 0, BySize.Length - 1)];
    }
}
