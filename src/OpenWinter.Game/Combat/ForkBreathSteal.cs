using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 617 (Dragon Magic p.? "Breathstealer", a rogue's alternative feature): a sneak attack on a dragon may give up sneak dice to put off its next breath weapon. Tabletop rules only.
/// The attacker's int local <see cref="Local"/> is how many sneak dice it gives up (two or more; an odd one over is not given up; 0, the default, none): the player's toggle or a script sets it
/// (the variant's marker is up to the data; the engine asks only for this number). When the blow is a sneak attack on a dragon (racial type dragon, an overlay or a dragon kin: the same ones fork_breath looks at) that is not immune to sneak attack (the hit would not be one
/// then; the book: a dragon immune to the extra damage of a critical hit or sneak attack is immune to this), that many dice come off the damage and the dragon can't breathe for half as many rounds:
/// its float local <see cref="BlockedLocal"/> (game time) is raised to now plus that, never lowered (uses don't add up, the longest counts; a longer normal recovery stays: the breath check
/// asks both). The block is read by fork_breath's breath check (a refused breath, "still cooling") and is open to scripts of dragons that do their own breathing.
/// </summary>
public static class ForkBreathSteal
{
    public const string Local = "OW_BREATHSTEAL", BlockedLocal = "OW_BREATH_BLOCKED_UNTIL";
    const int RaceDragon = 11;
    const double RoundSeconds = 6;

    public static bool IsDragon(Creature c) =>
        c.Race == RaceDragon || ForkRaceOverlay.TraitRace(c) == RaceDragon || c.Locals.Ints.GetValueOrDefault(ForkDragons.KinLocal, -2) == RaceDragon;

    /// <summary>How many of the <paramref name="dice"/> the attacker gives up on this target (0: none).</summary>
    public static int Dice(World w, Creature attacker, GameObject target, int dice)
    {
        if (!ForkClassRules.Pnp(w) || target is not Creature victim || victim == attacker || !IsDragon(victim)) return 0;
        int give = Math.Min(attacker.Locals.Ints.GetValueOrDefault(Local), dice);
        return give >= 2 ? give - give % 2 : 0;
    }

    /// <summary>The blow landed having given up <paramref name="given"/> dice: the dragon's breath is put off.</summary>
    public static void Delay(World w, Creature dragon, int given)
    {
        if (given < 2) return;
        double until = w.Time + given / 2 * RoundSeconds;
        if (dragon.Locals.Floats.GetValueOrDefault(BlockedLocal) >= until) return;
        dragon.Locals.Floats[BlockedLocal] = (float)until;
        dragon.Locals.Touch(BlockedLocal);
    }

    public static bool Blocked(World w, Creature c) => c.Locals.Floats.GetValueOrDefault(BlockedLocal) > w.Time;

    /// <summary>BreathStealDice (push the creature, the dice to give up or -1 to ask; pops the number now set).</summary>
    [NwnxFunc("OpenWinter", "BreathStealDice")]
    static void Call(NwnxCall n)
    {
        int dice = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(0); return; }
        if (dice >= 0) { if (dice == 0) c.Locals.Ints.Remove(Local); else c.Locals.Ints[Local] = dice; c.Locals.Touch(Local); }
        n.Push(c.Locals.Ints.GetValueOrDefault(Local));
    }
}
