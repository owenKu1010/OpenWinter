using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A job a script gives a creature that takes a long while (request 766 item 3: a wall of thorns is hacked through a
/// foot every 10 minutes, PHB 3.5 p.300). It is an action in the worker's queue: another order, moving off, a fight,
/// death or the thing worked on going or getting out of reach breaks it off. The seconds are rules time, as a casting
/// time is. The asking script runs on the worker when the job ends either way, with <see cref="ResultLocal"/> (1 done,
/// 0 broken off), <see cref="LeftOverLocal"/> (seconds not worked, so a script may take it up again),
/// <see cref="NameLocal"/> and the object <see cref="TargetLocal"/>.
/// <para>
/// The time may be passed at once (<see cref="Skip"/>) under the rule for a long casting: no fight, a place one could
/// rest, one player in the game. The player has a bar and two buttons in the status channel. What is left is kept on
/// the worker, so a saved job goes on after a load.
/// </para>
/// </summary>
public sealed class ForkLongWork : IWorldSystem
{
    public const string JobName = "OW_WORKJOB_NAME", JobScript = "OW_WORKJOB_SCRIPT", JobLeft = "OW_WORKJOB_LEFT", JobAll = "OW_WORKJOB_ALL",
        JobTarget = "OW_WORKJOB_TARGET", JobReach = "OW_WORKJOB_REACH", JobSkip = "OW_WORKJOB_SKIP";
    public const string ResultLocal = "OW_WORK_RESULT", LeftOverLocal = "OW_WORK_LEFT", NameLocal = "OW_WORK_NAME", TargetLocal = "OW_WORK_TARGET";
    public const string Group = "work", SkipAct = "work-skip", StopAct = "work-stop";
    public const int Started = 1, Bad = 0, Busy = 2, CannotNow = 3, TooFar = 4;

    readonly World _world;
    bool _added;
    float _check;

    public ForkLongWork(World world) { _world = world; }

    public int Order => 101;

    static readonly ConditionalWeakTable<Creature, WorkAction> Working = new();

    public static bool Has(Creature c) => c.Locals.Ints.ContainsKey(JobLeft);

    /// <summary>The seconds of work left, 0 without a job.</summary>
    public static int Left(Creature c) => c.Locals.Ints.GetValueOrDefault(JobLeft);

    public static int Begin(World w, Creature c, string name, float seconds, string script, uint target, float reach, bool skip)
    {
        if (seconds <= 0) return Bad;
        if (Has(c)) return Busy;
        if (c.IsDead || c.InCombat || !ActionQueues.Accepts(c)) return CannotNow;
        if (target != GameObject.InvalidId && !InReach(w, c, target, reach)) return TooFar;
        int whole = (int)MathF.Ceiling(seconds);
        c.Locals.Strings[JobName] = name;
        c.Locals.Strings[JobScript] = script;
        c.Locals.Ints[JobLeft] = whole;
        c.Locals.Ints[JobAll] = whole;
        c.Locals.Ints[JobSkip] = skip ? 1 : 0;
        c.Locals.Floats[JobReach] = reach;
        if (target != GameObject.InvalidId) c.Locals.Objects[JobTarget] = target;
        Queue(c, whole);
        w.System<ForkStatus>().Soon(c);
        return Started;
    }

    static void Queue(Creature c, float left)
    {
        var action = new WorkAction { Left = left };
        Working.AddOrUpdate(c, action);
        c.Actions.Add(action);
    }

    static bool InReach(World w, Creature c, uint target, float reach)
    {
        if (w.Get(target) is not { IsDestroyed: false } t) return false;
        if (reach <= 0) return true;
        return w.Whereabouts(c).Area == w.Whereabouts(t).Area && System.Numerics.Vector3.Distance(c.Position, t.Position) <= reach;
    }

    /// <summary>Ends the job: the worker's locals are cleared and, a moment later, the script is told how it went.</summary>
    static void End(World w, Creature c, bool done)
    {
        if (!Has(c)) return;
        if (Working.TryGetValue(c, out var action)) { action.Ended = true; Working.Remove(c); }
        var l = c.Locals;
        string name = l.Strings.GetValueOrDefault(JobName) ?? "", script = l.Strings.GetValueOrDefault(JobScript) ?? "";
        int left = done ? 0 : Left(c);
        uint target = l.Objects.GetValueOrDefault(JobTarget, GameObject.InvalidId);
        l.Strings.Remove(JobName);
        l.Strings.Remove(JobScript);
        l.Ints.Remove(JobLeft);
        l.Ints.Remove(JobAll);
        l.Ints.Remove(JobSkip);
        l.Floats.Remove(JobReach);
        l.Objects.Remove(JobTarget);
        w.System<ForkStatus>().Soon(c);
        if (script.Length == 0) return;
        uint id = c.Id;
        // Not from inside the clearing of the queue: the script may well give the creature new orders.
        w.After(0, () =>
        {
            if (w.Get<Creature>(id) is not { IsDestroyed: false } worker) return;
            worker.Locals.Ints[ResultLocal] = done ? 1 : 0;
            worker.Locals.Ints[LeftOverLocal] = left;
            worker.Locals.Strings[NameLocal] = name;
            worker.Locals.Objects[TargetLocal] = target;
            w.Scripts?.Run(script, id);
        });
    }

    /// <summary>Gives the job up. False without one.</summary>
    public static bool Stop(World w, Creature c)
    {
        if (!Has(c)) return false;
        End(w, c, false);
        return true;
    }

    /// <summary>Why the rest of the job cannot be passed at once, or null when it can. force: a game master's word.</summary>
    public static string? SkipRefusal(World w, Creature c, bool force = false)
    {
        if (!Has(c)) return "No work is under way.";
        if (force) return null;
        if (c.Locals.Ints.GetValueOrDefault(JobSkip) == 0) return "That work cannot be hurried.";
        if (c.InCombat || !Spells.RestAction.CanRest(w, c, true, out _)) return "Not while enemies are near, or where you can't rest.";
        if (FamiliarPossession.Players(w).Count() > 1) return "Not with other players in the game.";
        return null;
    }

    /// <summary>The rest of the job is done at once and the module's clock moves on. False when refused.</summary>
    public static bool Skip(World w, Creature c, bool force = false)
    {
        if (SkipRefusal(w, c, force) != null) return false;
        double seconds = Left(c);
        w.SkipTime(seconds);
        w.Clock.Advance(seconds);
        End(w, c, true);
        return true;
    }

    public void Step(float dt)
    {
        if (!_added)
        {
            _added = true;
            var status = _world.System<ForkStatus>();
            status.Add(Rows);
            status.OnAction(SkipAct, (pc, _, _) =>
            {
                if (SkipRefusal(_world, pc) is { } why) _world.Output?.SendMessage(pc, why);
                else Skip(_world, pc);
            });
            status.OnAction(StopAct, (pc, _, _) => Stop(_world, pc));
        }
        if ((_check -= dt) > 0) return;
        _check = 1f;
        // A job with no action in this run came with a loaded game: it goes on.
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(c => Has(c) && !Working.TryGetValue(c, out _)).ToList())
            if (!c.IsDestroyed && ActionQueues.Accepts(c)) Queue(c, Left(c));
            else End(_world, c, false);
    }

    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        if (!Has(pc)) return [];
        int left = Left(pc), all = Math.Max(left, pc.Locals.Ints.GetValueOrDefault(JobAll));
        var rows = new List<StatusRow>
        {
            new()
            {
                Id = "work/job", Group = Group, GroupName = "Work under way", Kind = StatusKind.Bar, Title = pc.Locals.Strings.GetValueOrDefault(JobName) ?? "",
                Value = "{0} minutes of work left", ValueArgs = [((left + 59) / 60).ToString()], Current = all - left, Max = all, On = true,
            },
            new() { Id = "work/job/stop", Group = Group, Kind = StatusKind.Action, Severity = StatusSeverity.Danger, Title = "Give up the work", Act = StopAct },
        };
        if (pc.Locals.Ints.GetValueOrDefault(JobSkip) != 0)
            rows.Add(new() { Id = "work/job/skip", Group = Group, Kind = StatusKind.Action, Title = "Pass the time", Act = SkipAct });
        return rows;
    }

    /// <summary>The job in the worker's action queue: any other order takes it out and so breaks it off.</summary>
    public sealed class WorkAction : GameAction
    {
        internal bool Ended;
        internal float Left;
        float _check;

        public override ActionStatus Step(World world, GameObject owner, float dt)
        {
            if (Ended || owner is not Creature c || !Working.TryGetValue(c, out var mine) || mine != this) return ActionStatus.Done;
            if ((_check -= dt) <= 0)
            {
                _check = 1f;
                uint target = c.Locals.Objects.GetValueOrDefault(JobTarget, GameObject.InvalidId);
                if (c.InCombat || target != GameObject.InvalidId && !InReach(world, c, target, c.Locals.Floats.GetValueOrDefault(JobReach)))
                {
                    End(world, c, false);
                    return ActionStatus.Failed;
                }
            }
            Left -= dt;
            if (Left <= 0)
            {
                End(world, c, true);
                return ActionStatus.Done;
            }
            c.Locals.Ints[JobLeft] = (int)MathF.Ceiling(Left);
            return ActionStatus.InProgress;
        }

        public override void Cancel(World world, GameObject owner)
        {
            if (!Ended && owner is Creature c && Working.TryGetValue(c, out var mine) && mine == this) End(world, c, false);
        }
    }
}
