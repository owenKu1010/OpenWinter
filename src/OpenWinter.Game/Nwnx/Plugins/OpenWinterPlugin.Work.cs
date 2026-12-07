using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// WorkBegin (push the worker, the name, the seconds, the script, the thing worked on or OBJECT_INVALID, the reach in metres
    /// or 0, and 1 when the time may be passed at once; pops 1 started, 0 bad, 2 working already, 3 not now, 4 too far): request
    /// 766 item 3, see <see cref="ForkLongWork"/>.
    /// </summary>
    [NwnxFunc("OpenWinter", "WorkBegin")]
    static void WorkBegin(NwnxCall n)
    {
        bool skip = n.PopInt() != 0;
        float reach = n.PopFloat();
        var target = n.PopObject();
        string script = n.PopString();
        float seconds = n.PopFloat();
        string name = n.PopString();
        var worker = n.PopObject<Creature>();
        n.Push(worker == null ? ForkLongWork.Bad : ForkLongWork.Begin(n.World, worker, name, seconds, script, target?.Id ?? GameObject.InvalidId, reach, skip));
    }

    /// <summary>WorkLeft (push the worker; pops the seconds of work left, 0 without a job).</summary>
    [NwnxFunc("OpenWinter", "WorkLeft")]
    static void WorkLeft(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkLongWork.Left(c) : 0);

    /// <summary>WorkStop (push the worker; pops 1 when there was a job to give up).</summary>
    [NwnxFunc("OpenWinter", "WorkStop")]
    static void WorkStop(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkLongWork.Stop(n.World, c) ? 1 : 0);

    /// <summary>WorkSkip (push the worker and 1 to pass it whatever; pops 1 when the time was passed, 2 when refused).</summary>
    [NwnxFunc("OpenWinter", "WorkSkip")]
    static void WorkSkip(NwnxCall n)
    {
        bool force = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c && ForkLongWork.Skip(n.World, c, force) ? 1 : 2);
    }
}
