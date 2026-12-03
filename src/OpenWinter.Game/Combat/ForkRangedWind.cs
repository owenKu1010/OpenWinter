using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// 接口 318: wind that tells only on ranged weapon attacks (DMG wind table: strong -2, severe -4, windstorm and worse
/// no normal ranged attacks). Both rule sets. It comes from an effect (<see cref="Effect.RangedWind"/>,
/// OW_EffectRangedWind) on the attacker or the target, or from the area's int local <see cref="AreaLocal"/>: a number
/// above 0 is the attack penalty, <see cref="Impossible"/> means the shot misses. Winds don't add up: the worst one
/// counts. Spell rays and other touch attacks aren't weapon attacks and are left alone. Effects are saved with their
/// holder, the local with its area.
/// </summary>
public static class ForkRangedWind
{
    public const string AreaLocal = "OW_RANGED_WIND";
    public const int Impossible = -1;

    static int Worse(int a, int b) => a == Impossible || b == Impossible ? Impossible : Math.Max(a, b);

    static int On(GameObject? o)
    {
        int worst = 0;
        if (o != null)
            foreach (var e in o.Effects)
                if (e.RangedWind != 0) worst = Worse(worst, e.RangedWind);
        return worst;
    }

    /// <summary>The wind on a shot: 0 none, a penalty, or <see cref="Impossible"/>.</summary>
    public static int Of(Creature attacker, GameObject? target)
    {
        int area = attacker.Area?.Locals.Ints.GetValueOrDefault(AreaLocal) ?? 0;
        return Worse(Worse(area < 0 ? Impossible : area, On(attacker)), On(target));
    }

    public static int Penalty(AttackContext a) => a.Ranged && Of(a.Attacker, a.Target) is > 0 and var n ? n : 0;

    public static bool Blows(AttackContext a) => a.Ranged && Of(a.Attacker, a.Target) == Impossible;

    /// <summary>A copy of <paramref name="e"/> that carries the wind (0: no longer).</summary>
    public static Effect Mark(Effect e, int wind)
    {
        var copy = e.Copy();
        copy.RangedWind = wind < 0 ? Impossible : wind;
        foreach (var leaf in copy.Linked) leaf.RangedWind = copy.RangedWind;   // a link is applied as its leaves
        return copy;
    }

    /// <summary>MarkRangedWind (push the effect, then the penalty, -1 impossible, 0 none; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "MarkRangedWind")]
    static void MarkCall(Nwnx.NwnxCall n)
    {
        int wind = n.PopInt();
        var e = n.PopEffect() ?? new Effect();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Mark(e, wind)));
        n.Push(1);
    }
}
