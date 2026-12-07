using OpenWinter.Net;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Running (a fork addition, tabletop rules; PHB p.144 and the Run feat): a mode the player turns on and off (the user,
/// 2026-12-02: on until pressed again, no key of its own). While it is on and the creature moves on land it runs at
/// four times its speed, three in heavy armour or under a heavy load, one more for each fork_feat_gift Run (the Run
/// feat: Run 1). NWN's ordinary movement is taken as a double move, so the run moves at half that multiple of it.
/// Running loses the Dexterity bonus to AC (not with a Run gift), and attacking or casting ends it. It lasts as many
/// rounds as the Constitution score; then each round a Constitution check DC 10, +1 for each earlier one (plus
/// fork_feat_gift RunCheck, Endurance 4), keeps it going, and a failure ends it and the creature must rest a minute
/// before running again. Standing still for a round starts the count again. Classic rules have no running mode.
/// </summary>
public static class ForkRun
{
    /// <summary>ACTION_MODE_RUN, a fork number past the original's modes.</summary>
    public const int Mode = 100;
    public const string SecondsLocal = "OW_RUN_SECS", ChecksLocal = "OW_RUN_CHECKS", LastLocal = "OW_RUN_LAST", RestLocal = "OW_RUN_REST";
    const float Round = 6f, RestSeconds = 60f;
    const int HeavyArmour = 6;

    public static Func<int> Dice = () => Random.Shared.Next(20) + 1;

    public static bool On(Creature c) => c.ActionModes.Contains(Mode);

    /// <summary>Running right now: the mode is on and it is moving at a run.</summary>
    public static bool Running(Creature c) => On(c) && c.Mode == MovementMode.Run;

    /// <summary>Why the creature can't start running, or null.</summary>
    public static string? Refusal(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w)) return "There is no running mode under classic rules.";
        if (c.Locals.Floats.GetValueOrDefault(RestLocal) > w.GameTime) return "You must rest before running again.";
        if (ForkFatigue.Felt(w, c) >= 2) return "You are too exhausted to run.";
        if (CreatureRules.OnFaceAtHalf(w, c)) return "You can't run on a wall or ceiling.";
        return null;
    }

    /// <summary>The run's multiple of the creature's speed: 4, 3 in heavy armour or under a heavy load, plus Run gifts.</summary>
    public static int Multiple(World w, Creature c) =>
        (CreatureRules.ArmourBaseAC(w, c) >= HeavyArmour || c.LoadStage >= 2 ? 3 : 4) + Math.Max(0, ForkFeatGifts.Run(w, c));

    /// <summary>The factor on land movement: 1 unless running.</summary>
    public static float SpeedFactor(World w, Creature c)
    {
        if (!On(c) || !ForkRaceGaps.Tabletop(w) || CreatureRules.IsSwimming(w, c) || CreatureRules.OnFaceAtHalf(w, c)) return 1f;
        return Multiple(w, c) / 2f * (30 + Math.Max(0, ForkBonuses.Extra(w, c, "RunSpeed"))) / 30f;   // request 630: Sapphire Sprint
    }

    /// <summary>Running costs the Dexterity bonus to AC, unless a Run gift keeps it.</summary>
    public static bool LosesDex(World w, Creature c) => Running(c) && ForkFeatGifts.Run(w, c) <= 0 && ForkBonuses.Extra(w, c, "RunKeepDex") <= 0;

    /// <summary>Turns running on or off; false when it can't start.</summary>
    public static bool Set(World w, Creature c, bool on)
    {
        if (on == On(c)) return true;
        if (on)
        {
            if (Refusal(w, c) is { } why) { w.Output?.SendMessage(c, why); return false; }
            c.ActionModes.Add(Mode);
        }
        else c.ActionModes.Remove(Mode);
        Forget(c);
        w.MarkChanged(c);
        Requests.AbilityRequests.NotifyMode(w, c, Mode, on);
        return true;
    }

    /// <summary>Ends a run (an attack or a cast does).</summary>
    public static void Stop(World w, Creature c)
    {
        if (On(c)) Set(w, c, false);
    }

    static void Forget(Creature c)
    {
        c.Locals.Floats.Remove(SecondsLocal);
        c.Locals.Floats.Remove(LastLocal);
        c.Locals.Ints.Remove(ChecksLocal);
    }

    /// <summary>Called after each step the creature moved: counts the run and asks for the Constitution checks.</summary>
    public static void Moved(World w, Creature c, float dt, bool walking)
    {
        if (!On(c) || walking) return;
        double now = w.GameTime;
        if (now - c.Locals.Floats.GetValueOrDefault(LastLocal, (float)now) > Round) Forget(c);    // stood still a round: a new run
        c.Locals.Floats[LastLocal] = (float)now;
        float before = c.Locals.Floats.GetValueOrDefault(SecondsLocal), after = before + dt;
        c.Locals.Floats[SecondsLocal] = after;
        int limit = Math.Max(1, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        // Each round past the Constitution score: one check.
        int roundsBefore = (int)(before / Round), roundsAfter = (int)(after / Round);
        for (int r = roundsBefore + 1; r <= roundsAfter; r++)
        {
            if (r <= limit) continue;
            int checks = c.Locals.Ints.GetValueOrDefault(ChecksLocal);
            c.Locals.Ints[ChecksLocal] = checks + 1;
            int roll = Dice() + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon) + ForkFeatGifts.RunCheck(w, c) + ForkBonuses.Extra(w, c, "RunCheck");
            if (roll >= 10 + checks) continue;
            Set(w, c, false);
            c.Locals.Floats[RestLocal] = (float)(now + RestSeconds);
            w.Output?.SendMessage(c, "You can run no further and must rest a minute.");
            return;
        }
    }
}
