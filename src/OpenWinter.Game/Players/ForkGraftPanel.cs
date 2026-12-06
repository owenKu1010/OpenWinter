using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs to draw the graft panel (request 234; the rules are <see cref="ForkGraft"/>, request 106).
/// Nothing here changes a rule: every press goes through the same checks a script's call does.
/// <para>
/// The player's own grafts and the work under way are rows of the status channel (<see cref="ForkStatus"/>, group
/// "graft"): a row a graft worn ("graft/own/&lt;row&gt;", with the hours left when it is dropping off), the work
/// ("graft/job", a bar of the hours done) and its three buttons, which press status-act "graft-resume",
/// "graft-skip" and "graft-cancel".
/// </para>
/// <para>
/// The list of what the player's creature can make is asked for: "graft-offers" {bearer} is answered with a
/// "graft-offers" notify (docs/NOTIFY.md). "graft-begin" {bearer, graft} starts the making and "graft-remove"
/// {bearer, graft} the taking out; each is answered with "graft-result" {op, graft, code} (the codes of
/// <see cref="ForkGraft"/>). A script opens the panel on a body with "graft-panel" (<see cref="Open"/>).
/// </para>
/// </summary>
public sealed class ForkGraftPanel : IWorldSystem
{
    public const string Group = "graft", GroupName = "Grafts";
    public const string ResumeAct = "graft-resume", SkipAct = "graft-skip", CancelAct = "graft-cancel";
    /// <summary>How far the body whose grafts a player looks at may stand.</summary>
    public const float LookMetres = 10f;

    readonly World _world;
    bool _added;

    public ForkGraftPanel(World world) { _world = world; }

