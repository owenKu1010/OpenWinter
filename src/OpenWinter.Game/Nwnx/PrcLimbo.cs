using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx;

/// <summary>
/// PRC8 keeps a store chest, tag HEARTOFCHAOS, in an area of its own (limbo001) that a module has to import. Its item
/// scripts move items into it to change them: in a module without it, prc_onaquire recolouring a beige cloak copies
/// the cloak back to its carrier, each copy is acquired again, and the copying never ends (the original does the same,
/// parity suite items_recopy). Fork: such a module gets the chest, in no area, so nobody sees it and PRC's script
/// has somewhere to work. Modules without PRC8, and modules that have the chest, are left alone.
/// </summary>
public static class PrcLimbo
{
    public const string Tag = "HEARTOFCHAOS", ItemScript = "prc_onaquire", Blueprint = "plc_chest2";

    /// <summary>Makes the chest when PRC8 is there and the chest isn't. Safe to call again (after loading a save).</summary>
    public static Placeable? Ensure(World w)
    {
        if (w.Loader == null || !w.Resources.Contains(ResKey.Of(ItemScript, ResType.Ncs))) return null;
        if (w.ByTag(Tag).Any(o => ReferenceEquals(w.Get(o.Id), o))) return null;
        if (w.Resources.ReadGff(Blueprint, ResType.Utp) is not { } blueprint) return null;
        var s = blueprint.DeepClone();
        s.SetString("Tag", Tag);
        s.SetByte("HasInventory", 1);
        s.SetByte("Plot", 1);
        var chest = w.Loader.CreatePlaceable(null, s, Vector3.Zero, 0);
        chest.ResRef = Blueprint;
        return chest;
    }
}
