using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game;

/// <summary>
/// Server-side creature locomotion over the area walkmesh. Measured on the original: creatures start at full
/// speed, walk straight at the creaturespeed.2da rate scaled by effects, face where they go, and brake evenly
/// over the last second to stop exactly on a destination point.
/// </summary>
public static class Movement
{
    const float TurnRate = 10f;
    internal const float MaxStep = 0.9f;

    const int EffectForceWalk = 90; // EFFECT_TYPE_FORCE_WALK

    /// <summary>
    /// The speed a creature moves at now (m/s): its creaturespeed.2da rate times the effects' factor
    /// (CreatureRules.MovementSpeedFactor), times swimming's and the race's own (CreatureRules.RaceSpeedFactor). Slowed creatures can't run (measured: a slowed runner moves at a
    /// quarter of its run speed); nor can EffectForceWalk or dazed ones, nor ones that asked to walk, nor (tabletop rules) fatigued ones.
    /// <para>Movement stages (ruleset MOVEMENT_STAGE_PENALTY_*): stealth mode costs one, detect mode one more (not with
    /// Keen Sense), a player's load one (encumbered) or two (overloaded), and they add up. Stage 0 runs, stage 1 walks
    /// and each further stage halves the walk, with no rounding: a player runs at 4, encumbered or in stealth walks at 2,
    /// overloaded or encumbered in stealth moves at 1, overloaded in stealth at 0.5 and overloaded in stealth and detect
    /// mode at 0.25 m/s, whether she asked to run or to walk, and effects scale that (hasted and overloaded: 1.5).
    /// Measured: visual scenes encumberdrive and encmodes.</para>
    /// </summary>
    public static float MaxSpeed(World world, Creature c, out bool walking, bool rooted = true)
    {
        float factor = Rules.CreatureRules.MovementSpeedFactor(world, c) * (Rules.CreatureRules.IsBurrowing(c)
            ? Rules.CreatureRules.BurrowSpeedFactor(world, c)
            : Rules.ForkFlight.SpeedFactor(world, c) ?? Rules.CreatureRules.SwimSpeedFactor(world, c) * Rules.CreatureRules.ClimbSpeedFactor(world, c) * Rules.CreatureRules.RaceSpeedFactor(world, c) * Combat.DervishRules.SpeedFactor(world, c) * Rules.ForkRun.SpeedFactor(world, c) * Rules.ForkPsionics.SpeedOfThoughtFactor(world, c));
        bool walk = c.WalkRequested || c.AlwaysWalk || Rules.CreatureRules.IsSlowed(c) || c.Effects.Any(e => e.Type is EffectForceWalk or Combat.CombatK.EffectDazed)
            || Rules.ForkRunGate.Walks(world, c);
        int stage = Math.Max(walk ? 1 : 0, Skills.SkillSystem.ModeStages(world, c) + (c.IsPC ? c.LoadStage : 0));
        walking = stage > 0;
        float speed = (stage == 0 ? c.RunRate : c.WalkRate * MathF.Pow(0.5f, stage - 1)) * factor;
        // A walking speed cap (NWNX_Creature_SetWalkRateCap) holds walking creatures to it whatever their speed effects.
        if (walking && c.Overrides?.WalkRateCap is float cap) speed = MathF.Min(speed, cap);
        // After a 5-foot step a fighter moves no further that round.
        if (rooted && (Combat.FiveFootStep.Rooted(world, c) || Combat.CombatSystem.GrappleRoots(world, c) || Rules.ForkVortex.Held(c))) return 0;
        return speed;
    }

