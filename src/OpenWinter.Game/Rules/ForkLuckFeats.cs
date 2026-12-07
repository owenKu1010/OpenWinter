using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Luck feats and luck points (request 702; Complete Scoundrel, tabletop rules only). fork_luck.2da says what each feat gives, one
/// row for each thing it can do: Feat, Points (luck points a day, on one row of the feat), Roll (save, save1, attack, attack1,
/// confirm, enemyattack, enemyconfirm, skill, or a name only scripts use such as damage, init, caster, heal), Cost, Skills (; of
/// skills.2da rows, for skill), PerDay (uses of this row a day, empty: no limit). save1 and attack1 turn a natural 1 into a 20.
/// A failed save or a missed or unconfirmed attack of a player's is offered back to it (a window), or taken at once with the
/// creature int local OW_LUCK_AUTO; a failed skill check is rolled again only with OW_LUCK_AUTO. Points and uses come back on a rest.
/// </summary>
public static class ForkLuckFeats
{
    public const string Table = "fork_luck", Spent = "OW_UNTIL_REST_LUCK", Used = "OW_UNTIL_REST_LUCKUSE_", AutoLocal = "OW_LUCK_AUTO";

    public readonly record struct Row(int Index, int Feat, int Points, string Roll, int Cost, string Skills, int PerDay);

    static IEnumerable<Row> Rows(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w) || w.Resources.TwoDA(Table) is not { RowCount: > 0 } t) yield break;
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1);
            if (feat < 0 || !c.Feats.Contains(feat)) continue;
            string skills = t.ColumnIndex("Skills") >= 0 ? t.Get(i, "Skills").Trim() : "";
            yield return new Row(i, feat, t.GetInt(i, "Points", 0), t.Get(i, "Roll").Trim().ToLowerInvariant(), t.GetInt(i, "Cost", 1),
                skills == "****" ? "" : skills, t.GetInt(i, "PerDay", 0));
        }
    }

    /// <summary>The luck points left today.</summary>
    public static int Left(World w, Creature c) => Math.Max(0, Rows(w, c).Sum(r => r.Points) - c.Locals.Ints.GetValueOrDefault(Spent));

    static Row? Usable(World w, Creature c, string roll, int skill = -1)
    {
        int left = Left(w, c);
        foreach (var r in Rows(w, c).OrderBy(r => r.Cost))
        {
            if (r.Roll != roll || r.Cost > left) continue;
            if (r.PerDay > 0 && c.Locals.Ints.GetValueOrDefault(Used + r.Index) >= r.PerDay) continue;
            if (roll == "skill" && r.Skills.Length > 0 && !r.Skills.Split(';').Any(s => int.TryParse(s, out int n) && n == skill)) continue;
            return r;
        }
        return null;
    }

    static void Pay(Creature c, Row r)
    {
        Add(c, Spent, r.Cost);
        if (r.PerDay > 0) Add(c, Used + r.Index, 1);
    }

    static void Add(Creature c, string name, int n)
    {
        c.Locals.Ints[name] = c.Locals.Ints.GetValueOrDefault(name) + n;
        c.Locals.Touch(name);
    }

    /// <summary>Spends on a thing a feat of this creature's can do (a script's own reroll). False: no feat, points or uses for it.</summary>
    public static bool Spend(World w, Creature c, string roll, int skill = -1)
    {
        if (ForkLegendLoc.NoLuck(w, c) || Usable(w, c, roll.Trim().ToLowerInvariant(), skill) is not { } r) return false;   // request 730
        Pay(c, r);
        return true;
    }

    /// <summary>Which row would roll this kept roll again for the creature, and whether as a natural 20.</summary>
    static (Row Row, bool Twenty)? For(World w, Creature c, ForkRollLog.Entry e)
    {
        bool own = e.Roller == c.Id, foe = e.Target == c.Id;
        (string Roll, bool Twenty)[] kinds = e.Kind switch
        {
            ForkRollLog.Save when own && !e.Success => e.Roll == 1 ? [("save1", true), ("save", false)] : [("save", false)],
            ForkRollLog.Attack when own && !e.Success => e.Roll == 1 ? [("attack1", true), ("attack", false)] : [("attack", false)],
            ForkRollLog.Confirm when own && !e.Success => [("confirm", false)],
            ForkRollLog.Attack when foe && e.Success => [("enemyattack", false)],
            ForkRollLog.Confirm when foe && e.Success => [("enemyconfirm", false)],
            _ => [],
        };
        foreach (var (roll, twenty) in kinds)
            if (Usable(w, c, roll) is { } r) return (r, twenty);
        return null;
    }

    /// <summary>Spends luck to roll a kept roll again: -1 no feat for it, else <see cref="ForkRollLog.Again"/>'s answer.</summary>
    public static int Reroll(World w, Creature c, int id)
    {
        var log = w.System<ForkRollLog>();
        if (ForkLegendLoc.NoLuck(w, c) || log.Of(id) is not { } e || For(w, c, e) is not { } use) return -1;
        Pay(c, use.Row);
        var dice = log.Dice;
        if (use.Twenty) log.Dice = _ => 20;
        try { return log.Again(id); }
        finally { log.Dice = dice; }
    }

    /// <summary>A roll has just been kept: after the spell or blow is done with, its owner may use luck on it.</summary>
    internal static void Offer(World w, ForkRollLog.Entry e)
    {
        foreach (uint id in new[] { e.Roller, e.Target })
        {
            if (w.Get(id) is not Creature c || For(w, c, e) == null) continue;
            bool auto = c.Locals.Ints.GetValueOrDefault(AutoLocal) > 0;
            if (!auto && (!c.HasPlayer || w.Output == null)) continue;
            int roll = e.Id;
            w.After(0, () =>
            {
                if (c.IsDestroyed || c.IsDead) return;
                if (auto) Reroll(w, c, roll);
                else if (w.System<ForkRollLog>().Of(roll) is { } now && For(w, c, now) is { } use)
                    ForkPrompt.Choose(w, c, $"幸运：花 {use.Row.Cost} 点重掷这次{(now.Kind == ForkRollLog.Save ? "豁免" : now.Kind == ForkRollLog.Attack ? "攻击" : "重击确认")}（掷出 {now.Roll}，剩 {Left(w, c)} 点）？",
                        ["重掷", "算了"], i => { if (i == 0) Reroll(w, c, roll); });
            });
        }
    }

    [Nwnx.NwnxFunc("OpenWinter", "LuckPoints")]
    static void PointsCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Left(n.World, c) : 0);

    [Nwnx.NwnxFunc("OpenWinter", "LuckSpend")]
    static void SpendCall(Nwnx.NwnxCall n)
    {
        int skill = n.PopInt();
        string roll = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Spend(n.World, c, roll, skill) ? 1 : 0);
    }

    [Nwnx.NwnxFunc("OpenWinter", "LuckReroll")]
    static void RerollCall(Nwnx.NwnxCall n)
    {
        int id = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Reroll(n.World, c, id) : -1);
    }
}
