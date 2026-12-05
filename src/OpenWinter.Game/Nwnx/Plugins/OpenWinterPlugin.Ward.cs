using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 432: the divination ward (<see cref="ForkDivinationWard"/>) and the stripping of an item's magic (<see cref="ForkItemMagic"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>DivinationWard (push the object, the seconds: more than 0 that long, below 0 for good, 0 off; pops 1 done, 0 no such object, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "DivinationWard")]
    static void DivinationWard(NwnxCall n)
    {
        int seconds = n.PopInt();
        var o = n.PopObject();
        if (o == null) { n.Push(0); return; }
        if (!ForkRaceGaps.Tabletop(n.World)) { n.Push(-5); return; }
        ForkDivinationWard.Set(n.World, o, seconds);
        n.Push(1);
    }

    /// <summary>DivinationWarded (push the object; pops 1 when it is warded against divination, itself or by the area it stands in, 0 when not).</summary>
    [NwnxFunc("OpenWinter", "DivinationWarded")]
    static void DivinationWarded(NwnxCall n)
    {
        var o = n.PopObject();
        n.Push(o != null && ForkDivinationWard.IsWarded(n.World, o) ? 1 : 0);
    }

    /// <summary>StripItemMagic (push the item; pops how many item properties were taken off, 0 for none or no item).</summary>
    [NwnxFunc("OpenWinter", "StripItemMagic")]
    static void StripItemMagic(NwnxCall n) => n.Push(n.PopObject<Item>() is { } item ? ForkItemMagic.Strip(n.World, item) : 0);

    /// <summary>IsArtifact (push the item; pops 1 for an artifact: item integer OW_ARTIFACT or the Artifact column of its baseitems.2da row).</summary>
    [NwnxFunc("OpenWinter", "IsArtifact")]
    static void IsArtifact(NwnxCall n) => n.Push(n.PopObject<Item>() is { } item && ForkItemMagic.IsArtifact(n.World, item) ? 1 : 0);

    /// <summary>InAntimagic (push the object; pops 1 when it stands in a place where magic fails; an item counts where it lies or its carrier stands).</summary>
    [NwnxFunc("OpenWinter", "InAntimagic")]
    static void InAntimagic(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } o && ForkItemMagic.InAntimagic(n.World, o) ? 1 : 0);
}
