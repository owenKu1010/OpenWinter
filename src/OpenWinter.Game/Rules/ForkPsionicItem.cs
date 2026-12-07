using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Whether an item is a psionic one and its manifester level (request 596 item 5, XPH Dispel Psionic: the check is DC 11 + the item's manifester level). The item's int
/// <see cref="Local"/> says it (an item made by the psionic crafting feats gets it); else fork_psiitem.2da (Resref, Level) for a blueprint that is one; 0 when it is not psionic.
/// </summary>
public static class ForkPsionicItem
{
    public const string Local = "OW_ITEM_PSIONIC", Table = "fork_psiitem";

    public static int Level(World w, GameObject? item)
    {
        if (item == null) return 0;
        if (item.Locals.Ints.GetValueOrDefault(Local) is > 0 and var own) return own;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (item.ResRef.Length > 0 && t.Get(r, "Resref").Equals(item.ResRef, StringComparison.OrdinalIgnoreCase)) return Math.Max(1, t.GetInt(r, "Level", 1));
        return 0;
    }

    /// <summary>ItemPsionicLevel (push the item; pops its manifester level, 0 when it is not a psionic item).</summary>
    [NwnxFunc("OpenWinter", "ItemPsionicLevel")]
    static void LevelCall(NwnxCall n) => n.Push(Level(n.World, n.PopObject()));
}
