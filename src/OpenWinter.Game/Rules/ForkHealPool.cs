using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A pool of hit points to heal with each day (request 617, CC's Pool of Healing: 5 x (1 + divine caster level) a day, spent as a paladin's lay on hands
/// is, any number at a time). fork_healpool.2da, one row a feat: Feat, Mult (default 5), Plus (default 1), Classes (class rows, ";" between, whose levels add up to the
/// caster level; blank: the creature's total level). The day's size is Mult x (Plus + that level); the points spent are kept in the creature int
/// <see cref="UsedPrefix"/>+Feat, a marker that goes with a rest. Tabletop rules only.
/// <para>Spending is <see cref="Heal"/> (OW_HealPoolHeal): a living creature is healed up to what it is missing and only that much is spent; an undead creature takes the points as
/// positive energy (as lay on hands does) and they are spent in full. Who can be healed or touched, and what activates it (a feat that casts a spell whose script calls this), is
/// the script's.</para>
/// </summary>
public static class ForkHealPool
{
    public const string Table = "fork_healpool", UsedPrefix = "OW_UNTIL_REST_HEALPOOL_";
    const int RaceUndead = 24, DamagePositive = 1024;

    static int Row(World w, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Feat", -1) == feat) return r;
        return -1;
    }

    /// <summary>The pool of a feat the creature holds for a day; 0 for none (no row, not held, classic rules).</summary>
    public static int Total(World w, Creature c, int feat)
    {
        if (!Combat.ForkClassRules.Pnp(w) || Row(w, feat) is not (>= 0 and var r) || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return 0;
        var t = w.Resources.TwoDA(Table);
        string classes = t.Get(r, "Classes").Trim();
        int level = classes.Length == 0 || classes == "****" ? c.TotalLevel
            : classes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Sum(s => int.TryParse(s, out int cls) ? CreatureRules.ClassLevel(c, cls) : 0);
        return Math.Max(0, t.GetInt(r, "Mult", 5) * (t.GetInt(r, "Plus", 1) + level));
    }

    public static int Left(World w, Creature c, int feat) => Math.Max(0, Total(w, c, feat) - c.Locals.Ints.GetValueOrDefault(UsedPrefix + feat));

    /// <summary>Spends up to <paramref name="points"/> on the target; returns the points spent (0 when none left, nothing to do, or the target is no creature).</summary>
    public static int Heal(World w, Creature healer, int feat, GameObject target, int points)
    {
        int use = Math.Min(points, Left(w, healer, feat));
        if (use <= 0 || target is not Creature t || t.IsDead) return 0;
        int spent;
        if (t.IsRace(RaceUndead))
        {
            HitPoints.Damage(w, t, healer.Id, new Dictionary<int, int> { [DamagePositive] = use });
            spent = use;
        }
        else spent = HitPoints.Heal(w, t, use);
        if (spent <= 0) return 0;
        healer.Locals.Ints[UsedPrefix + feat] = healer.Locals.Ints.GetValueOrDefault(UsedPrefix + feat) + spent;
        healer.Locals.Touch(UsedPrefix + feat);
        return spent;
    }

    /// <summary>HealPoolLeft (push the creature, the feat; pops the points left today).</summary>
    [NwnxFunc("OpenWinter", "HealPoolLeft")]
    static void LeftCall(NwnxCall n)
    {
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Left(n.World, c, feat) : 0);
    }

    /// <summary>HealPoolHeal (push the healer, the feat, the target, the points; pops the points spent).</summary>
    [NwnxFunc("OpenWinter", "HealPoolHeal")]
    static void HealCall(NwnxCall n)
    {
        int points = n.PopInt();
        var target = n.PopObject();
        int feat = n.PopInt();
        var healer = n.PopObject<Creature>();
        n.Push(healer == null || target == null ? 0 : Heal(n.World, healer, feat, target, points));
    }
}
