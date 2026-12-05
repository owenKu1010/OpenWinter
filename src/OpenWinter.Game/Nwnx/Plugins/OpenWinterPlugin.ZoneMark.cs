using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>What the zones around an object say about one integer variable (request 432 item 6).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>ZoneMark (push the object, then the zone variable's name; pops the sum of the highest positive and the lowest negative value of that variable among the zones the object stands in, 0 when none or not in one).</summary>
    [NwnxFunc("OpenWinter", "ZoneMark")]
    static void ZoneMark(NwnxCall n)
    {
        string name = n.PopString();
        var o = n.PopObject();
        int high = 0, low = 0;
        if (o?.Area is { } area) AreaZones.Mark(area, o.Position, name, ref high, ref low);
        n.Push(high + low);
    }
}
