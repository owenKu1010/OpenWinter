using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 719, 9: <see cref="ForkTurning.TurnOne"/> for scripts.</summary>
static class OpenWinterTurnOne
{
    [NwnxFunc("OpenWinter", "TurnOne")]
    static void TurnOne(NwnxCall n)
    {
        var turner = n.PopObject<Creature>();
        var target = n.PopObject<Creature>();
        int bonus = n.PopInt();
        n.Push(turner == null || target == null ? -1 : n.World.System<ForkTurning>().TurnOne(turner, target, bonus));
    }
}
