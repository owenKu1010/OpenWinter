using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 219: one-time bonuses that last a while (CPsi Soul of War: once during the power, +10 insight on a save and one
/// critical threat confirmed). Both rule sets. They are effects that show nothing, made by OW_EffectSaveOnce(bonus) and
/// OW_EffectConfirmOnce(); applied with a duration they go when it is up, and are dispelled, removed and saved like any
/// effect. Once used the effect is removed (so it is best applied on its own, not linked).
/// A save bonus is used only on a save that failed and that it turns into a success (a natural 1 isn't asked), as a
/// player would pick the save it matters on; of several, the smallest that is enough. The confirmation is used only on a
/// threat whose confirmation roll failed, against a target that can be critically hit.
/// <para>接口 293 (CPsi Second Chance, precognition): one reroll or one bonus that covers a chosen set of rolls
/// (<see cref="ForkOnceBonus.Attack"/>, <see cref="ForkOnceBonus.Save"/>, <see cref="ForkOnceBonus.Skill"/>,
/// <see cref="ForkOnceBonus.Check"/>, added together); whichever comes first spends it. The reroll goes to the first of
/// those rolls that fails; the bonus to the first that fails and that it turns into a success. Skill checks with take 20
/// don't ask. The engine's own ability checks do (<see cref="CheckPasses"/>), and the loser of an opposed trip, bull rush or
/// overrun check may reroll; a script that rolls its own asks (OW_TakeRerollOnce, OW_TakeBonusOnce).</para>
/// Kept in the effect's fourth string: <see cref="Mark"/>save|bonus, <see cref="Mark"/>confirm,
/// <see cref="Mark"/>reroll|0|kinds or <see cref="Mark"/>bonus|bonus|kinds.
/// </summary>
public static class ForkOnceEffect
{
    public const string Mark = "OW_ONCE_FX|";
    const string SaveKind = "save", ConfirmKind = "confirm", RerollKind = "reroll", BonusKind = "bonus";
    public const int AllKinds = ForkOnceBonus.Attack | ForkOnceBonus.Save | ForkOnceBonus.Skill | ForkOnceBonus.Check;

    static Effect Make(World w, string what)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + what;
        return e;
    }

    public static Effect SaveOnce(World w, int bonus) => Make(w, SaveKind + "|" + Math.Max(0, bonus).ToString(CultureInfo.InvariantCulture));
    public static Effect ConfirmOnce(World w) => Make(w, ConfirmKind);
    public static Effect RerollOnce(World w, int kinds) => Make(w, RerollKind + "|0|" + (kinds & AllKinds).ToString(CultureInfo.InvariantCulture));
    public static Effect BonusOnce(World w, int bonus, int kinds) => Make(w, BonusKind + "|" + Math.Max(0, bonus).ToString(CultureInfo.InvariantCulture)
        + "|" + (kinds & (AllKinds | Always | Difficulty | Damage | Declare)).ToString(CultureInfo.InvariantCulture));

    /// <summary>Request 706-2: kinds of a bonus: the save DC of the bearer's next spell or power, and its next damage roll (both used whatever comes of it).</summary>
    public const int Difficulty = 64, Damage = 128;

    /// <summary>The same bonus kept for use against one race only (RACIAL_TYPE_*; -1 any). Only DC and damage bonuses look at it.</summary>
    public static Effect BonusOnceVersus(World w, int bonus, int kinds, int race)
    {
        var e = BonusOnce(w, bonus, kinds);
        if (race >= 0) e.Strings[3] += "|" + race.ToString(CultureInfo.InvariantCulture);
        return e;
    }

    sealed class Spent { public double At; public int Kind, Spell, Bonus, Race; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameObject, Spent> Running = new();

    /// <summary>
    /// What a kept DC or damage bonus of <paramref name="by"/> adds against <paramref name="target"/> (0 none). It is spent once;
    /// the same moment's other targets of the same spell get it too (one roll, one area).
    /// </summary>
    public static int TakeAimed(World w, GameObject by, int kind, GameObject target, int spell)
    {
        bool Fits(int race) => race < 0 || target is Creature t && t.CountsAsRace(race);
        if (Running.TryGetValue(by, out var last) && last.At == w.GameTime && last.Kind == kind && last.Spell == spell) return Fits(last.Race) ? last.Bonus : 0;
        foreach (var x in Live(w, by).Where(x => x.Kind == BonusKind && (x.Covers & kind) != 0).OrderByDescending(x => x.Bonus).ToList())
        {
            var p = x.Effect.Strings[3].Split('|');
            int race = p.Length > 4 && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : -1;
            if (!Fits(race)) continue;
            w.System<EffectSystem>().Remove(by, x.Effect);
            Running.AddOrUpdate(by, new Spent { At = w.GameTime, Kind = kind, Spell = spell, Bonus = x.Bonus, Race = race });
            return x.Bonus;
        }
        return 0;
    }

    /// <summary>
    /// Request 642 item 2: added to a bonus's kinds, it is used on the first covered roll whatever its result. Without it (the default) the bonus waits for a roll it changes: one that fails and that it turns
    /// into a success (XPH precognition: the manifester decides after seeing the roll; the engine can't stop a roll to ask, so it decides as the player would).
    /// </summary>
    public const int Always = 32;

    /// <summary>
    /// Request 747 (guidance, PHB: chosen before the roll): added to a bonus's kinds, it is never used by itself. The bearer declares it
    /// (<see cref="DeclareBonus"/>, the status row's button) and then it goes to the next covered roll whatever its result.
    /// </summary>
    public const int Declare = 256;

    /// <summary>The declarable bonuses the creature holds: how many, the biggest, and whether any is declared.</summary>
    public static (int Count, int Best, bool Declared) Declarable(World w, GameObject c)
    {
        var held = Live(w, c).Where(x => x.Kind == BonusKind && (x.Covers & Declare) != 0).ToList();
        return held.Count == 0 ? (0, 0, false) : (held.Count, held.Max(x => x.Bonus), held.Any(x => (x.Covers & Always) != 0));
    }

    /// <summary>Declares (or takes back) the use of the biggest declarable bonus on the next roll; returns the bonus, 0 none held.</summary>
    public static int DeclareBonus(World w, GameObject c, bool on)
    {
        var held = Live(w, c).Where(x => x.Kind == BonusKind && (x.Covers & Declare) != 0).OrderByDescending(x => x.Bonus).ToList();
        if (held.Count == 0) return 0;
        foreach (var (effect, _, _, covers) in held)
        {
            bool mark = on && effect == held[0].Effect;
            var p = effect.Strings[3].Split('|');   // Mark ends in '|': name, kind, bonus, covers
            p[3] = (mark ? covers | Always : covers & ~Always).ToString(CultureInfo.InvariantCulture);
            effect.Strings[3] = string.Join('|', p);
        }
        return held[0].Bonus;
    }

    /// <summary>A roll of <paramref name="kind"/> about to be made: what a bonus kept to be used at once adds (the biggest; now spent), or 0.</summary>
    public static int TakeAlways(World w, GameObject c, int kind)
    {
        var best = Live(w, c).Where(x => x.Kind == BonusKind && (x.Covers & Always) != 0 && (x.Covers & kind) != 0).OrderByDescending(x => x.Bonus).FirstOrDefault();
        if (best.Effect == null) return 0;
        w.System<EffectSystem>().Remove(c, best.Effect);
        if (c is Creature { HasPlayer: true } pc) w.Output?.SendMessage(pc, $"Insight: +{best.Bonus} on this roll.");
        return best.Bonus;
    }

    /// <summary>接口 417 item 9 (foresight: one attack that would hit it is a miss instead): the attacks it covers, added together.</summary>
    public const int MissMelee = 1, MissRanged = 2, MissTouch = 4, MissAll = MissMelee | MissRanged | MissTouch;
    const string MissKind = "miss";

    /// <summary>An effect that turns the next attack against its bearer that would hit into a miss (once; <see cref="MissMelee"/> and the like say which attacks).</summary>
    public static Effect MissOnce(World w, int kinds) => Make(w, MissKind + "|0|" + ((kinds & MissAll) == 0 ? MissAll : kinds & MissAll).ToString(CultureInfo.InvariantCulture));

    /// <summary>An attack of <paramref name="kind"/> that would hit <paramref name="c"/>: whether a kept miss turns it aside (and is now spent).</summary>
    public static bool TakeMiss(World w, GameObject c, int kind)
    {
        var once = Live(w, c).FirstOrDefault(x => x.Kind == MissKind && (x.Covers & kind) != 0);
        if (once.Effect == null) return false;
        w.System<EffectSystem>().Remove(c, once.Effect);
        return true;
    }

    const string NextKind = "next";

    /// <summary>
    /// Request 624 (Complete Mage, Corrupting Blast and Strength of Will): the next saving throw takes <paramref name="bonus"/> (negative: a penalty), added before the die and spent win or lose.
    /// <paramref name="save"/> 0 any, else Fortitude, Reflex or Will; <paramref name="mindOnly"/>: only a save against a mind-affecting effect (fear included).
    /// </summary>
    public static Effect NextSave(World w, int bonus, int save = 0, bool mindOnly = false) =>
        Make(w, NextKind + "|" + bonus.ToString(CultureInfo.InvariantCulture) + "|" + (save + (mindOnly ? 16 : 0)).ToString(CultureInfo.InvariantCulture));

    /// <summary>What the kept next-save effects give this save; those that count are removed.</summary>
    public static int TakeNextSave(World w, GameObject c, int save, int saveType)
    {
        int total = 0;
        foreach (var (effect, kind, bonus, covers) in Live(w, c).ToList())
        {
            if (kind != NextKind || (covers & 15) != 0 && (covers & 15) != save) continue;
            if ((covers & 16) != 0 && saveType != NwRules.SaveTypeMind && saveType != EffectConstants.Of(w)["SAVING_THROW_TYPE_FEAR"]) continue;
            total += bonus;
            w.System<EffectSystem>().Remove(c, effect);
        }
        return total;
    }

    static IEnumerable<(Effect Effect, string Kind, int Bonus, int Covers)> Live(World w, GameObject c)
    {
        if (c.Effects.Count == 0) yield break;
        var k = EffectConstants.Of(w);
        double now = w.RuleTime;
        foreach (var e in c.Effects.ToList())
        {
            if (e.Strings.Length < 4 || e.Strings[3] is not { } s || !s.StartsWith(Mark, StringComparison.Ordinal)) continue;
            if (e.DurationType == k.Temporary && e.ExpiresAt > 0 && e.ExpiresAt <= now) continue;
            var p = s[Mark.Length..].Split('|');
            int bonus = p.Length > 1 && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int b) ? b : 0;
            int covers = p.Length > 2 && int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) ? m : 0;
            yield return (e, p[0], bonus, covers);
        }
    }

    /// <summary>A save that fell <paramref name="shortBy"/> short: the bonus that makes it (and is now spent), or 0.</summary>
    public static int TakeSave(World w, GameObject c, int shortBy)
    {
        if (shortBy <= 0) return 0;
        var best = Live(w, c).Where(x => x.Kind == SaveKind && x.Bonus >= shortBy).OrderBy(x => x.Bonus).FirstOrDefault();
        if (best.Effect == null) return 0;
        w.System<EffectSystem>().Remove(c, best.Effect);
        return best.Bonus;
    }

    /// <summary>A failed roll of <paramref name="kind"/>: whether a reroll covering it is there (and is now spent).</summary>
    public static bool TakeReroll(World w, GameObject c, int kind)
    {
        if (c is Creature unlucky && ForkLegendLoc.NoLuck(w, unlucky)) return false;   // request 730
        var once = Live(w, c).FirstOrDefault(x => x.Kind == RerollKind && (x.Covers & kind) != 0);
        if (once.Effect == null) return false;
        w.System<EffectSystem>().Remove(c, once.Effect);
        if (c is Creature { HasPlayer: true } pc) w.Output?.SendMessage(pc, "A second chance: roll again.");
        return true;
    }

    /// <summary>A roll of <paramref name="kind"/> that fell <paramref name="shortBy"/> short: the bonus covering it that
    /// makes it (and is now spent), the smallest that is enough, or 0.</summary>
    public static int TakeBonus(World w, GameObject c, int kind, int shortBy)
    {
        if (shortBy <= 0) return 0;
        var best = Live(w, c).Where(x => x.Kind == BonusKind && (x.Covers & (Always | Declare)) == 0 && (x.Covers & kind) != 0 && x.Bonus >= shortBy).OrderBy(x => x.Bonus).FirstOrDefault();
        if (best.Effect == null) return 0;
        w.System<EffectSystem>().Remove(c, best.Effect);
        if (c is Creature { HasPlayer: true } pc) w.Output?.SendMessage(pc, $"Insight: +{best.Bonus} on this roll.");
        return best.Bonus;
    }

    /// <summary>
    /// A d20 ability check against a DC that the engine throws (requests 563 item 12 and 564 item 7): the total reaches the DC, or a kept reroll
    /// (rolled with <paramref name="again"/>) or bonus covering checks makes it.
    /// </summary>
    public static bool CheckPasses(World w, Creature c, int die, int bonus, int dc, out int roll, Func<int>? again = null)
    {
        roll = die;
        bonus += TakeAlways(w, c, ForkOnceBonus.Check);   // request 642
        if (die + bonus >= dc) return true;
        if (TakeReroll(w, c, ForkOnceBonus.Check)) roll = again?.Invoke() ?? ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21);
        return roll + bonus >= dc || TakeBonus(w, c, ForkOnceBonus.Check, dc - roll - bonus) > 0;
    }

    /// <summary>A threat that wasn't confirmed: whether a confirmation kept for it confirms it (and is now spent).</summary>
    public static bool TakeConfirm(World w, GameObject c)
    {
        var once = Live(w, c).FirstOrDefault(x => x.Kind == ConfirmKind);
        if (once.Effect == null) return false;
        w.System<EffectSystem>().Remove(c, once.Effect);
        return true;
    }

    /// <summary>EffectSaveOnce (push the bonus; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectSaveOnce")]
    static void SaveCall(Nwnx.NwnxCall n)
    {
        int bonus = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, SaveOnce(n.World, bonus)));
        n.Push(1);
    }

    /// <summary>EffectRerollOnce (push the kinds; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectRerollOnce")]
    static void RerollCall(Nwnx.NwnxCall n)
    {
        int kinds = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, RerollOnce(n.World, kinds)));
        n.Push(1);
    }

    /// <summary>EffectBonusOnce (push the bonus, the kinds; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectBonusOnce")]
    static void BonusCall(Nwnx.NwnxCall n)
    {
        int kinds = n.PopInt(), bonus = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, BonusOnce(n.World, bonus, kinds)));
        n.Push(1);
    }

    /// <summary>EffectBonusOnceVersus (push the bonus, the kinds, the race; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectBonusOnceVersus")]
    static void BonusVersusCall(Nwnx.NwnxCall n)
    {
        int race = n.PopInt(), kinds = n.PopInt(), bonus = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, BonusOnceVersus(n.World, bonus, kinds, race)));
        n.Push(1);
    }

    /// <summary>DeclareBonusOnce (push the creature, 1 declare or 0 take back; pops the bonus, 0 none held). Request 747.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "DeclareBonusOnce")]
    static void DeclareCall(Nwnx.NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c ? DeclareBonus(n.World, c, on) : 0);
    }

    /// <summary>TakeRerollOnce (push the creature, the kind; pops OW_YES or OW_NO).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "TakeRerollOnce")]
    static void TakeRerollCall(Nwnx.NwnxCall n)
    {
        int kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && TakeReroll(n.World, c, kind) ? 1 : 0);
    }

    /// <summary>TakeBonusOnce (push the creature, the kind, how far short the roll fell; pops the bonus spent, or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "TakeBonusOnce")]
    static void TakeBonusCall(Nwnx.NwnxCall n)
    {
        int shortBy = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? TakeBonus(n.World, c, kind, shortBy) : 0);
    }

    /// <summary>EffectMissOnce (push the kinds: 1 melee, 2 ranged, 4 touch, added; 0 or none given = all; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectMissOnce")]
    static void MissCall(Nwnx.NwnxCall n)
    {
        int kinds = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, MissOnce(n.World, kinds)));
        n.Push(1);
    }

    /// <summary>EffectConfirmOnce (pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectConfirmOnce")]
    static void ConfirmCall(Nwnx.NwnxCall n)
    {
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, ConfirmOnce(n.World)));
        n.Push(1);
    }
}
