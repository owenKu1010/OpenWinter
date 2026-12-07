using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 720: <see cref="ForkSpellVessel.Make"/> for scripts.</summary>
static class OpenWinterSpellVessel
{
    [NwnxFunc("OpenWinter", "MakeSpellVessel")]
    static void Make(NwnxCall n)
    {
        var item = n.PopObject<Item>();
        var maker = n.PopObject<Creature>();
        int capacity = n.PopInt();
        if (item != null && maker != null) ForkSpellVessel.Make(n.World, item, maker, capacity);
        n.Push(item != null && maker != null ? 1 : 0);
    }
}
