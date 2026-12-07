using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 202: initiative bonus effects (CPsi p.9 Divine Mind's Perception Aura, Time Mantle). Both rule sets.
/// OW_EffectInitiative(bonus, type) makes an effect that shows nothing and adds to its creature's initiative while it
/// lasts; like any effect it takes a duration, a tag and links, and is removed and saved as ever. Bonuses of one type
/// (1 morale, 2 insight, 3 luck, 4 competence, 5 enhancement, 7 sacred, 8 profane) don't stack: the highest counts.
/// Untyped (0) and circumstance (6) bonuses and every penalty add up. Kept on the effect as
/// <see cref="Mark"/>bonus|type (its fourth string).
/// </summary>
public static class ForkInitiative
{
    public const string Mark = "OW_INITIATIVE|";
    public const int Untyped = 0, Circumstance = 6;

    /// <summary>A new initiative bonus effect (a penalty when <paramref name="bonus"/> is negative).</summary>
    public static Effect Make(World w, int bonus, int type)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + bonus.ToString(CultureInfo.InvariantCulture) + "|" + Math.Max(0, type).ToString(CultureInfo.InvariantCulture);
        return e;
    }

    static (int Bonus, int Type)? Read(Effect e)
    {
        if (e.Strings.Length < 4 || e.Strings[3] is not { } s || !s.StartsWith(Mark, StringComparison.Ordinal)) return null;
        var p = s[Mark.Length..].Split('|');
        if (p.Length < 2 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bonus)
            || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type)) return null;
        return (bonus, type);
    }

    /// <summary>What the creature's initiative bonus effects add up to.</summary>
    public static int Bonus(World w, GameObject c)
    {
        int soul = c is Objects.Creature quick ? 2 * ForkIncarnum.SoulSpeedPoints(quick) : 0;   // request 719
        if (c.Effects.Count == 0) return soul;
        var k = EffectConstants.Of(w);
        double now = w.RuleTime;
        int total = 0;
        var best = new Dictionary<int, int>();
        foreach (var e in c.Effects)
        {
            if (Read(e) is not var (bonus, type)) continue;
            if (e.DurationType == k.Temporary && e.ExpiresAt > 0 && e.ExpiresAt <= now) continue;
            if (bonus < 0 || type is Untyped or Circumstance) total += bonus;
            else best[type] = Math.Max(best.GetValueOrDefault(type), bonus);
        }
        return soul + total + best.Values.Sum();
    }

    /// <summary>EffectInitiative (push the bonus, the type; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectInitiative")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        int type = n.PopInt(), bonus = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World, bonus, type)));
        n.Push(1);
    }
}
