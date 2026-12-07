using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The 5-foot step (a fork addition, Player's Handbook "5-foot step"): in a round without other movement, a creature may
/// move 5 feet without drawing attacks of opportunity, and then moves no further that round. It is carried out at once,
/// outside the action queue, so the attacks or the spell in progress go on. Capricious Step gives a second one.
/// A creature in combat counts as "moved this round" if it walked in the last six seconds; out of combat there are no
/// rounds to hold it to. Under <see cref="Skills.SkillSystem.ClassicRulesVariable"/> there is no general step, as in the
/// original: only Capricious Step moves its owner, once a round, and walking isn't restricted.
/// </summary>
public static class FiveFootStep
{
    /// <summary>feat.2da: the step action every creature with a class level has, and Capricious Step.</summary>
    public const int Feat = 27076, CapriciousStep = 27072;

    public const float Reach = 1.524f, Round = 6f;
    const float TooShort = 0.05f;

    /// <summary>Creature local: until when (whole seconds of world time) a step as a swift action is owed (a feat's two-weapon hit, fork_twoweapon SwiftStep).</summary>
    public const string SwiftLocal = "OW_SWIFT_STEP";

    /// <summary>Owes the creature a 5-foot step as a swift action for the rest of this round: it counts neither as the round's step nor as moving.</summary>
    public static void GrantSwift(World w, Creature c) { c.Locals.Ints[SwiftLocal] = (int)Math.Ceiling(w.Time + Round); c.Locals.Touch(SwiftLocal); }

    /// <summary>GrantSwiftStep (push the creature; request 563 item 4, haste of the mind: one more move this round that costs no attack of opportunity): <see cref="GrantSwift"/>. Pops 1, or 0 for no creature.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "GrantSwiftStep")]
    static void GrantSwiftCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        if (c != null) GrantSwift(n.World, c);
        n.Push(c != null ? 1 : 0);
    }

    static bool SwiftOwed(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(SwiftLocal) > w.Time;

    /// <summary>Whether the step holds the creature where it is for the rest of this round.</summary>
    public static bool Rooted(World w, Creature c) => c.InCombat && w.Time < c.StepRootUntil;

    /// <summary>Why the creature can't take a step now, or null when it can.</summary>
    public static string? Refusal(World w, Creature c)
    {
        bool pnp = w.Pnp(PnpRule.FiveFootStep), capricious = CreatureRules.HasFeat(w, c, CapriciousStep, ignoreUses: true);
        if (!pnp && !capricious) return "The classic rules have no 5-foot step.";
        if (c.IsDead || !c.Commandable || c.Area == null || Movement.MaxSpeed(w, c, out _, rooted: false) <= 0) return "You can't move.";
        if (pnp && w.System<CombatSystem>().Charged(c)) return "You can't take a 5-foot step in the round of a charge.";
        if (pnp && SwiftOwed(w, c)) return null;                                                // a swift-action step ignores the round's movement
        int taken = w.Time - c.StepRoundStart < Round ? c.StepsThisRound : 0;
        if (taken >= (pnp && capricious ? 2 : 1)) return "You have already taken your 5-foot step this round.";
        if (pnp && c.InCombat && w.Time - c.LastWalkAt < Round) return "You have already moved this round.";
        return null;
    }

    /// <summary>
    /// Steps toward <paramref name="to"/>, at most 5 feet. False, with the reason sent to a player, when the rules or the
    /// ground don't allow it.
    /// </summary>
    public static bool Take(World w, Creature c, Vector3 to)
    {
        var why = Refusal(w, c);
        if (why == null)
        {
            var delta = new Vector2(to.X - c.Position.X, to.Y - c.Position.Y);
            float length = delta.Length();
            var step = length < TooShort ? Vector2.Zero : delta / length * MathF.Min(length, Reach);
            if (ForkTerrain.Crosses(w, c, c.Position + new Vector3(step, 0))) why = "You can't take a 5-foot step into difficult terrain.";
            else if (length < TooShort || !Movement.StepTo(w, c, step)) why = "You can't step there.";
        }
        if (why != null)
        {
            if (c.HasPlayer) w.Output?.SendMessage(c, why);
            return false;
        }
        if (w.Pnp(PnpRule.FiveFootStep) && SwiftOwed(w, c)) { c.Locals.Ints.Remove(SwiftLocal); c.Locals.Touch(SwiftLocal); return true; }   // swift: not the round's step
        if (w.Time - c.StepRoundStart >= Round) { c.StepRoundStart = w.Time; c.StepsThisRound = 0; }
        c.StepsThisRound++;
        if (w.Pnp(PnpRule.FiveFootStep)) c.StepRootUntil = c.StepRoundStart + Round;
        return true;
    }
}