    public static void Step(World world, Creature c, float dt)
    {
        if (c.Area == null) return;
        // Held by a gate (World.ActGates): it stays where it is and keeps its path.
        if (world.ActGates.Holds(c)) return;
        using var acting = world.Acting(c);
        if (Rules.CreatureRules.StepAltitude(c, dt, world)) world.MarkChanged(c);
        if (c.DriveInput != null)
        {
            if (!c.IsDead && c.Commandable && world.Time <= c.DriveExpires && c.Actions.Count == 0)
            {
                var from = c.Position;
                Driving.Step(world, c, dt);
                if (c.Position.X != from.X || c.Position.Y != from.Y) c.LastWalkAt = world.Time;
                return;
            }
            c.DriveInput = null;
            c.DriveReleased = false;
            c.DriveHeldTime = c.DriveStepRemaining = c.DriveTurnRemaining = 0;
            c.MoveDirection = Vector3.Zero;
        }
        // A block from the last step that no move action picked up is stale now.
        c.MoveBlockedBy = GameObject.InvalidId;
        float before = c.Speed;
        bool moved = false, walking = c.WalkRequested;
        if (c.MoveGoal is { } goal && c.MoveDirection != Vector3.Zero)
        {
            // Scripted movement: straight at the next path point, braking onto a final destination.
            var delta = new Vector2(goal.X - c.Position.X, goal.Y - c.Position.Y);
            float dist = delta.Length();
            float max = MaxSpeed(world, c, out walking);
            c.Speed = 0;
            if (dist > 1e-4f && max > 0 && c.RunRate > 0)
            {
                float length = c.MoveArrive ? BrakingStep(max, dist, dt) : MathF.Min(max * dt, dist);
                float speed = length / dt;
                c.Facing = c.MoveBackward ? MathF.Atan2(-delta.Y, -delta.X) : MathF.Atan2(delta.Y, delta.X);
                var step = delta / dist * length;
                if (ClosedDoorBlocking(world, c, step) is { } door)
                {
                    c.MoveBlockedBy = door.Id;
                    Stop(c);
                }
                else if (Rules.ForkWards.Barring(world, c, c.Position + new Vector3(step, 0)) is { } ward)
                {
                    // A ward it may not enter (Rules.ForkWards; PnP only): the move fails as blocked.
                    c.MoveBlockedBy = ward.Id;
                    Stop(c);
                }
                else if (Rules.ForkBelieved.Blocks(world, c, c.Position + new Vector3(step, 0))) Stop(c);   // request 735: danger it believes in
                else if (TryMove(world, c, step) is { } p)
                {
                    var to = length >= dist ? new Vector3(goal.X, goal.Y, p.Z) : p;
                    var blocking = PersonalSpace.Step(world, c, to);
                    if (blocking is { HasPlayer: true } && !c.HasPlayer)
                    {
                        // Nobody pushes a player, and the original's creatures went round one that came their way
                        // (summondoor): plan again round where she is now rather than give the move up.
                        c.MoveReplan = true;
                        c.Speed = 0;
                    }
                    else if (blocking is { } blocker)
                    {
                        // Walked into a busy creature: the move action fails (OnBlocked).
                        c.MoveBlockedBy = blocker.Id;
                        Stop(c);
                    }
                    else
                    {
                        c.Position = to;
                        c.Area.CreatureGrid.Update(c);
                        c.Speed = speed;
                        moved = true;
                    }
                }
            }
        }
        else
        {
            // Steered movement (a player's keys): full speed at once, turning toward the direction.
            var dir = new Vector2(c.MoveDirection.X, c.MoveDirection.Y);
            c.Speed = 0;
            if (dir.LengthSquared() > 0.0001f && c.RunRate > 0)
            {
                float speed = MaxSpeed(world, c, out walking);
                float wanted = MathF.Atan2(dir.Y, dir.X);
                c.Facing = LerpAngle(c.Facing, wanted, Math.Clamp(TurnRate * dt, 0, 1));
                var forward = new Vector2(MathF.Cos(c.Facing), MathF.Sin(c.Facing));
                var step = forward * speed * dt;
                var next = Unblocked(world, c, TryMove(world, c, step)) ?? Unblocked(world, c, TryMove(world, c, new Vector2(step.X, 0)))
                    ?? Unblocked(world, c, TryMove(world, c, new Vector2(0, step.Y)));
                // Blocked (a wall, the walkmesh edge, a busy creature): stand still rather than walk on the spot.
                if (next is { } p)
                {
                    c.Position = p;
                    c.Area.CreatureGrid.Update(c);
                    c.Speed = speed;
                    moved = true;
                }
            }
        }
        // An orientation lock (NWNX_Creature_SetLockOrientationToObject) keeps a moving creature facing its object.
        if (moved && c.Overrides?.LockOrientationTo is uint lockId && lockId != GameObject.InvalidId
            && world.Get(lockId) is { } locked && locked.Area == c.Area)
            c.Facing = MathF.Atan2(locked.Position.Y - c.Position.Y, locked.Position.X - c.Position.X);
        // Coming to a standing stop sets the standing stance: idle out of combat, combat-ready in it (Creature.IdleStance).
        // An incorporeal creature passes through walls but may not stop inside one (request 165).
        if (!moved && Combat.ForkIncorporeal.Settle(world, c)) world.MarkChanged(c);
        if (!moved && c.Mode != MovementMode.Stand) c.IdleStance = !c.InCombat;
        // Walking ends a held looping pose, as the client's animator ends it when a creature starts moving.
        if (moved && c.Held != null) c.Held = null;
        if (moved) c.LastWalkAt = world.Time;
        if (moved) Nwnx.NwnxMovement.Moved(world, c);
        if (moved) Rules.ForkRun.Moved(world, c, dt, walking);
        var mode = !moved ? MovementMode.Stand : c.MoveBackward ? MovementMode.Backward : walking ? MovementMode.Walk : MovementMode.Run;
        if (moved || before != c.Speed || mode != c.Mode)
        {
            c.Mode = mode;
            world.MarkChanged(c);
        }
    }

