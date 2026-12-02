using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>What a script tells a player about their own character (request 38).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// StatusSet (push the creature, the row's id, the icon's code, the severity 0 to 2, the title, the value, the
    /// detail lines joined with "|", the seconds it lasts or 0 for until cleared; pops 1, or 2 not a creature or no id).
    /// </summary>
    [NwnxFunc("OpenWinter", "StatusSet")]
    static void StatusSet(NwnxCall n)
    {
        float seconds = n.PopFloat();
        string detail = n.PopString(), value = n.PopString(), title = n.PopString();
        int severity = n.PopInt();
        string icon = n.PopString(), id = n.PopString();
        if (n.PopObject<Creature>() is not { } c || id.Length == 0) { n.Push(2); return; }
        n.World.System<ForkStatus>().Tell(c, new StatusRow
        {
            Id = id, Icon = icon, Severity = (StatusSeverity)Math.Clamp(severity, 0, 2), Title = title, Value = value,
            Detail = detail.Length == 0 ? [] : detail.Split('|'),
            Kind = seconds > 0 ? StatusKind.Countdown : StatusKind.Text,
            Until = seconds > 0 ? n.World.GameTime + seconds : 0,
        });
        n.Push(1);
    }

    static string[] StatusParts(string joined) => joined.Length == 0 ? [] : joined.Split('|');

    /// <summary>
    /// StatusArgs (request 247; push the creature, the id of a row told with StatusSet, what fills {0}, {1}… of its
    /// title joined with "|", the same for its value; pops 1, 2 not a creature or no id, 3 no such row).
    /// </summary>
    [NwnxFunc("OpenWinter", "StatusArgs")]
    static void StatusArgs(NwnxCall n)
    {
        string value = n.PopString(), title = n.PopString(), id = n.PopString();
        if (n.PopObject<Creature>() is not { } c || id.Length == 0) { n.Push(2); return; }
        var status = n.World.System<ForkStatus>();
        if (status.Told(c, id) is not { } row) { n.Push(3); return; }
        status.Tell(c, row with { TitleArgs = StatusParts(title), ValueArgs = StatusParts(value) });
        n.Push(1);
    }

    /// <summary>
    /// StatusAim (request 247; push the creature, the id of a row told with StatusSet, the feat a press uses, its
    /// sub-feat, the number handed to its script, the object it is aimed at or invalid for none; pops 1, 2 not a
    /// creature or no id, 3 no such row). The row becomes a button.
    /// </summary>
    [NwnxFunc("OpenWinter", "StatusAim")]
    static void StatusAim(NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        int arg = n.PopInt(), sub = n.PopInt(), feat = n.PopInt();
        string id = n.PopString();
        if (n.PopObject<Creature>() is not { } c || id.Length == 0) { n.Push(2); return; }
        var status = n.World.System<ForkStatus>();
        if (status.Told(c, id) is not { } row) { n.Push(3); return; }
        status.Tell(c, row with { Kind = StatusKind.Action, Feat = feat, Sub = sub, Arg = arg, TargetId = target?.Id ?? 0, Target = target != null ? 1 : 0 });
        n.Push(1);
    }

    /// <summary>StatusClear (push the creature, the row's id or "" for every row scripts told; pops 1, or 2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "StatusClear")]
    static void StatusClear(NwnxCall n)
    {
        string id = n.PopString();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        n.World.System<ForkStatus>().Clear(c, id);
        n.Push(1);
    }
}
