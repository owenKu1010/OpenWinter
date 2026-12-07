using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the air does with a flier: how tightly it may turn (the SRD's Table: Maneuverability), the wind that blows it off its course
/// (<see cref="ForkWind"/>), and a friend aloft that catches it when it falls.
/// </summary>
public sealed partial class ForkFlight
{
    /// <summary>A friend that must not try to catch the creature that sets this (a creature's own int).</summary>
    public const string NoCatchLocal = "OW_NO_CATCH";
    const float MinStep = 0.05f, PushRate = 8f, MinFall = 10 * MetresPerFoot;
    const int StallTicks = 4, CatchDc = 15;

    // ------------------------------------------------------------------ turning
    /// <summary>
    /// The turn the SRD allows: degrees after covering this many feet (null: any). Perfect fliers turn as they please; good ones 90 degrees every
    /// 5 feet, average and poor 45 every 5, clumsy 45 every 10. The table's maximum for any one square never limits more than that.
    /// </summary>
    public static (float Degrees, float Feet)? TurnRate(int maneuver) => maneuver switch
    {
        Perfect => null,
        Good => (90f, 5f),
        Average => (45f, 5f),
        Poor => (45f, 5f),
        _ => (45f, 10f),
    };

    /// <summary>The most a flier may turn (radians) while it covers this much ground (m).</summary>
    public static float TurnAllowed(int maneuver, float metres) =>
        TurnRate(maneuver) is { } r ? r.Degrees * MathF.PI / 180f * metres / (r.Feet * MetresPerFoot) : MathF.Tau;

    static Vector2 Turn(Vector2 v, float radians)
    {
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    /// <summary>
    /// Holds a flier that has turned more than its maneuverability lets it to the sharpest turn it may make: the way it went this tick is turned
    /// back toward the way it was going, and the next tick the movement goes on from there, so it flies a curve. One that circles a goal it can't turn
    /// into for a whole turn is let pivot once; a dive is straight; a wall in the way leaves the movement as it was. Turning in place (the table's
    /// "Turn in place"): perfect fliers turn freely, good ones up to 90 degrees and average ones up to 45 at the cost of 5 feet of the round's flight;
    /// poor and clumsy fliers that don't hover can't at all and keep their heading while they stand. Good fliers may also fly backward (the table's
    /// "Reverse") for 5 feet of the round's flight; perfect ones turn as they please anyway.
    /// </summary>
    void LimitTurn(Creature c, Flight f, float flat)
    {
        int man = Maneuver(_world, c);
        if (Int(c, StateLocal) == Sinking || man == Perfect || _dives.ContainsKey(c.Id)) { f.HasHeading = false; f.Heading = default; return; }
        bool hovers = CanHover(_world, c);
        if (flat < MinStep)
        {
            // Only a flier that may turn on the spot forgets the way it was going while it stands.
            if (++f.Still >= (hovers ? 1 : StallTicks) && (hovers || man >= Average)) { f.HasHeading = false; f.Turned = 0; f.Reversing = false; }
            return;
        }
        f.Still = 0;
        var dir = new Vector2(c.Position.X - f.At.X, c.Position.Y - f.At.Y) / flat;
        if (!f.HasHeading && f.Heading != default) dir = Pivot(c, f, dir, flat, man);
        else if (f.HasHeading)
        {
            float angle = MathF.Atan2(f.Heading.X * dir.Y - f.Heading.Y * dir.X, Vector2.Dot(f.Heading, dir)), allowed = TurnAllowed(man, flat);
            if (man == Good && MathF.Abs(angle) > BackwardAngle)
            {
                // Flying backward: the facing stays, the cost is paid once.
                if (!f.Reversing) f.Moved = Math.Max(0, f.Moved - ReverseCost);
                f.Reversing = true;
                f.Turned = 0;
                return;
            }
            f.Reversing = false;
            if (MathF.Abs(angle) <= allowed) f.Turned = 0;
            else if (f.Turned >= MathF.Tau) f.Turned = 0;
            else
            {
                f.Turned += allowed;
                var held = Turn(f.Heading, MathF.Sign(angle) * allowed);
                if (Steer(c, f, held, flat, face: true)) dir = held;
            }
        }
        f.Heading = dir;
        f.HasHeading = true;
    }

    const float BackwardAngle = 2.6f, ReverseCost = 5 * MetresPerFoot;

    /// <summary>Moving off after standing still: a turn in place costs 5 feet of the round's flight, and good fliers make 90 degrees of it, average ones 45.</summary>
    Vector2 Pivot(Creature c, Flight f, Vector2 dir, float flat, int man)
    {
        float angle = MathF.Atan2(f.Heading.X * dir.Y - f.Heading.Y * dir.X, Vector2.Dot(f.Heading, dir)), most = (man >= Good ? 90f : 45f) * MathF.PI / 180f;
        if (MathF.Abs(angle) < 0.09f) return dir;
        f.Moved = Math.Max(0, f.Moved - ReverseCost);
        if (MathF.Abs(angle) <= most) return dir;
        var held = Turn(f.Heading, MathF.Sign(angle) * most);
        return Steer(c, f, held, flat, face: true) ? held : dir;
    }

    // ------------------------------------------------------------------ climbing and diving
    /// <summary>The steepest a flier may climb (tangent of the angle; SRD Table: Maneuverability): any for good and perfect, 60 degrees for average, 45 for poor and clumsy.</summary>
    public static float UpSlope(int maneuver) => maneuver >= Good ? float.PositiveInfinity : maneuver == Average ? MathF.Tan(MathF.PI / 3) : 1f;

    /// <summary>The steepest it may dive: any, except for poor and clumsy fliers, 45 degrees.</summary>
    public static float DownSlope(int maneuver) => maneuver <= Poor ? 1f : float.PositiveInfinity;

    /// <summary>Level flight (feet) an average, poor or clumsy flier needs between a descent and a climb: 5, 10 or 20.</summary>
    public static int LevelFeet(int maneuver) => maneuver switch { Average => 5, Poor => 10, Clumsy => 20, _ => 0 };

    /// <summary>
    /// Keeps the height the movement changed in this tick to the angle the flier may climb or dive at over the ground it covered, and makes it fly
    /// level for a while between a descent and a climb. A launch (the first metre off the ground) and coming down on purpose are free; good and
    /// perfect fliers are not held.
    /// </summary>
    void LimitClimb(Creature c, Flight f, float flat)
    {
        int man = Maneuver(_world, c);
        // Request 766: walking on air (PHB p.201): climbing at half speed, at most 45 degrees, whatever the maneuverability.
        if (Int(c, ClimbHalfLocal) != 0 && !f.Falling && c.FlightAltitude - f.Altitude > 0.001f && f.Altitude >= LaunchHeight)
        {
            var dir = new Vector2(c.Position.X - f.At.X, c.Position.Y - f.At.Y);
            if (flat > 0.001f && dir.LengthSquared() > 1e-6f) Steer(c, f, Vector2.Normalize(dir), flat / 2, face: false);
            c.FlightAltitude = Math.Min(c.FlightAltitude, f.Altitude + flat / 2);
            return;
        }
        if (man >= Good || Int(c, StateLocal) == Sinking || f.Falling) return;
        float d = c.FlightAltitude - f.Altitude;
        if (MathF.Abs(d) < 0.001f) { f.Need = Math.Max(0, f.Need - flat); return; }
        if (d > 0)
        {
            if (f.Altitude < LaunchHeight) return;
            // Held level: the ground it covers while it wants to climb counts toward the level flight it owes.
            float allowed = f.Need <= 0 ? flat * UpSlope(man) : 0;
            f.Need = Math.Max(0, f.Need - flat);
            if (d > allowed) c.FlightAltitude = f.Altitude + allowed;
            return;
        }
        f.Need = LevelFeet(man) * MetresPerFoot;
        float steep = flat * DownSlope(man);
        if (-d > steep) c.FlightAltitude = f.Altitude - steep;
    }

    const float LaunchHeight = 1f;
    /// <summary>Request 766: 1 on a creature that climbs the air at half speed and at most 45 degrees (air walk).</summary>
    public const string ClimbHalfLocal = "OW_CLIMB_HALF";

    /// <summary>Puts the creature <paramref name="length"/> metres from where it was at the last tick, the way of <paramref name="dir"/>; false where it can't go.</summary>
    bool Steer(Creature c, Flight f, Vector2 dir, float length, bool face)
    {
        if (!ForkWind.Shift(_world, c, f.At, dir, length)) return false;
        if (face) c.Facing = MathF.Atan2(dir.Y, dir.X);
        return true;
    }

    // ------------------------------------------------------------------ wind
    /// <summary>The wind's turn at the end of a round: a Fortitude save against it, or it is blown downwind.</summary>
    void Buffet(Creature c, Flight f)
    {
        if (c.Area is not { } area) return;
        int force = ForkWind.Force(ForkWind.Speed(_world, area, c.Position));
        if (ForkWind.Effect(force, c.Size, flying: true) == ForkWind.None) return;
        BlowAbout(c, _world.System<CombatSystem>().SavingThrow(c, NwRules.SaveFort, ForkWind.SaveDc(force), NwRules.SaveTypeAll, null) != 0);
    }

    /// <summary>
    /// The wind takes a flier: checked (back 1d6 x 5 feet), knocked down (1d6 x 10) or blown away (2d6 x 10, and 2d6 nonlethal damage), by its force
    /// and the flier's size (a size smaller than its own), unless it has <paramref name="saved"/>. It is carried off over the next seconds.
    /// </summary>
    public void BlowAbout(Creature c, bool saved)
    {
        if (c.Area is not { } area || !_flights.TryGetValue(c.Id, out var f)) return;
        int force = ForkWind.Force(ForkWind.Speed(_world, area, c.Position)), effect = ForkWind.Effect(force, c.Size, flying: true);
        if (effect == ForkWind.None || saved) return;
        int feet = effect switch { ForkWind.Checked => Dice.Roll(1, 6) * 5, ForkWind.KnockedDown => Dice.Roll(1, 6) * 10, _ => Dice.Roll(2, 6) * 10 };
        if (effect == ForkWind.BlownAway)
        {
            Nonlethal.Add(_world, c, Dice.Roll(2, 6));
            Say(c, "The wind tears at you and hurls you away!");
        }
        else Say(c, effect == ForkWind.KnockedDown ? "The wind batters you and blows you back!" : "The wind pushes you back!");
        f.Push += feet * MetresPerFoot;
        f.PushDir = ForkWind.Direction(_world, area, c.Position);
    }

    /// <summary>Carries the flier on downwind for this tick (it stops where the way is blocked).</summary>
    void Blow(Creature c, Flight f, float dt)
    {
        float step = Math.Min(f.Push, PushRate * dt);
        if (!Steer(c, f, f.PushDir, step, face: false)) { f.Push = 0; return; }
        f.Push -= step;
        f.At = c.Position;
    }

    // ------------------------------------------------------------------ catching
    /// <summary>
    /// A friend aloft within half a move of a creature that falls <paramref name="metres"/> (at least 10 feet) tries to catch it: a Reflex save, DC 15
    /// (20 when the faller is as big as the catcher; the catcher must be at least as big), carrying no more than a light load and with its wings free. A
    /// catch softens the fall to 1d6 nonlethal damage. The books have no rule for it (a house rule); a creature with OW_NO_CATCH is left out. True when the
    /// fall was caught. <paramref name="saved"/> stands in for the Reflex save.
    /// </summary>
    public bool Catch(Creature faller, float metres, bool? saved = null)
    {
        if (!_world.Pnp(PnpRule.Flight) || faller.Area is not { } area || metres < MinFall || faller.IsDead) return false;
        Creature? best = null;
        float nearest = float.MaxValue;
        foreach (var c in _world.AllObjects.OfType<Creature>())
        {
            if (c == faller || c.Area != area || Int(c, StateLocal) != Flying || IsOut(c) || IsBound(c) || c.LoadStage > 0 || Int(c, NoCatchLocal) != 0
                || c.Size < faller.Size || !_world.Factions.IsFriendOf(c, faller)) continue;
            if (_flights.TryGetValue(c.Id, out var other) && other.Falling) continue;
            float far = Vector2.Distance(new(c.Position.X, c.Position.Y), new(faller.Position.X, faller.Position.Y));
            if (far > SpeedFeet(_world, c) * MetresPerFoot / 2 || far >= nearest) continue;
            best = c;
            nearest = far;
        }
        if (best == null) return false;
        int dc = CatchDc + (best.Size == faller.Size ? 5 : 0);
        bool caught = saved ?? _world.System<CombatSystem>().SavingThrow(best, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, null) != 0;
        if (!caught)
        {
            Say(best, "You can't reach your falling friend in time.");
            return false;
        }
        Nonlethal.Add(_world, faller, Dice.Roll(1, 6));
        Say(best, "You catch your falling friend.");
        Say(faller, "A friend catches you as you fall.");
        return true;
    }
}