    static Door? ClosedDoorBlocking(World world, Creature c, Vector2 step)
    {
        if (!c.MovePassClosedDoors || step.LengthSquared() < 1e-12f) return null;
        if (Rules.ForkPlaneLayer.CrossesWalls(world, c)) return null;   // 接口 330: through doors
        bool squeezes = Rules.ForkSqueeze.Is(world, c);
        var wm = c.Area!.Walkmesh;
        // The authored slab already supplies the native stopping boundary. Test the
        // attempted center step, like other physical walkmesh collisions.
        var probe = c.Position + new Vector3(step, 0);
        int owner = wm.ClosedDoorBetween(c.Position, probe, MaxStep);
        if (owner == 0 || world.Get<Door>((uint)owner) is not { IsOpen: false } door) return null;
        if (squeezes && Rules.ForkSqueeze.Leaves(door)) return null;   // 564-10
        return wm.Trace(c.Position, probe, MaxStep, ignoreClosedDoors: true) >= 0.999f ? door : null;
    }

    /// <summary>
    /// Distance covered in dt toward a stop dist away, braking at max m/s² (from full speed to rest in one second)
    /// so that the speed is never more than sqrt(2 · max · remaining).
    /// </summary>
    public static float BrakingStep(float max, float dist, float dt)
    {
        float brakeFrom = max / 2; // the braking distance from full speed: max² / (2 · max)
        float t = dt;
        float d = dist;
        if (d > brakeFrom)
        {
            float cruise = (d - brakeFrom) / max;
            if (cruise >= t) return max * t;
            t -= cruise;
            d = brakeFrom;
        }
        float v = MathF.Sqrt(2 * max * d) - max * t;
        return v <= 0 ? dist : dist - v * v / (2 * max);
    }

    /// <summary>Stops scripted and steered movement.</summary>
    public static void Stop(Creature c)
    {
        c.DriveInput = null;
        c.DriveReleased = false;
        c.DriveHeldTime = c.DriveStepRemaining = c.DriveTurnRemaining = 0;
        c.MoveGoal = null;
        c.MoveArrive = false;
        c.MoveBackward = false;
        c.MovePassClosedDoors = false;
        c.MoveDirection = Vector3.Zero;
    }

    /// <summary>Moves a creature straight by <paramref name="step"/> at once, if the whole way is open ground (a 5-foot step).</summary>
    internal static bool StepTo(World world, Creature c, Vector2 step)
    {
        if (c.Area == null) return false;
        var ground = Rules.CreatureRules.GroundFor(world, c);
        float maxStep = Rules.CreatureRules.LedgeStep(world, c, MaxStep);
        var end = c.Position + new Vector3(step, 0);
        if (ground.ClosedDoorBetween(c.Position, end, maxStep) != 0 || ground.Trace(c.Position, end, maxStep) < 0.999f) return false;
        if (Unblocked(world, c, TryMove(world, c, step)) is not { } p) return false;
        c.Position = p;
        c.Area.CreatureGrid.Update(c);
        world.MarkChanged(c);
        return true;
    }

    /// <summary>677 G: shoves a creature in a straight line, up to <paramref name="distance"/> metres, and answers how far it went.
    /// When it stops short, <paramref name="blocker"/> is the door, wall or other placeable, or creature in the way (null: the ground itself).</summary>
    public static float Push(World world, Creature c, Vector2 direction, float distance, out GameObject? blocker)
    {
        blocker = null;
        if (c.Area == null || distance <= 0 || direction.LengthSquared() < 1e-6f) return 0;
        var unit = Vector2.Normalize(direction);
        float moved = 0;
        while (distance - moved > 1e-3f)
        {
            float step = MathF.Min(0.25f, distance - moved);
            if (Standing(world, c, unit * step) is { } other) { blocker = other; break; }
            if (!StepTo(world, c, unit * step)) { blocker = InTheWay(world, c, unit * step); break; }
            moved += step;
        }
        return moved;
    }

