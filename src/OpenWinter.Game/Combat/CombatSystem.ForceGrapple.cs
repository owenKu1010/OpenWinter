using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A grapple by a field of force (request 316; telekinesis): the one held is grappling in every way the tabletop grapple
/// knows, but only struggles free, against the modifier the hold was made with; distance and areas don't part the two,
/// and the one holding isn't in the grapple at all. Works under either rules, and is saved with the one held.
/// </summary>
public sealed partial class CombatSystem
{
    public const string ForceHolderLocal = "OW_FORCE_HOLDER", ForceBonusLocal = "OW_FORCE_BONUS", ForcePinLocal = "OW_FORCE_PIN";
    /// <summary>Request 748: 1 on one held by a hold that ends with its holder's concentration (ForceGrapple option "concentration").</summary>
    public const string ForceConcLocal = "OW_FORCE_CONC";

    bool ForceHolds(Creature holder, Creature held) => _grapples.TryGetValue(held.Id, out var g) && g.ForceBy == holder.Id;

    /// <summary>In a grapple with anything but a field of force.</summary>
    bool Wrestled(Creature c) => _grapples.TryGetValue(c.Id, out var g) && g.Partners.Keys.Any(id => id != g.ForceBy);

    /// <summary>What <paramref name="c"/>'s check against <paramref name="other"/> has to beat.</summary>
    int Against(Creature other, Creature c) => _grapples.TryGetValue(c.Id, out var g) && g.ForceBy == other.Id ? g.ForceBonus : GrappleBonus(other, resisting: true, foe: c);

    /// <summary>
    /// <paramref name="holder"/> takes hold of <paramref name="target"/> with a force whose grapple modifier is
    /// <paramref name="bonus"/>: opposed checks, no touch, nothing provoked. Options, separated by semicolons: sure (no
    /// check), pin (pins it, for a round as a grapple's pin; takes hold first if need be), check (only the opposed check
    /// against one it holds). Calling again on one it holds sets the new modifier. 1 done, 2 the check failed,
    /// -2 not creatures, -3 not possible, -4 no such option.
    /// </summary>
    public int ForceGrapple(Creature? holder, Creature? target, int bonus, string options = "")
    {
        bool sure = false, pin = false, only = false, kept = false;
        foreach (string o in options.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (o.ToLowerInvariant())
            {
                case "sure": sure = true; break;
                case "pin": pin = true; break;
                case "check": only = true; break;
                case "concentration": kept = true; break;
                default: return ManeuverBadOption;
            }
        if (holder == null || target == null) return ManeuverNoCreature;
        if (holder == target || target.Area == null || HitPoints.IsDead(holder) || HitPoints.IsDead(target) || ForkTimeStop.HeldFrom(target, holder) || ForkCannotTarget.Barred(target, holder)) return ManeuverCannot;
        bool held = ForceHolds(holder, target);
        if (!held && (only || GrapplingWith(target, holder)
            || _grapples.TryGetValue(target.Id, out var other) && other.ForceBy != GameObject.InvalidId
            || !InGrapple(target) && target.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) != 0)) return ManeuverCannot;
        BeginHostility(holder, target);
        if (!sure && (!held || pin || only))
        {
            bool won = WinsOpposed(bonus, GrappleBonus(target, resisting: true, foe: holder), out int mine, out int theirs, null, target, OpenWinter.Game.Rules.ForkOnceBonus.Attack);
            TellBoth(holder, target, won ? $"Grapple by force: succeeded ({mine} vs. {theirs})." : $"Grapple by force: failed ({mine} vs. {theirs}).");
            if (!won) return ManeuverFailed;
        }
        if (only) return ManeuverDone;
        if (!held)
        {
            if (GrappleRefused(holder, target)) return ManeuverFailed;
            var made = TakeHold(holder, target, bonus);
            GrappleBegan?.Invoke(holder, target);
            GrappleEvent("OW_ON_GRAPPLE_BEGIN", holder, target)?.After();
            if (!ForceHolds(holder, target)) return ManeuverDone;   // an event subscriber ended it at once
        }
        var g = _grapples[target.Id];
        g.ForceBonus = bonus;
        target.Locals.Ints[ForceBonusLocal] = bonus;
        if (kept) target.Locals.Ints[ForceConcLocal] = 1;
        else if (!held) target.Locals.Ints.Remove(ForceConcLocal);
        if (pin)
        {
            g.PinnedBy = holder.Id;
            g.PinUntil = _world.Time + RoundSeconds + 0.5;
            RememberForcePin(target, g);
            GrapplePinned?.Invoke(holder, target);
            GrappleEvent("OW_ON_GRAPPLE_PIN", holder, target)?.Fire();
        }
        return ManeuverDone;
    }

