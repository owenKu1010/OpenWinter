using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 771: gaze attacks as the Monster Manual 3.5 glossary has them ("Gaze (Su)"), tabletop rules only. A gazer is a
/// creature with a script in <see cref="ScriptLocal"/>: everyone within its range who looks must save at the start of their own
/// turn, the script doing the save and what follows. One may avert one's eyes (half the rounds no save; the gazer has
/// concealment against one) or shut them (no save; one cannot see at all). The blind, those who cannot see the gazer and its
/// own kind are not touched; its allies count as averting their eyes. The gazer's own action to gaze at one creature is a
/// script's, which asks <see cref="MustSave"/>. A player is asked at the first gaze of a fight and can change the answer at
/// any time (request <c>gaze-guard</c>, the notify <c>gaze-state</c>).
/// </summary>
public static class ForkGaze
{
    public const string ScriptLocal = "OW_GAZE_SCRIPT", FeetLocal = "OW_GAZE_FEET", GuardLocal = "OW_GAZE_GUARD", TargetLocal = "OW_GAZE_TARGET";
    public const string Kind = "gaze-state";
    public const int Look = 0, Avert = 1, Shut = 2;
    public const int DefaultFeet = 30, AvertConcealment = 20;
    public const string Question = "A gaze attack: how will you look at your foe?";
    public static readonly string[] Choices =
        ["Look normally", "Avert your eyes (half the rounds no save; it has 20% concealment from you)", "Shut your eyes (no save; you fight as if blind)"];

    sealed class Watch
    {
        public bool Asked, Owed;
        public double Last = double.MinValue;
    }
    static readonly ConditionalWeakTable<Creature, Watch> Watching = new();

    public static bool IsGazer(Creature c) => c.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 };

    /// <summary>How the creature guards its eyes; always <see cref="Look"/> under the classic rules.</summary>
    public static int Guard(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(GuardLocal) is var g and > Look && ForkClassRules.Pnp(w) ? g : Look;

    public static void SetGuard(World w, Creature c, int mode)
    {
        mode = Math.Clamp(mode, Look, Shut);
        if (mode == Look) c.Locals.Ints.Remove(GuardLocal);
        else c.Locals.Ints[GuardLocal] = mode;
        c.Locals.Touch(GuardLocal);
        if (c.HasPlayer) Tell(w, c, Over(w, c).Count);
    }

    // within the range with nothing between, the gazer awake and not stone
    static bool InReach(World w, Creature gazer, Creature c)
    {
        if (gazer == c || !IsGazer(gazer) || gazer.Area == null || gazer.Area != c.Area || HitPoints.IsDead(gazer) || gazer.OutOfTime) return false;
        if (CombatVision.Has(gazer, CombatK.EffectSleep) || CombatVision.Has(gazer, CombatK.EffectPetrify)) return false;
        int feet = gazer.Locals.Ints.GetValueOrDefault(FeetLocal) is var f and > 0 ? f : DefaultFeet;
        return Vector3.Distance(gazer.Position, c.Position) <= feet * CreatureRules.FeetToMeters && LineOfSight.Between(w, gazer, c);
    }

    static List<Creature> Over(World w, Creature c) => c.Area?.Objects.OfType<Creature>().Where(g => InReach(w, g, c)).ToList() ?? [];

    /// <summary>Whether this gaze catches the creature now, rolling the averted eyes' half chance.</summary>
    public static bool MustSave(World w, Creature gazer, Creature c, Func<int, int>? dice = null)
    {
        if (!ForkClassRules.Pnp(w) || HitPoints.IsDead(c)) return false;
        int guard = Guard(w, c);
        if (guard == Shut || !InReach(w, gazer, c) || !CombatVision.CanSee(w, c, gazer)) return false;
        // its own kind is immune
        if (c.Locals.Strings.GetValueOrDefault(ScriptLocal) == gazer.Locals.Strings.GetValueOrDefault(ScriptLocal)) return false;
        if (guard == Avert || w.Factions.IsFriendOf(gazer, c)) return (dice ?? (n => Random.Shared.Next(n)))(2) == 0;
        return true;
    }

    /// <summary>A creature's own turn begins. <paramref name="driven"/>: called once a turn (turn-based), so the clock is not looked at.</summary>
    public static void TurnBegins(World w, Creature c, bool driven, Func<int, int>? dice = null)
    {
        if (!ForkClassRules.Pnp(w) || HitPoints.IsDead(c)) return;
        int count = Over(w, c).Count;
        if (count == 0)
        {
            // out of every gaze: a player's eyes open again and the next one asks afresh
            if (c.HasPlayer && Watching.TryGetValue(c, out _))
            {
                Watching.Remove(c);
                SetGuard(w, c, Look);
            }
            return;
        }
        var watch = Watching.GetOrCreateValue(c);
        // in real time an attack round and the standing round can both begin within the same six seconds
        if (!driven && w.Time - watch.Last < CombatSystem.RoundSeconds - 0.5) return;
        watch.Last = w.Time;
        if (c.HasPlayer)
        {
            Tell(w, c, count);
            if (!watch.Asked && !CombatVision.Has(c, CombatK.EffectBlindness))
            {
                watch.Asked = watch.Owed = true;
                void Answered(int mode)
                {
                    SetGuard(w, c, mode);
                    if (watch.Owed) Expose(w, c, watch, dice);
                }
                if (ForkPrompt.Choose(w, c, Question, Choices, Answered, () => Answered(Guard(w, c)))) return;
            }
        }
        Expose(w, c, watch, dice);
    }

    static void Expose(World w, Creature c, Watch watch, Func<int, int>? dice)
    {
        watch.Owed = false;
        foreach (var gazer in Over(w, c))
        {
            if (!MustSave(w, gazer, c, dice)) continue;
            gazer.Locals.Objects[TargetLocal] = c.Id;
            w.Scripts?.Run(gazer.Locals.Strings[ScriptLocal], gazer.Id);
        }
    }

    static void Tell(World w, Creature c, int count) => w.Output?.Notify(Kind, c, new { gazers = count, mode = Guard(w, c) }, c);

    /// <summary>{mode: 0 look, 1 avert, 2 shut}: the player's eyes.</summary>
    [ClientRequest("gaze-guard")]
    static void GuardRequest(Request r)
    {
        if (ForkClassRules.Pnp(r.World)) SetGuard(r.World, r.Player, r.Int("mode"));
    }

    /// <summary>GazeReaches (push the gazer, the target; pops 1 when the target must save against a gaze aimed at it now).</summary>
    [NwnxFunc("OpenWinter", "GazeReaches")]
    static void Reaches(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var gazer = n.PopObject<Creature>();
        n.Push(gazer != null && target != null && MustSave(n.World, gazer, target) ? 1 : 0);
    }
}
