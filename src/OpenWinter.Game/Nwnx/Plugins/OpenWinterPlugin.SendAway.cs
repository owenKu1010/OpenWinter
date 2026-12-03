using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>A creature sent away for a while and back when it is up (request 93, <see cref="ForkSendAwaySystem"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>SendAway (push the creature, the seconds; pops 1 sent, 2 not: dead, a DM, not a creature, no time).</summary>
    [NwnxFunc("OpenWinter", "SendAway")]
    static void SendAway(NwnxCall n)
    {
        float seconds = n.PopFloat();
        var o = n.PopObject<GameObject>();
        n.Push(o != null && n.World.SendAway(o, seconds) ? 1 : 2);
    }

    /// <summary>ComeBack (push the creature; pops 1 back now, 2 it wasn't away).</summary>
    [NwnxFunc("OpenWinter", "ComeBack")]
    static void ComeBack(NwnxCall n) => n.Push(n.World.System<ForkSendAwaySystem>().Return(n.PopObject<GameObject>()) ? 1 : 2);

    /// <summary>AwayLeft (push the creature; pops the seconds still away, 0 when it isn't).</summary>
    [NwnxFunc("OpenWinter", "AwayLeft")]
    static void AwayLeft(NwnxCall n) => n.Push(ForkSendAwaySystem.Left(n.PopObject<GameObject>()));
}