    // A shove stops at anyone standing in the way, friend or not (walking would move an idle one aside).
    static Creature? Standing(World world, Creature c, Vector2 step)
    {
        if (PersonalSpace.IsGhost(c)) return null;
        var at = new Vector2(c.Position.X, c.Position.Y);
        float own = PersonalSpace.CreatureSpace(world, c);
        return c.Area!.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead && !PersonalSpace.IsGhost(o) && MathF.Abs(o.Position.Z - c.Position.Z) < 2)
            .Select(o => (o, there: new Vector2(o.Position.X, o.Position.Y)))
            .Where(x => Vector2.Dot(x.there - at, step) > 0 && Vector2.Distance(at + step, x.there) < own + PersonalSpace.CreatureSpace(world, x.o))
            .OrderBy(x => Vector2.Distance(at, x.there)).Select(x => x.o).FirstOrDefault();
    }

    static GameObject? InTheWay(World world, Creature c, Vector2 step)
    {
        var area = c.Area!;
        var ground = Rules.CreatureRules.GroundFor(world, c);
        var end = c.Position + new Vector3(step, 0);
        int door = ground.ClosedDoorBetween(c.Position, end, Rules.CreatureRules.LedgeStep(world, c, MaxStep));
        if (door != 0) return world.Get((uint)door);
        if (TryMove(world, c, step) is not null) return null;
        var ahead = new Vector2(end.X, end.Y) + Vector2.Normalize(step);
        float Away(Placeable o)
        {
            var at = new Vector2(o.Position.X, o.Position.Y);
            if (WorldObjects.ForkWall.Of(o) is not { } s) return Vector2.Distance(ahead, at);
            float yaw = o.FacingDegrees * MathF.PI / 180;
            var along = new Vector2(MathF.Cos(yaw), MathF.Sin(yaw));
            return Vector2.Distance(ahead, at + along * Math.Clamp(Vector2.Dot(ahead - at, along), -s.Length / 2, s.Length / 2));
        }
        return area.Objects.OfType<Placeable>().Where(o => !o.IsDestroyed && ground.HasOwner((int)o.Id) && Away(o) <= 2f).MinBy(Away);
    }

    /// <summary>Whether <see cref="StepTo"/> would succeed, with no creature standing where it ends.</summary>
    internal static bool CanStepTo(World world, Creature c, Vector2 step)
    {
        if (c.Area == null) return false;
        var ground = Rules.CreatureRules.GroundFor(world, c);
        float maxStep = Rules.CreatureRules.IsFlying(c) ? Rules.CreatureRules.FlyStep : MaxStep;
        var end = c.Position + new Vector3(step, 0);
        return ground.ClosedDoorBetween(c.Position, end, maxStep) == 0 && ground.Trace(c.Position, end, maxStep) >= 0.999f
            && TryMove(world, c, step) is { } p && Rules.ForkWards.Barring(world, c, p) == null && !Rules.ForkBelieved.Blocks(world, c, p) && PersonalSpace.Free(world, c.Area, c, p.X, p.Y, p.Z);
    }

    /// <summary>The step, unless a creature is in the way (idle ones are pushed aside).</summary>
    static Vector3? Unblocked(World world, Creature c, Vector3? next) =>
        next is { } p && Rules.ForkWards.Barring(world, c, p) == null && !Rules.ForkBelieved.Blocks(world, c, p) && PersonalSpace.Step(world, c, p) == null ? p : null;

    static Vector3? TryMove(World world, Creature c, Vector2 step) =>
        Step(Rules.CreatureRules.GroundFor(world, c), c.Position, step, Rules.CreatureRules.LedgeStep(world, c, MaxStep));

    /// <summary>
    /// Where a step from <paramref name="from"/> lands on the ground, or null where the walkmesh doesn't let a creature
    /// go (a wall, a footprint, a drop). Paths are planned with <see cref="Areas.Walkmesh.Trace"/>, which agrees with
    /// this for every step size.
    /// </summary>
    public static Vector3? Step(Area area, Vector3 from, Vector2 step) => Step(area.Walkmesh, from, step);

    /// <summary>As above on a given view of the ground (<see cref="Areas.Walkmesh.Swimming"/> for swimmers).</summary>
    public static Vector3? Step(Walkmesh ground, Vector3 from, Vector2 step, float maxStep = MaxStep)
    {
        if (step.LengthSquared() < 1e-12f) return null;
        var target = from + new Vector3(step.X, step.Y, 0);
        var z = ground.GroundHeight(target.X, target.Y, from.Z, maxStep);
        if (z == null) return null;
        target.Z = z.Value;
        return target;
    }

    static float LerpAngle(float from, float to, float t)
    {
        float diff = (to - from) % (2 * MathF.PI);
        if (diff > MathF.PI) diff -= 2 * MathF.PI;
        if (diff < -MathF.PI) diff += 2 * MathF.PI;
        return from + diff * t;
    }
}
