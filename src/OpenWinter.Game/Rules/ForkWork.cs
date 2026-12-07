using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 766 item 3: work that takes a long time (hacking a way through a wall of thorns), tabletop rules. It is an action in the
/// worker's queue, timed like a long casting (<see cref="ForkCastTimes"/>): any other order, a move, damage, a fight beginning or
/// the target going away breaks it off. Either way the script named is run on the worker, which reads the creature locals
/// <see cref="ResultLocal"/> (1 finished, 0 broken off), <see cref="TagLocal"/>, <see cref="TargetLocal"/> and
/// <see cref="SpentLocal"/> (seconds worked, so a script can keep part of it). Where long castings may be passed at once
/// (safe to rest, one player), so may this. Work under way is not saved.
/// </summary>
public sealed class ForkWork(string tag, float seconds, string script, uint target, bool mayHurry) : GameAction
{
    public const string ResultLocal = "OW_WORK_RESULT", TagLocal = "OW_WORK_TAG", TargetLocal = "OW_WORK_TARGET", SpentLocal = "OW_WORK_SPENT";
    public const int MayHurry = 1, HurryNow = 2;

    public string Tag { get; } = tag;
    public float Left { get; private set; } = seconds;
    readonly float _total = seconds;
    bool _started, _over, _fighting;
    double _last;
    int _health;
    Vector3 _at;

    public override int ActionType => 36;   // ACTION_WAIT

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        if (owner is not Creature c || _over) return ActionStatus.Done;
        if (!_started)
        {
            _started = true;
            _last = world.ActionGameTime;
            _health = c.CurrentHitPoints;
            _at = c.Position;
            _fighting = c.InCombat;
            world.Output?.FloatingText(c, "开始长时间的工作…", false);
            return ActionStatus.InProgress;
        }
        Left -= (float)Math.Max(0, world.ActionGameTime - _last);
        _last = world.ActionGameTime;
        bool broken = c.IsDead || c.CurrentHitPoints < _health || c.InCombat && !_fighting || Vector3.Distance(c.Position, _at) > 1.5f
            || target != GameObject.InvalidId && world.Get(target) is not { IsDestroyed: false };
        _health = c.CurrentHitPoints;
        _fighting = c.InCombat;
        if (broken) { Over(world, c, false); return ActionStatus.Failed; }
        if (Left > 1e-3f) return ActionStatus.InProgress;
        Over(world, c, true);
        return ActionStatus.Done;
    }

    public override void Cancel(World world, GameObject owner)
    {
        if (_started && !_over && owner is Creature c) Over(world, c, false);
    }

    void Over(World world, Creature c, bool finished)
    {
        _over = true;
        float spent = Math.Clamp(_total - Math.Max(0, Left), 0, _total);
        if (!finished) world.Output?.FloatingText(c, "工作被打断了。", false);
        // after the step: the queue is being changed while this is called
        world.After(0, () =>
        {
            if (c.IsDestroyed) return;
            c.Locals.Ints[ResultLocal] = finished ? 1 : 0;
            c.Locals.Strings[TagLocal] = Tag;
            c.Locals.Objects[TargetLocal] = target;
            c.Locals.Floats[SpentLocal] = spent;
            if (script.Length > 0) world.Scripts?.Run(script.ToLowerInvariant(), c.Id);
        });
    }

    /// <summary>The work a creature is in the middle of.</summary>
    public static ForkWork? Of(Creature c) => c.Actions.FirstOrDefault() as ForkWork;

    /// <summary>Queues the work; false under the classic rules or with no time to spend.</summary>
    public static bool Start(World w, Creature c, string tag, float seconds, string script, uint target = GameObject.InvalidId, int flags = 0)
    {
        if (!ForkClassRules.Pnp(w) || c.IsDead || !(seconds > 0)) return false;
        var work = new ForkWork(tag, seconds, script, target, (flags & (MayHurry | HurryNow)) != 0);
        c.Actions.Add(work);
        if ((flags & HurryNow) != 0 || (flags & MayHurry) != 0 && ForkCastTimes.Auto(w, c)) Hurry(w, c);
        return true;
    }

    /// <summary>Passes the rest of the work at once: the clock moves on and it is finished at its next step.</summary>
    public static bool Hurry(World w, Creature c, bool force = false)
    {
        if (Of(c) is not { } work || work._over) return false;
        if (!force && (!work._mayHurry || c.InCombat || !Spells.RestAction.CanRest(w, c, true, out _) || Players.FamiliarPossession.Players(w).Count() > 1)) return false;
        float left = work.Left;
        work.Left = 0.0005f;
        w.SkipTime(left);
        w.Clock.Advance(left);
        return true;
    }

    readonly bool _mayHurry = mayHurry;

    /// <summary>Work (push the worker, the tag, the seconds, the script, the target, the flags: 1 may be hurried, 2 hurry now if safe; pops 1 begun).</summary>
    [NwnxFunc("OpenWinter", "Work")]
    static void StartCall(NwnxCall n)
    {
        int flags = n.PopInt();
        var target = n.PopObject<GameObject>();
        string script = n.PopString();
        float seconds = n.PopFloat();
        string tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Start(n.World, c, tag, seconds, script, target?.Id ?? GameObject.InvalidId, flags) ? 1 : 0);
    }

    /// <summary>WorkLeft (push the worker, 1 to hurry it; pops the seconds still to work, -1 none under way).</summary>
    [NwnxFunc("OpenWinter", "WorkLeft")]
    static void LeftCall(NwnxCall n)
    {
        int hurry = n.PopInt();
        var c = n.PopObject<Creature>();
        if (c == null || Of(c) is not { } work) { n.Push(-1); return; }
        if (hurry != 0) Hurry(n.World, c);
        n.Push((int)Math.Ceiling(Math.Max(0, work.Left)));
    }
}