    public int Order => 101;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        var status = _world.System<ForkStatus>();
        status.Add(Rows);
        status.OnAction(ResumeAct, (pc, _, _) => Result(_world, pc, "resume", ForkGraft.Job(_world, pc)?.Graft ?? -1, ForkGraft.Resume(_world, pc)));
        status.OnAction(SkipAct, (pc, _, _) =>
        {
            int graft = ForkGraft.Job(_world, pc)?.Graft ?? -1;
            Result(_world, pc, "skip", graft, ForkGraft.Skip(_world, pc) ? ForkGraft.Ok : ForkGraft.NoSuch);
        });
        status.OnAction(CancelAct, (pc, _, _) =>
        {
            int graft = ForkGraft.Job(_world, pc)?.Graft ?? -1;
            Result(_world, pc, "cancel", graft, ForkGraft.Cancel(pc) ? ForkGraft.Ok : ForkGraft.NoSuch);
        });
    }

    static string Cell(World w, string table, int row, string column) =>
        w.Resources.TwoDA(table).Get(row, column).Trim() is { Length: > 0 } s and not "****" ? s : "";

    /// <summary>The text key of a graft: its Name cell, or its Label.</summary>
    public static string Name(World w, int graft) =>
        Cell(w, ForkGraft.Table, graft, "Name") is { Length: > 0 } name ? name : Cell(w, ForkGraft.Table, graft, "Label");

    static int HitPoints(World w, int graft) => Math.Max(0, w.Resources.TwoDA(ForkGraft.Table).GetInt(graft, "HP", 0));

    /// <summary>The status rows of a player's creature: the grafts it wears, then the work it has under way.</summary>
    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        var rows = new List<StatusRow>();
        var worn = ForkGraft.List(pc);
        if (worn.Count == 0 && !pc.Locals.Ints.ContainsKey(ForkGraft.JobLocal)) return rows;
        foreach (int graft in worn)
        {
            int left = ForkGraft.WitherLeft(w, pc, graft), hp = HitPoints(w, graft);
            rows.Add(new StatusRow
            {
                Id = $"graft/own/{graft}", Group = Group, GroupName = GroupName, Icon = "graft", Title = Name(w, graft),
                Severity = left > 0 ? StatusSeverity.Warning : StatusSeverity.Normal,
                Value = left > 0 ? "Drops off in {0} hours" : hp > 0 ? "{0} hit points given up" : "",
                ValueArgs = left > 0 ? [left.ToString()] : hp > 0 ? [hp.ToString()] : [],
                Arg = graft,
            });
        }
        int hours = ForkGraft.Work(w, pc);
        if (ForkGraft.Job(w, pc) is not { } job) return rows;
        bool working = ForkGraft.Working(pc);
        int all = job.Removal ? ForkGraft.RemovalHours : Math.Max(hours, job.Bearer is { } b ? ForkGraft.Cost(w, pc, b, job.Graft).Hours : hours);
        rows.Add(new StatusRow
        {
            Id = "graft/job", Group = Group, GroupName = GroupName, Kind = StatusKind.Bar, Icon = "graft", Title = Name(w, job.Graft),
            Value = job.Removal ? "Taking it out: {0} hours of work left" : "Making it: {0} hours of work left", ValueArgs = [hours.ToString()],
            Current = Math.Max(0, all - hours), Max = all, On = working, Arg = job.Graft,
            Objects = job.Bearer is { } body ? [body.Id] : [],
        });
        rows.Add(new StatusRow
        {
            Id = "graft/job/resume", Group = Group, Kind = StatusKind.Action, Title = "Sit down to the work", Act = ResumeAct,
            Disabled = working ? "Already at work" : "",
        });
        rows.Add(new StatusRow { Id = "graft/job/skip", Group = Group, Kind = StatusKind.Action, Title = "Pass the time", Act = SkipAct });
        rows.Add(new StatusRow
        {
            Id = "graft/job/cancel", Group = Group, Kind = StatusKind.Action, Severity = StatusSeverity.Danger, Title = "Give up the work", Act = CancelAct,
            Detail = ["What was paid is lost"],
        });
        return rows;
    }

    static void Result(World w, Creature pc, string op, int graft, int code)
    {
        w.Output?.Notify("graft-result", pc, new { op, graft, code }, pc);
        w.System<ForkStatus>().Soon(pc);
    }

    static Creature Body(Request r)
    {
        if (r.Obj<Creature>("bearer") is not { IsDestroyed: false } body || body == r.Player) return r.Player;
        var here = r.World.Whereabouts(r.Player).Area;
        return here != null && here == r.World.Whereabouts(body).Area && System.Numerics.Vector3.Distance(body.Position, r.Player.Position) <= LookMetres ? body : r.Player;
    }

    /// <summary>
    /// What the "graft-offers" notify carries: the body, what the maker has in its graft pool, the grafts it could
    /// make with what each costs and why not now (code 1: it can), and the grafts the body wears.
    /// </summary>
    public static object Offers(World w, Creature maker, Creature body)
    {
        var table = w.Resources.TwoDA(ForkGraft.Table);
        var offers = new List<object>();
        for (int graft = 0; graft < table.RowCount; graft++)
        {
            if (!ForkGraft.Valid(w, graft)) continue;
            int kind = ForkGraft.Kind(w, graft), spare = ForkGraft.Spare(w, maker, graft);
            if (spare <= 0 && (kind < 0 || ForkGraft.Knows(w, maker, kind) <= 0)) continue;
            var cost = ForkGraft.Cost(w, maker, body, graft);
            offers.Add(new
            {
                graft, label = Cell(w, ForkGraft.Table, graft, "Label"), name = Name(w, graft),
                kind = kind >= 0 ? Cell(w, ForkGraft.TypeTable, kind, "Label") : "", slot = Cell(w, ForkGraft.Table, graft, "Slot"),
                hp = HitPoints(w, graft), gold = cost.Gold, xp = cost.Xp, fromPool = cost.FromPool, hours = cost.Hours,
                code = ForkGraft.Refusal(w, maker, body, graft), missingSpell = ForkGraft.MissingSpell(w, maker, graft),
                spare, suits = ForkGraft.Suits(w, body, graft),
            });
        }
        var worn = ForkGraft.List(body).Select(graft => new
        {
            graft, label = Cell(w, ForkGraft.Table, graft, "Label"), name = Name(w, graft), slot = Cell(w, ForkGraft.Table, graft, "Slot"),
            kind = ForkGraft.Kind(w, graft) is >= 0 and var k ? Cell(w, ForkGraft.TypeTable, k, "Label") : "",
            hp = HitPoints(w, graft), witherLeft = ForkGraft.WitherLeft(w, body, graft),
        }).ToList();
        var job = ForkGraft.Job(w, maker);
        return new
        {
            bearer = body.Id, gold = maker.Gold, pool = ForkGraft.Pool(w, maker), fast = ForkGraft.Fast(w, maker),
            job = job?.Graft ?? -1, removal = job?.Removal ?? false, offers, worn,
        };
    }

    /// <summary>Has the player's client open the graft panel on that body (a grafter's conversation).</summary>
    public static void Open(World w, Creature pc, Creature body) =>
        w.Output?.Notify("graft-panel", pc, new { bearer = body.Id }, pc);

    /// <summary>The panel asks what the player's creature could make for a body: {bearer} (none: itself).</summary>
    [ClientRequest("graft-offers")]
    static void Ask(Request r) => r.World.Output?.Notify("graft-offers", r.Player, Offers(r.World, r.Player, Body(r)), r.Player);

    /// <summary>Starts making a graft for a body: {bearer, graft}.</summary>
    [ClientRequest("graft-begin")]
    static void Begin(Request r)
    {
        int graft = r.Int("graft", -1);
        Result(r.World, r.Player, "begin", graft, ForkGraft.Begin(r.World, r.Player, Body(r), graft));
    }

    /// <summary>Starts taking a graft out of a body: {bearer, graft}.</summary>
    [ClientRequest("graft-remove")]
    static void Remove(Request r)
    {
        int graft = r.Int("graft", -1);
        Result(r.World, r.Player, "remove", graft, ForkGraft.BeginRemoval(r.World, r.Player, Body(r), graft));
    }
}
