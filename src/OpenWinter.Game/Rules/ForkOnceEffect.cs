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
/// Kept in the effect's fourth string: <see cref="Mark"/>save|bonus or <see cref="Mark"/>confirm.
/// </summary>
public static class ForkOnceEffect
{
    public const string Mark = "OW_ONCE_FX|";
    const string SaveKind = "save", ConfirmKind = "confirm";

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

    static IEnumerable<(Effect Effect, string Kind, int Bonus)> Live(World w, GameObject c)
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
            yield return (e, p[0], bonus);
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

    /// <summary>EffectConfirmOnce (pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectConfirmOnce")]
    static void ConfirmCall(Nwnx.NwnxCall n)
    {
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, ConfirmOnce(n.World)));
        n.Push(1);
    }
}
