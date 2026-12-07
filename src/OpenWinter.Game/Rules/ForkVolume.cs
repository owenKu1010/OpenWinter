using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// How big a thing is, in cubic feet (request 564 item 13; XPH Isolation's "2 cubic feet a level" cap). The object's int local <see cref="Local"/> says
/// it first; else fork_volume.2da (Type: Item, Placeable or Door; Row: the baseitems.2da row of an item or the appearance row of a placeable or door; Cuft)
/// by its kind; -1 when nothing says.
/// </summary>
public static class ForkVolume
{
    public const string Local = "OW_VOLUME_CUFT", Table = "fork_volume";

    public static int Of(World w, GameObject? o)
    {
        if (o == null) return -1;
        if (o.Locals.Ints.TryGetValue(Local, out int own) && own >= 0) return own;
        var (type, row) = o switch { Item i => ("Item", i.BaseItem), Placeable p => ("Placeable", p.Appearance), Door d => ("Door", d.Appearance), _ => ("", -1) };
        if (row < 0) return -1;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Type").Trim().Equals(type, StringComparison.OrdinalIgnoreCase) && t.GetInt(r, "Row", -1) == row && t.GetInt(r, "Cuft", -1) is >= 0 and var cuft) return cuft;
        return -1;
    }

    /// <summary>ObjectVolume (push the object; pops its volume in cubic feet, -1 when unknown).</summary>
    [NwnxFunc("OpenWinter", "ObjectVolume")]
    static void VolumeCall(NwnxCall n) => n.Push(Of(n.World, n.PopObject()));
}
