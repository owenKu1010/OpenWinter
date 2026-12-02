using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 215: temporary power points (XPH p.166 Mindfeeder and the like). Both rule sets. OW_PsiTempPoints(creature,
/// points, seconds, tag) gives points that go when their time is up; each gift is an effect that shows nothing
/// (<see cref="Mark"/> in its fourth string), so it lasts, is removed and saved like any effect. Gifts of one tag don't
/// stack: a gift at least as large as what is left of the old one replaces it, a smaller one is lost. A tag of "" is a
/// tag like any other.
/// Tabletop rules: the points are counted with the pool (<see cref="ForkPsionics.PointsLeft"/>) and spent first; what is
/// left goes when the effect does. Classic rules (the PRC pool, the creature local PRC_PowerPoints): the points are
/// added to the local; when the effect goes, what wasn't spent is taken off again, counting what the pool dropped by
/// since as spent from them first (a pool that grew since was refilled by resting: nothing is taken).
/// </summary>
public static class ForkPsiTemp
{
    public const string Mark = "OW_PSI_TEMP|";
    public const string PrcPool = "PRC_PowerPoints";

    sealed record Gift(bool Classic, int Left, int PoolAtGift, string Tag);

    static Gift? Read(Effect e)
    {
        if (e.Strings.Length < 4 || e.Strings[3] is not { } s || !s.StartsWith(Mark, StringComparison.Ordinal)) return null;
        var p = s[Mark.Length..].Split('|', 4);
        if (p.Length < 4 || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int left)
            || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pool)) return null;
        return new Gift(p[0] == "c", left, pool, p[3]);
    }

    static string Write(Gift g) => Mark + (g.Classic ? "c" : "p") + "|" + g.Left.ToString(CultureInfo.InvariantCulture) + "|"
        + g.PoolAtGift.ToString(CultureInfo.InvariantCulture) + "|" + g.Tag;

    static IEnumerable<(Effect Effect, Gift Gift)> Gifts(World w, GameObject c)
    {
        var k = EffectConstants.Of(w);
        double now = w.RuleTime;
        foreach (var e in c.Effects)
        {
            if (Read(e) is not { } g) continue;
            if (e.DurationType == k.Temporary && e.ExpiresAt > 0 && e.ExpiresAt <= now) continue;
            yield return (e, g);
        }
    }

    /// <summary>The temporary points left on the creature (tabletop gifts; classic ones are in the PRC pool).</summary>
    public static int Left(World w, GameObject c) => Gifts(w, c).Where(x => !x.Gift.Classic).Sum(x => Math.Max(0, x.Gift.Left));

    /// <summary>Spends up to <paramref name="points"/> from the temporary points, the soonest to go first; returns what is still to pay.</summary>
    public static int Spend(World w, GameObject c, int points)
    {
        if (points <= 0) return 0;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        foreach (var (e, g) in Gifts(w, c).Where(x => !x.Gift.Classic && x.Gift.Left > 0)
                     .OrderBy(x => x.Effect.DurationType == k.Temporary ? x.Effect.ExpiresAt : double.MaxValue).ToList())
        {
            int take = Math.Min(points, g.Left);
            points -= take;
            if (g.Left - take <= 0) fx.Remove(c, e);
            else e.Strings[3] = Write(g with { Left = g.Left - take });
            if (points == 0) break;
        }
        return points;
    }

    /// <summary>Gives temporary points for <paramref name="seconds"/> (0: until removed). False when an equal or larger gift of the tag stays.</summary>
    public static bool Give(World w, Creature c, int points, float seconds, string tag, uint creator = GameObject.InvalidId)
    {
        if (points <= 0 || c.IsDestroyed) return false;
        tag ??= "";
        bool classic = !Combat.ForkClassRules.Pnp(w);
        var fx = w.System<EffectSystem>();
        foreach (var (old, g) in Gifts(w, c).Where(x => x.Gift.Tag == tag && x.Gift.Classic == classic).ToList())
        {
            if (Remaining(c, g) > points) return false;
            fx.Remove(c, old);
        }
        int pool = 0;
        if (classic)
        {
            pool = c.Locals.Ints.GetValueOrDefault(PrcPool) + points;
            c.Locals.Ints[PrcPool] = pool;
            c.Locals.Touch(PrcPool);
        }
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Supernatural, Creator = creator };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Write(new Gift(classic, points, pool, tag));
        fx.Apply(e, seconds > 0 ? k.Temporary : k.Permanent, c, seconds);
        return true;
    }

    /// <summary>What is left of a gift: tabletop, as kept; classic, what the PRC pool's drop since hasn't eaten.</summary>
    static int Remaining(GameObject c, Gift g)
    {
        if (!g.Classic) return Math.Max(0, g.Left);
        int now = c.Locals.Ints.GetValueOrDefault(PrcPool);
        if (now > g.PoolAtGift) return 0;
        return Math.Max(0, Math.Min(now, g.Left - (g.PoolAtGift - now)));
    }

    /// <summary>EffectSystem: a gift has gone; a classic one takes what is left of it off the PRC pool.</summary>
    public static void Removed(Effect e, GameObject target)
    {
        if (Read(e) is not { Classic: true } g || target.IsDestroyed) return;
        int take = Remaining(target, g);
        if (take <= 0) return;
        target.Locals.Ints[PrcPool] = Math.Max(0, target.Locals.Ints.GetValueOrDefault(PrcPool) - take);
        target.Locals.Touch(PrcPool);
    }

    /// <summary>PsiTempPoints (push the creature, the points, the seconds, the tag; pops OW_YES, then 1 given or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PsiTempPoints")]
    static void GiveCall(Nwnx.NwnxCall n)
    {
        string tag = n.PopString();
        float seconds = n.PopFloat();
        int points = n.PopInt();
        var c = n.PopObject<Creature>();
        uint by = n.Thread?.Self ?? GameObject.InvalidId;
        n.Push(c != null && Give(n.World, c, points, seconds, tag, by) ? 1 : 0);
        n.Push(1);
    }

    /// <summary>PsiTempPointsLeft (push the creature; pops OW_YES, then the tabletop temporary points left).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "PsiTempPointsLeft")]
    static void LeftCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 0 : Left(n.World, ForkRemoteView.PoolOf(c)));
        n.Push(1);
    }
}
