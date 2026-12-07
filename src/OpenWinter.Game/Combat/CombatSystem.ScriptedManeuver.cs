using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The maneuvers as a script asks for them (OpenWinter.CombatManeuver), and the grapple's events for scripts:
/// OW_ON_GRAPPLE_BEGIN_BEFORE (a skip keeps a grapple that was won from beginning) and _AFTER, OW_ON_GRAPPLE_END
/// (REASON: escape, release, apart, dead), OW_ON_GRAPPLE_PIN, OW_ON_GRAPPLE_ESCAPE (PIN_ONLY 1 when only the pin ended).
/// All carry HOLDER and HELD and run on the holder; in the end of a grapple HOLDER is the one of the two that left it.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How a script's maneuver differs from the ordinary one.</summary>
    public sealed class ScriptedManeuver
    {
        public bool NoAoo, NoTouch, NoCounter, NotGrappled;
        /// <summary>The weapon a disarm takes falls to the ground, even for a bare-handed disarmer.</summary>
        public bool Drop;
        /// <summary>A disarm by a force: the bonus is its whole check, from any area, in either game.</summary>
        public bool Force, Seize;
        /// <summary>The bull rusher goes along with the one pushed (which is what pushes farther than 5 feet).</summary>
        public bool Follow;
        /// <summary>Added to the maneuver's own check.</summary>
        public int Bonus;
    }

    public const int ManeuverOldEngine = 0, ManeuverDone = 1, ManeuverFailed = 2,
        ManeuverUnknown = -1, ManeuverNoCreature = -2, ManeuverCannot = -3, ManeuverBadOption = -4;

    ScriptedManeuver? _scripted;

    /// <summary>The script's wishes for the maneuver now beginning; taken once, so that what it sets off goes the ordinary way.</summary>
    ScriptedManeuver? TakeScripted()
    {
        var how = _scripted;
        _scripted = null;
        return how;
    }

    /// <summary>
    /// A maneuver at a script's bidding, at once and whatever the creature's actions: "trip", "disarm", "bullrush",
    /// "overrun", "grapple", "sunder", "sundershield". Options, separated by semicolons: no-aoo, no-touch (hit means the
    /// same: the blow has landed), no-counter (lost, nothing is tried in return), follow (bull rush: goes along),
    /// not-grappled (grapple: holds with one limb at -20 and isn't grappled itself), drop (disarm: the weapon falls to
    /// the ground), force (disarm: <see cref="ForceDisarm"/>), seize (force, and the weapon goes into the taker's pack; 564-8). 0 when the old engine's ways are in
    /// use (classic rules, OW_PRC_MANEUVERS; for a grapple also fork_maneuver without a Grapple row), 1 done, 2 failed,
    /// negative when it couldn't be tried.
    /// </summary>
    public int Maneuver(string action, Creature? c, Creature? target, int bonus = 0, string options = "")
    {
        var how = new ScriptedManeuver { Bonus = bonus };
        foreach (string o in options.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (o.ToLowerInvariant())
            {
                case "no-aoo": how.NoAoo = true; break;
                case "no-touch": case "hit": how.NoTouch = true; break;
                case "no-counter": how.NoCounter = true; break;
                case "follow": how.Follow = true; break;
                case "not-grappled": how.NotGrappled = true; break;
                case "drop": how.Drop = true; break;
                case "force": how.Force = true; break;
                case "seize": how.Force = how.Seize = true; break;
                default: return ManeuverBadOption;
            }
        string name = action.ToLowerInvariant();
        if (name is not ("trip" or "disarm" or "bullrush" or "overrun" or "grapple" or "sunder" or "sundershield")) return ManeuverUnknown;
        if (how.Force && name != "disarm") return ManeuverBadOption;
        if (c == null || target == null) return ManeuverNoCreature;
        if (how.Force) return ForceDisarm(c, target, bonus, how.Seize);
        var asked = name switch
        {
            "trip" => ForkManeuvers.Kind.Trip, "disarm" => ForkManeuvers.Kind.Disarm, "bullrush" => ForkManeuvers.Kind.BullRush,
            "overrun" => ForkManeuvers.Kind.Overrun, "sunder" or "sundershield" => ForkManeuvers.Kind.SunderWeapon, _ => ForkManeuvers.Kind.None,
        };
        if (!ForkManeuvers.Replaces(_world, asked) || name == "grapple" && !GrappleReplaced) return ManeuverOldEngine;
        if (c == target || c.Area == null || c.Area != target.Area || HitPoints.IsDead(c) || HitPoints.IsDead(target) || !CanAttack(c)) return ManeuverCannot;
        switch (name)
        {
            case "disarm" when DisarmedItem(target) == null:
            case "sunder" when SunderedItem(target, shield: false) == null:
            case "sundershield" when SunderedItem(target, shield: true) == null:
            case "grapple" when GrappleRefusal(c, target, how.NotGrappled ? new GrabOptions { HoldOnly = true } : null) != null:
                return ManeuverCannot;
        }
        _scripted = how;
        try
        {
            return name switch
            {
                "trip" => Trip(c, target),
                "disarm" => DisarmAttempt(c, target),
                "bullrush" => BullRush(c, target, charging: false),
                "overrun" => Overrun(c, target),
                "grapple" => GrappleAttempt(c, target, 0, 1f, how.NotGrappled ? new GrabOptions { HoldOnly = true } : null),
                "sunder" => Sunder(c, target, shield: false),
                _ => Sunder(c, target, shield: true),
            } ? ManeuverDone : ManeuverFailed;
        }
        finally { _scripted = null; }
    }

    /// <summary>For scripts: 0 the old engine's grapple is in use, 1 in no grapple, 2 grappling, 3 holding someone pinned, 4 pinned.</summary>
    public int GrappleStateOf(Creature c) =>
        !GrappleReplaced && !InGrapple(c) ? 0 : !InGrapple(c) ? 1 : IsPinned(c) ? 4 : Pinning(c) != null ? 3 : 2;

    Nwnx.NwnxEvent? GrappleEvent(string name, Creature holder, Creature held) =>
        Nwnx.NwnxEvent.Begin(_world, name, holder)?.Add("HOLDER", holder).Add("HELD", held);
}
