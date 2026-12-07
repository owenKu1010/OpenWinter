using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Moving both before and after one attack, in one full-round action (request 17). Spring Attack (PHB p.100): with a melee
/// weapon, moving out of the reach of the one attacked draws no attack of opportunity from it. Shot on the Run (PHB p.100):
/// with a missile weapon, the same move, shoot, move; leaving others' reach still draws attacks as usual. Altogether no
/// farther than the creature's speed. Whoever calls it (a feat's script, fork_maneuver) decides whether the creature may:
/// the engine only applies the rules above. Tabletop rules only (the classic rules give Spring Attack as a plain feat).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Creature local object: while it moves after a Spring Attack, the one it attacked, who makes no attack of opportunity on it.</summary>
    public const string SpringFromLocal = "OW_SPRING_FROM";
    public const int MoveAttackOldRules = 0, MoveAttackQueued = 1, MoveAttackNoTarget = -1, MoveAttackCannot = -2;

    /// <summary>
    /// Queues a move-attack-move for <paramref name="c"/>: first to <paramref name="before"/> (if given), then up to
    /// <paramref name="target"/> when the weapon is a melee one, one attack, then to <paramref name="after"/> (if given).
    /// 1 queued, 0 classic rules, -1 no target, -2 can't attack.
    /// </summary>
    public int MoveAttack(Creature c, Creature? target, Vector3? before, Vector3? after) => MoveAttack(c, target, before, after, false);

    public const int FlybyNotFlying = -3, FlybyNoFeat = -4;

    /// <summary>
    /// Flyby Attack (MM p.304, request 427): a flying creature with the feat takes its move, one attack at any point of it, and the rest of
    /// the move, over its fly speed. Unlike Spring Attack, leaving the foe's reach still draws its attack of opportunity.
    /// -3 not flying, -4 no Flyby Attack; otherwise as <see cref="MoveAttack(Creature, Creature?, Vector3?, Vector3?)"/>.
    /// </summary>
    public int FlybyAttack(Creature c, Creature? target, Vector3? before, Vector3? after)
    {
        if (!ForkClassRules.Pnp(_world)) return MoveAttackOldRules;
        if (!CreatureRules.IsFlying(c)) return FlybyNotFlying;
        if (!HasFlyby(c)) return FlybyNoFeat;
        return MoveAttack(c, target, before, after, true);
    }

    int MoveAttack(Creature c, Creature? target, Vector3? before, Vector3? after, bool flyby)
    {
        if (!ForkClassRules.Pnp(_world)) return MoveAttackOldRules;
        if (target == null || target == c || target.IsDead || target.Area != c.Area || c.Area == null) return MoveAttackNoTarget;
        if (!CanAttack(c)) return MoveAttackCannot;
        var act = new ForkMoveAttackAction { Target = target.Id, Before = before, After = after, Flyby = flyby };
        if (c.HasPlayer) ActionQueues.EnqueuePlayerTask(_world, c, act);
        else c.Actions.Insert(0, act);
        return MoveAttackQueued;
    }

    /// <summary>Whether <paramref name="c"/>'s weapon in hand is a missile weapon.</summary>
    public bool ShootsMissiles(Creature c) => Creature is { } r && r.Weapons(c).Main is { } w && r.Stats(w).Ranged;

    /// <summary>The one attack in the middle of a move-attack: the round's other attacks are used up.</summary>
    public AttackOutcome? MoveAttackStrike(Creature c, Creature target)
    {
        if (Creature is not { } r) return null;
        SpendRound(c);
        BeginHostility(c, target);
        return Resolve(Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice), 1f);
    }
}

/// <summary>The action <see cref="CombatSystem.MoveAttack"/> queues.</summary>
public sealed class ForkMoveAttackAction : GameAction
{
    public uint Target = GameObject.InvalidId;
    public Vector3? Before, After;
    /// <summary>A Flyby Attack: the fly speed is the limit and the foe attacked keeps its attack of opportunity.</summary>
    public bool Flyby;
    MoveAction? _move;
    int _phase;
    bool _started;
    float _moved, _limit;
    Vector3 _last;

    public override int ActionType => 3;     // ACTION_ATTACKOBJECT
    public override int TurnCost => TurnEconomy.FullRound;

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        var status = Run(world, owner, dt);
        if (status != ActionStatus.InProgress) End(world, owner);
        return status;
    }

    ActionStatus Run(World world, GameObject owner, float dt)
    {
        if (owner is not Creature c || !ForkClassRules.Pnp(world) || !CombatSystem.CanAttack(c)) return ActionStatus.Failed;
        var combat = world.System<CombatSystem>();
        var target = world.Get(Target) as Creature;
        if (!_started)
        {
            if (combat.ManeuverBusy(c)) return ActionStatus.InProgress;
            _started = true;
            _last = c.Position;
            int feet = CreatureRules.IsFlying(c) && ForkFlight.SpeedFeet(world, c) is > 0 and var wing ? wing : CreatureRules.LandSpeedFeet(world, c);
            _limit = feet * CreatureRules.FeetToMeters;
            if (c.HasPlayer) TurnEconomy.Note(world, c, TurnCost);
        }
        _moved += Vector2.Distance(new(c.Position.X, c.Position.Y), new(_last.X, _last.Y));
        _last = c.Position;
        bool spent = _moved >= _limit;
        switch (_phase)
        {
            case 0:     // to the starting point
                if (Before is { } b && !spent && Walk(world, c, b, dt) == ActionStatus.InProgress) return ActionStatus.InProgress;
                Stop(world, c);
                _phase = 1;
                goto case 1;
            case 1:     // up to the target (melee), then the attack
                if (target == null || target.IsDead || target.Area != c.Area) return ActionStatus.Failed;
                bool melee = !combat.ShootsMissiles(c);
                if (melee && !combat.ManeuverReaches(c, target))
                {
                    if (spent) { Stop(world, c); return ActionStatus.Failed; }
                    _move ??= new MoveAction { TargetObject = target.Id, TargetOrigin = true, Range = combat.MeleeDistance(c, target), Run = true };
                    if (_move.Step(world, c, dt) == ActionStatus.InProgress) return ActionStatus.InProgress;
                    _move = null;
                    if (!combat.ManeuverReaches(c, target)) return ActionStatus.Failed;
                }
                Stop(world, c);
                if (melee && !Flyby) c.Locals.Objects[CombatSystem.SpringFromLocal] = target.Id;
                combat.MoveAttackStrike(c, target);
                _phase = 2;
                return After == null ? ActionStatus.Done : ActionStatus.InProgress;
            default:    // away again
                if (After is not { } a || spent) { Stop(world, c); return ActionStatus.Done; }
                var s = Walk(world, c, a, dt);
                if (s == ActionStatus.InProgress) return s;
                _move = null;
                return ActionStatus.Done;
        }
    }

    ActionStatus Walk(World world, Creature c, Vector3 to, float dt)
    {
        _move ??= new MoveAction { Target = to, Range = 0.5f, Run = true };
        var s = _move.Step(world, c, dt);
        if (s != ActionStatus.InProgress) _move = null;
        return s;
    }

    void Stop(World world, Creature c)
    {
        if (_move == null) return;
        _move.Cancel(world, c);
        _move = null;
        Movement.Stop(c);
    }

    void End(World world, GameObject owner)
    {
        if (owner is Creature c) { Stop(world, c); c.Locals.Objects.Remove(CombatSystem.SpringFromLocal); }
    }

    public override void Cancel(World world, GameObject owner) => End(world, owner);
}
