using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Squeezing through small holes and cracks (request 564 item 10; XPH ectoplasmic form, tabletop rules). The areas keep no data about cracks,
/// so: a creature with the int <see cref="Mark"/> or an effect tagged <see cref="Mark"/> walks through closed doors, and through anything with
/// the local int <see cref="BarsLocal"/> (bars, a portcullis), and other creatures' space does not stop it. A door with <see cref="AirtightLocal"/>
/// still stops it, as do walls, force and everything else.
/// </summary>
public static class ForkSqueeze
{
    public const string Mark = "OW_SQUEEZE", AirtightLocal = "OW_AIRTIGHT", BarsLocal = "OW_BARS";

    public static bool Is(World w, Creature c) =>
        !w.ClassicRules && !c.IsDead && (c.Locals.Ints.GetValueOrDefault(Mark) != 0 || c.Effects.Any(e => e.Tag == Mark));

    /// <summary>Whether the thing leaves a crack to go through.</summary>
    public static bool Leaves(GameObject o) =>
        o.Locals.Ints.GetValueOrDefault(AirtightLocal) == 0 && (o is Door || o.Locals.Ints.GetValueOrDefault(BarsLocal) != 0);

    public static Areas.Walkmesh Ground(World w, Areas.Area area)
    {
        var wm = area.Walkmesh;
        wm.Cracked ??= owner => w.Get((uint)owner) is { } o && Leaves(o);
        return wm.Squeezing;
    }
}
