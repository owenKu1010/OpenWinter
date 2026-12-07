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
            // Request 736-3: a "rankedskill" row is a skill row for skills the creature has ranks in.
            if (r.Roll != roll && !(roll == "skill" && r.Roll == "rankedskill" && CreatureRules.SkillRank(w, c, skill, baseOnly: true) > 0)) continue;
            if (r.Cost > left) continue;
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

    /// <summary>Request 736-2: the player's answer for one kind of roll until the next rest (1 yes, 2 no, 3 being asked).</summary>
    public const string Preference = "OW_UNTIL_REST_LUCKPREF_";

    static readonly Dictionary<string, string> Names = new()
    {
        ["skill"] = "技能检定失败", ["init"] = "先攻掷得低", ["damage"] = "武器伤害掷得低", ["caster"] = "施法者等级检定失败", ["manifester"] = "显能者等级检定失败",
        ["strengthbreak"] = "破门力量检定失败", ["spelldamage"] = "法术伤害掷得低", ["powerdamage"] = "异能伤害掷得低", ["heal"] = "治疗量掷得低", ["sunder"] = "敌人破坏物品得手", ["redirect"] = "邻近盟友被击中",
    };

    /// <summary>
    /// Whether the creature wants luck spent on this kind of roll: always with OW_LUCK_AUTO; a player is asked the first time it could
    /// be (that roll stands) and the answer holds until it rests.
    /// </summary>
    public static bool Wants(World w, Creature c, string roll)
    {
        if (c.Locals.Ints.GetValueOrDefault(AutoLocal) > 0) return true;
        string name = Preference + roll;
        int answer = c.Locals.Ints.GetValueOrDefault(name);
        if (answer == 1) return true;
        if (answer != 0 || !c.HasPlayer || w.Output == null) return false;
        void Keep(int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }
        Keep(3);
        string what = Names.GetValueOrDefault(roll, roll);
        w.After(0, () => ForkPrompt.Choose(w, c, $"幸运：以后（到休息为止）{what}时自动花幸运点吗？（剩 {Left(w, c)} 点）", ["自动使用", "不用"], i => Keep(i == 0 ? 1 : 2)));
        return false;
    }

    /// <summary>Spends luck on a roll of this kind if the creature has a feat for it and wants to.</summary>
    public static bool Take(World w, Creature c, string roll, int skill = -1) =>
        !ForkLegendLoc.NoLuck(w, c) && Usable(w, c, roll, skill) != null && Wants(w, c, roll) && Spend(w, c, roll, skill);

    /// <summary>A d20 of this kind: rolled again, and the second kept, when it is 10 or less and luck is taken.</summary>
    public static int Die(World w, Creature c, string roll, int die, Func<int> again) => die <= 10 && Take(w, c, roll) ? again() : die;

    /// <summary>Request 736-5 (unbelievable luck): with luck points left, +2 luck on the lowest base save.</summary>
    public static int LowSave(World w, Creature c, int save) =>
        save is >= 1 and <= 3 && Rows(w, c).Any(r => r.Roll == "unbelievable") && Left(w, c) > 0 && !ForkLegendLoc.NoLuck(w, c)
        && CreatureRules.BaseSave(w, c, save) == Math.Min(CreatureRules.BaseSave(w, c, 1), Math.Min(CreatureRules.BaseSave(w, c, 2), CreatureRules.BaseSave(w, c, 3))) ? 2 : 0;

    /// <summary>The attack whose damage is being dealt (set by combat), for good karma.</summary>
    [ThreadStatic] internal static Combat.AttackOutcome? Blow;

    /// <summary>Request 743-2: +5 luck on the saves of the creature's items while it has luck points for the feat that guards them.</summary>
    public static int ItemGuard(World w, Creature c) => Rows(w, c).Any(r => r.Roll == "sunder") && Left(w, c) > 0 && !ForkLegendLoc.NoLuck(w, c) ? 5 : 0;

    /// <summary>
    /// Requests 736-4 and 743-3 (good karma, "redirect"): an attack that hits an adjacent friend is turned on the creature with the
    /// feat, which must be within the attacker's reach (a ranged attack: its area). The same attack roll goes against the new target's
    /// armour class: a hit deals half as much again, a miss deals nothing. True when the friend was spared.
    /// </summary>
    public static bool Redirect(World w, Creature hit, uint damager, IReadOnlyDictionary<int, int> byType)
    {
        if (Blow is not { } o || o.Context.Target != hit || hit.Area == null || damager == hit.Id || !Combat.ForkClassRules.Pnp(w)
            || w.Resources.TwoDA(Table) is not { RowCount: > 0 }) return false;
        var attack = o.Context;
        var combat = w.System<Combat.CombatSystem>();
        var guard = hit.Area.Objects.OfType<Creature>().FirstOrDefault(g => g != hit && g.Id != damager && !g.IsDead && !g.IsDying
            && System.Numerics.Vector3.Distance(g.Position, hit.Position) <= 2.5f && w.Factions.IsFriendOf(g, hit) && !w.Factions.IsEnemyOf(g, hit)
            && (attack.Ranged || combat.Threatens(attack.Attacker, g)) && byType.Values.Any(v => v > 0) && Take(w, g, "redirect"));
        if (guard == null) return false;
        Blow = null;
        var against = combat.Rules.Context(attack.Attacker, guard, attack.Weapon, false, attack.Dice);
        if (o.Roll == 20 || o.Roll != 1 && o.Roll + o.AttackBonus >= combat.Rules.ArmorClass(against))
            HitPoints.Damage(w, guard, damager, byType.ToDictionary(x => x.Key, x => x.Value > 0 ? x.Value * 3 / 2 : x.Value));
        return true;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, Dictionary<(uint Caster, int Spell), double>> PaidCasts = new();

    /// <summary>
    /// Request 741: a spell script's damage or healing dice. A total under the average is rolled again; one point pays for the whole
    /// casting (the dice that follow it within a few seconds are rolled again free when they are low).
    /// </summary>
    public static int SpellDice(World w, Creature c, int spell, int sides, int count, int total, Func<int> again)
    {
        if (spell < 0 || total * 2 >= Math.Max(1, count) * (sides + 1) || !Rows(w, c).Any(r => r.Roll is "spelldamage" or "powerdamage" or "heal")) return total;
        var spells = w.Resources.TwoDA("spells");
        string label = spells.Get(spell, "Label").Replace("_", "");
        bool heal = new[] { "Cure", "MassCure", "Heal", "MassHeal" }.Any(x => label.StartsWith(x, StringComparison.OrdinalIgnoreCase));
        if (!heal && spells.GetInt(spell, "HostileSetting", 0) != 1) return total;
        var paid = PaidCasts.GetOrCreateValue(w);
        if (paid.TryGetValue((c.Id, spell), out double until) && until > w.RuleTime) return again();
        if (!Take(w, c, heal ? "heal" : ForkPowerResistance.Answers(w, spell) ? "powerdamage" : "spelldamage")) return total;
        paid[(c.Id, spell)] = w.RuleTime + 3;
        return again();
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
