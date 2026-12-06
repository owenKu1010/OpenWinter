using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Where a fall came from (request 541).</summary>
public enum FallSource { Climb = 1, Flight = 2, Push = 3, Released = 4 }

/// <summary>
/// The one entry for a creature falling (request 541; PHB p.303: 1d6 for each 10 feet, at most 20d6; the die is gravity's,
/// <see cref="ForkGravity.FallDie"/>). <see cref="Fall"/> takes the height and where the fall came from: climbing (a lost hold),
/// flying (a flight that ended), a push (a knockback, a trap door, a ledge), a release (an effect lifted, a ceiling let go of,
/// a hoist dropped, a mount thrown). Before the damage, whoever wants to ease it is asked: feather fall (the tag
/// <see cref="ForkFlight.FeatherTag"/>), no gravity, the creature's own Slow Fall and the bonus FallReduce
/// (request 451), the percent taken off (<see cref="ForkGravity.FallReduceLocal"/>), and the handlers of <see cref="Absorb"/>
/// (the flight systems' catch, a water landing, anything of a script's own making). Returns the damage taken.
/// </summary>
public static class ForkFall
{
    public const int MaxDice = 20;

    /// <summary>Handlers asked before damage with the height in metres: one that returns true takes the fall (no damage).</summary>
    public static event Func<World, Creature, float, FallSource, bool>? Absorb;

    /// <summary>
    /// <paramref name="c"/> falls <paramref name="metres"/>. <paramref name="minDice"/> dice at least (the climber's one), unless its
    /// own reductions bring the fall under ten feet; <paramref name="wingsHold"/> leaves one die at most; <paramref name="roll"/>
    /// rolls dice (count, sides; tests replace it). Returns the damage dealt, 0 when none.
    /// </summary>
    public static int Fall(World w, Creature c, float metres, FallSource source, int minDice = 0, bool wingsHold = false, Func<int, int, int>? roll = null)
    {
        if (c.IsDead || metres < 0) return 0;
        if (ForkFlight.FeatherFalls(c)) return 0;
        int die = ForkGravity.FallDie(w, c);
        if (die <= 0) return 0;
        if (Absorb is { } handlers)
            foreach (var h in handlers.GetInvocationList().Cast<Func<World, Creature, float, FallSource, bool>>())
                if (h(w, c, metres, source)) return 0;
        int reduce = Combat.ForkRogueClassRules.SlowFallFeet(w, c);   // Slow Fall and the FallReduce bonus (request 451)
        float feet = Math.Max(0f, metres / CreatureRules.FeetToMeters - reduce);
        int dice = (int)(feet / 10f);
        if (reduce > 0 && dice < 1) return 0;
        dice = Math.Clamp(dice, minDice, MaxDice);
        if (wingsHold) dice = Math.Min(1, dice);
        if (dice <= 0) return 0;
        int damage = ForkGravity.FallHurt(c, roll != null ? roll(dice, die) : Sum(dice, die));
        if (damage <= 0) return 0;
        if (source != FallSource.Climb) w.Output?.SendMessage(c, "You fall to the ground.");
        ForkClimb.Falling = true;          // a fall's own damage is not a new reason to fall off a rock face
        try { HitPoints.Damage(w, c, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageBludgeoning] = damage }, 0, ignoreReductions: true); }
        finally { ForkClimb.Falling = false; }
        return damage;
    }

    static int Sum(int count, int die)
    {
        int sum = 0;
        for (int i = 0; i < count; i++) sum += Random.Shared.Next(1, die + 1);
        return sum;
    }

    /// <summary>Fall (push the creature, the height in metres, the source 1 climb 2 flight 3 push 4 release; pops the damage taken, 0 none or the classic rules, -1 no creature, -2 a bad source).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "Fall")]
    static void FallCall(Nwnx.NwnxCall n)
    {
        int source = n.PopInt();
        float metres = n.PopFloat();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : source is < 1 or > 4 ? -2 : !ForkClassRules.Pnp(n.World) ? 0 : Fall(n.World, c, metres, (FallSource)source));
    }
}