    /// <summary>Ends the hold by force on <paramref name="held"/> (<paramref name="holder"/>'s only, when named). False when there is none.</summary>
    public bool ForceRelease(Creature held, Creature? holder = null)
    {
        if (!_grapples.TryGetValue(held.Id, out var g) || g.ForceBy == GameObject.InvalidId || holder != null && g.ForceBy != holder.Id) return false;
        Unlink(g.ForceBy, held.Id, "release");
        return true;
    }

    /// <summary>Request 748: the holder's concentration ended: the holds bound to it let go.</summary>
    public void ReleaseConcentrationHolds(Creature holder)
    {
        foreach (var (id, g) in _grapples.ToList())
            if (g.ForceBy == holder.Id && _world.Get(id) is Creature held && held.Locals.Ints.GetValueOrDefault(ForceConcLocal) == 1)
            {
                held.Locals.Ints.Remove(ForceConcLocal);
                ForceRelease(held, holder);
            }
    }

    Grappler TakeHold(Creature holder, Creature target, int bonus)
    {
        if (!_grapples.TryGetValue(target.Id, out var g)) _grapples[target.Id] = g = new Grappler { LastAct = _world.Time };
        g.Partners[holder.Id] = false;
        g.ForceBy = holder.Id;
        g.ForceBonus = bonus;
        target.Locals.Objects[ForceHolderLocal] = holder.Id;
        target.Locals.Ints[ForceBonusLocal] = bonus;
        target.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        target.Locals.Ints[GrappleSystem.PrcMarkLocal] = 1;
        Movement.Stop(target);
        return g;
    }

    /// <summary>The seconds left of the force's pin, kept on the one held for the saved game.</summary>
    void RememberForcePin(Creature held, Grappler g)
    {
        if (g.PinnedBy == g.ForceBy && _world.Time < g.PinUntil) held.Locals.Floats[ForcePinLocal] = (float)(g.PinUntil - _world.Time);
        else held.Locals.Floats.Remove(ForcePinLocal);
    }

    static void ForgetForce(Creature c)
    {
        c.Locals.Objects.Remove(ForceHolderLocal);
        c.Locals.Ints.Remove(ForceBonusLocal);
        c.Locals.Floats.Remove(ForcePinLocal);
    }

    /// <summary>Takes up again the holds by force that a loaded game carries.</summary>
    public void RestoreForceGrapples()
    {
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.Locals.Objects.ContainsKey(ForceHolderLocal)).ToList())
        {
            if (c.Area == null || _grapples.TryGetValue(c.Id, out var had) && had.ForceBy != GameObject.InvalidId) continue;
            if (_world.Get(c.Locals.Objects[ForceHolderLocal]) is not Creature holder) continue;   // not there yet
            if (holder == c || HitPoints.IsDead(holder) || HitPoints.IsDead(c)) { ForgetForce(c); continue; }
            float pinned = c.Locals.Floats.GetValueOrDefault(ForcePinLocal);
            var g = TakeHold(holder, c, c.Locals.Ints.GetValueOrDefault(ForceBonusLocal));
            if (pinned <= 0) continue;
            g.PinnedBy = holder.Id;
            g.PinUntil = _world.Time + pinned;
        }
    }
}
