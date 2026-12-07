using System.Numerics;
using System.Text;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Wild empathy and talking with animals and plants (fork addition, 接口 105; tabletop rules only, the module local
/// OW_RULES_CLASSIC keeps the original Animal Empathy skill).
/// <list type="bullet">
/// <item>Wild empathy (PHB druid and ranger): d20 + the wild empathy level + Charisma modifier + bonuses, read like a
/// Diplomacy check on the attitude table (PHB p72), for an animal, or a magical beast or beast of Intelligence 1-2 at -4.
/// Taking a minute; rushed as a full-round action at -10. One try a day for each user and target. The level: druid and
/// ranger levels, plus the levels of each class of fork_wildempathy.2da (Feat, Class, Bonus; with Feat only when it has the
/// feat), plus the Bonus of each row that applies. The attitude is kept in the target's int local OW_ATTITUDE (1 hostile,
/// 2 unfriendly, 3 indifferent, 4 friendly, 5 helpful; unset: hostile when it is an enemy, friendly when a friend, else
/// indifferent when OW_DOMESTIC is set, else unfriendly) and the target's reputation toward the user follows it.</item>
/// <item>Talking: a speaker with the int local OW_TALK_ANIMALS or OW_TALK_PLANTS (speak with animals / plants), or a feat
/// of fork_naturetalk.2da (Feat, Kind 1 animals, 2 plants, 3 both), can ask an animal (or beast) or a plant (a creature
/// whose racial type is labelled Plant, or any object with the int local OW_PLANT) about what is around it. The answers
/// come from the world (creatures nearby, danger, water, traps); the string local OW_TALK_&lt;topic&gt; on the target, else on
/// the area, replaces one. A hostile or unfriendly one doesn't answer.</item>
/// </list>
/// </summary>
public static class ForkNature
{
    public const string AttitudeLocal = "OW_ATTITUDE", DomesticLocal = "OW_DOMESTIC", TriedLocal = "OW_EMPATHY_",
        TalkAnimalsLocal = "OW_TALK_ANIMALS", TalkPlantsLocal = "OW_TALK_PLANTS", PlantLocal = "OW_PLANT", AnswerLocal = "OW_TALK_";
    public const int Hostile = 1, Unfriendly = 2, Indifferent = 3, Friendly = 4, Helpful = 5;
    public const int TopicCreatures = 1, TopicDanger = 2, TopicWater = 3, TopicTraps = 4, TopicPassed = 5;
    public const int DruidClass = 3, RangerClass = 7;
    const float Reach = 30f;

    /// <summary>The d20 (1-20). Tests set it.</summary>
    public static Func<int>? Dice;

    public static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w);
    static int Roll() => Dice?.Invoke() ?? Random.Shared.Next(1, 21);

    // ------------------------------------------------------------------ wild empathy

    /// <summary>The wild empathy level and the flat bonus (0, 0: the creature has no wild empathy).</summary>
    public static (int Level, int Bonus) Empathy(World w, Creature c)
    {
        int level = CreatureRules.EffectiveClassLevel(c, DruidClass) + CreatureRules.EffectiveClassLevel(c, RangerClass), bonus = 0;
        var t = w.Resources.TwoDA("fork_wildempathy");
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (feat < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0)
            {
                int l = CreatureRules.EffectiveClassLevel(c, cls);
                if (l <= 0) continue;
                if (cls != DruidClass && cls != RangerClass) level += l;
            }
            bonus += t.GetInt(r, "Bonus", 0);
        }
        return level > 0 ? (level, bonus) : (0, 0);
    }

    /// <summary>
    /// The ability whose modifier wild empathy adds (request 393, E70): Charisma, or the Ability (0 Strength .. 5 Charisma) of the
    /// fork_wildempathy rows that apply to the creature, the best modifier of those.
    /// </summary>
    public static int Ability(World w, Creature c)
    {
        int best = -1, bestMod = int.MinValue;
        var t = w.Resources.TwoDA("fork_wildempathy");
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1), ability = t.GetInt(r, "Ability", -1);
            if (ability is < 0 or > 5 || feat < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.EffectiveClassLevel(c, cls) <= 0) continue;
            if (CreatureRules.AbilityModifier(w, c, ability) is var mod && mod > bestMod) (best, bestMod) = (ability, mod);
        }
        return best >= 0 ? best : NwRules.AbilityCha;
    }

    /// <summary>The modifier for wild empathy on this target: 0 an animal, -4 a (magical) beast of Intelligence 1-2, null not possible.</summary>
    public static int? TargetModifier(World w, Creature target)
    {
        if (target.IsPC || target.IsDead || target.IsDestroyed) return null;
        if (target.Race == SkillIds.RaceAnimal) return 0;
        if (target.Race is SkillIds.RaceBeast or SkillIds.RaceMagicalBeast && CreatureRules.AbilityScore(w, target, NwRules.AbilityInt, baseOnly: true) is >= 1 and <= 2) return -4;   // the full score never goes under 3
        return null;
    }

    /// <summary>An effect tag: its bearer is branded evil for all to see (the Brand of Deneir, request 719, 9). A script lays it on; dispelling takes it off.</summary>
    public const string BrandTag = "OW_BRAND_EVIL";

    /// <summary>The target's attitude toward <paramref name="toward"/> (1 hostile .. 5 helpful); the good think one step worse of the branded.</summary>
    public static int Attitude(World w, Creature target, GameObject toward)
    {
        int plain = Unbranded(w, target, toward);
        return target.GoodEvil >= 70 && toward is Creature marked && marked.Effects.Any(e => e.Tag == BrandTag) ? Math.Max(Hostile, plain - 1) : plain;
    }

    static int Unbranded(World w, Creature target, GameObject toward)
    {
        if (target.Locals.Ints.GetValueOrDefault(AttitudeLocal) is >= Hostile and <= Helpful and var set) return set;
        if (w.Factions.IsEnemyOf(target, toward)) return Hostile;
        if (w.Factions.IsFriendOf(target, toward)) return Friendly;
        return target.Locals.Ints.GetValueOrDefault(DomesticLocal) != 0 ? Indifferent : Unfriendly;
    }

    /// <summary>The attitude a Diplomacy-style result makes of a starting attitude (PHB p72).</summary>
    public static int NewAttitude(int from, int total) => from switch
    {
        Hostile => total >= 50 ? Helpful : total >= 35 ? Friendly : total >= 25 ? Indifferent : total >= 20 ? Unfriendly : Hostile,
        Unfriendly => total >= 40 ? Helpful : total >= 25 ? Friendly : total >= 15 ? Indifferent : total >= 5 ? Unfriendly : Hostile,
        Indifferent => total >= 30 ? Helpful : total >= 15 ? Friendly : total >= 1 ? Indifferent : Unfriendly,
        Friendly => total >= 20 ? Helpful : total >= 1 ? Friendly : Unfriendly,
        _ => Helpful,
    };

    /// <summary>A wild empathy try. Code 1 done, 0 not possible (no wild empathy, not a target, classic rules), -1 already tried today.</summary>
    public readonly record struct EmpathyResult(int Code, int Roll = 0, int Total = 0, int From = 0, int To = 0);

    public static EmpathyResult WildEmpathy(World w, Creature user, Creature target, bool rushed)
    {
        if (!Tabletop(w) || user == target) return new(0);
        var (level, bonus) = Empathy(w, user);
        int kin = ForkTemplates.KinBonus(w, user, target);   // request 719, 10
        if (level <= 0 && kin == 0 || TargetModifier(w, target) is not int mod) return new(0);
        string key = TriedLocal + user.Id;
        int today = unchecked((int)w.Clock.DayNumber) + 1;
        if (target.Locals.Ints.GetValueOrDefault(key) == today) return new(-1);
        target.Locals.Ints[key] = today;

        int from = Attitude(w, target, user), roll = Roll();
        int total = roll + level + bonus + kin + CreatureRules.AbilityModifier(w, user, Ability(w, user)) + mod - (rushed ? 10 : 0);
        int to = NewAttitude(from, total);
        target.Locals.Ints[AttitudeLocal] = to;
        if (to != from)
        {
            bool wasEnemy = w.Factions.IsEnemyOf(target, user);
            w.Factions.SetTemporary(target, user, to switch { Hostile => 0, Unfriendly => 30, Indifferent => 50, Friendly => 80, _ => 90 }, false, 0);
            if (wasEnemy && to > Hostile)
            {
                ActionQueues.Clear(w, target);
                w.System<Combat.CombatSystem>().Stop(target);
            }
        }
        return new(1, roll, total, from, to);
    }

    /// <summary>Simplified Chinese word for an attitude.</summary>
    public static string AttitudeName(int a) => a switch
    {
        Hostile => "敌对", Unfriendly => "不友善", Indifferent => "漠不关心", Friendly => "友善", _ => "乐于帮忙",
    };

    // ------------------------------------------------------------------ talking with animals and plants

    public static bool IsAnimal(GameObject o) => o is Creature c && c.Race is SkillIds.RaceAnimal or SkillIds.RaceBeast;

    public static bool IsPlant(World w, GameObject o)
    {
        if (o.Locals.Ints.GetValueOrDefault(PlantLocal) != 0) return true;
        return o is Creature c && c.Race >= 0
            && w.Resources.TwoDA("racialtypes").Get(c.Race, "Label").Contains("plant", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the speaker can talk with animals (kind 1) or plants (kind 2).</summary>
    public static bool Speaks(World w, Creature speaker, int kind)
    {
        if (speaker.Locals.Ints.GetValueOrDefault(kind == 1 ? TalkAnimalsLocal : TalkPlantsLocal) > 0) return true;
        var t = w.Resources.TwoDA("fork_naturetalk");
        for (int r = 0; r < t.RowCount; r++)
            if ((t.GetInt(r, "Kind", 3) & kind) != 0 && t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, speaker, feat, ignoreUses: true))
                return true;
        return false;
    }

    /// <summary>Whether the speaker can talk with the target (an animal or plant it has the gift for).</summary>
    public static bool CanTalk(World w, Creature speaker, GameObject target)
    {
        if (!Tabletop(w) || target == speaker || target is Creature { IsDead: true } || target.IsDestroyed) return false;
        return (IsAnimal(target) && Speaks(w, speaker, 1)) || (IsPlant(w, target) && Speaks(w, speaker, 2));
    }

    /// <summary>The target's answer on a topic (Simplified Chinese), or "" when the speaker can't talk with it.</summary>
    public static string Answer(World w, Creature speaker, GameObject target, int topic)
    {
        if (!CanTalk(w, speaker, target)) return "";
        if (target is Creature tc && Attitude(w, tc, speaker) <= Unfriendly) return "它不理你。";
        string key = AnswerLocal + topic;
        if (target.Locals.Strings.TryGetValue(key, out var own) && own.Length > 0) return own;
        if (target.Area is { } a && a.Locals.Strings.TryGetValue(key, out var here) && here.Length > 0) return here;
        var area = target.Area;
        if (area == null) return "它说不出什么。";
        switch (topic)
        {
            case TopicCreatures:
            {
                var groups = area.Objects.OfType<Creature>()
                    .Where(o => o != target && o != speaker && !o.IsDead && o.Master != speaker.Id && Near(o, target))
                    .GroupBy(o => o.Name.Resolve(w.Resources.Talk))
                    .Select(g => (Name: g.Key, Count: g.Count(), Nearest: g.MinBy(o => Distance(o, target))!))
                    .OrderBy(g => Distance(g.Nearest, target)).Take(6).ToList();
                return groups.Count == 0 ? "附近没有别的生物。" : "附近有：" + List(groups.Select(g => (g.Name, g.Count, (GameObject)g.Nearest)), target) + "。";
            }
            case TopicDanger:
            {
                var foes = area.Objects.OfType<Creature>()
                    .Where(o => o != target && !o.IsDead && Near(o, target) && w.Factions.IsEnemyOf(o, speaker))
                    .GroupBy(o => o.Name.Resolve(w.Resources.Talk))
                    .Select(g => (Name: g.Key, Count: g.Count(), Nearest: g.MinBy(o => Distance(o, target))!))
                    .OrderBy(g => Distance(g.Nearest, target)).Take(6).ToList();
                return foes.Count == 0 ? "这附近没有会伤害你的东西。" : "要小心：" + List(foes.Select(g => (g.Name, g.Count, (GameObject)g.Nearest)), target) + "。";
            }
            case TopicWater:
                return area.Locals.Ints.GetValueOrDefault("OW_DRY") != 0 ? "这一带没有水。" : "它不知道哪里有水。";
            case TopicTraps:
            {
                var traps = area.Objects.Where(o => o is ITrappable { IsTrapped: true } && Near(o, target))
                    .OrderBy(o => Distance(o, target)).Take(4).Select(o => Direction(o, target)).Distinct().ToList();
                return traps.Count == 0 ? "附近没有什么奇怪的东西。" : "那边有奇怪的东西：" + string.Join("、", traps.Select(d => d + "边")) + "。";
            }
            case TopicPassed:
            {
                // 105: "what passed through here": who came into or left the area in the hours the world keeps (ForkTraces: OW_TRACE_HOURS, default 24), newest first, the speaker left out.
                var seen = ForkTraces.Of(w, area, ForkTraceKind.Enter | ForkTraceKind.Leave)
                    .Where(t => t.Actor != speaker.Id && t.Actor != target.Id && t.ActorName.Length > 0)
                    .GroupBy(t => t.ActorName).Take(5)
                    .Select(g => $"{g.Key}（约 {Math.Max(1, (int)Math.Round(ForkTraces.AgeSeconds(w, g.First()) * 1000 / w.Clock.HourMs))} 小时前{((g.First().Kind & ForkTraceKind.Leave) != 0 ? "离开" : "来到")}）").ToList();
                return seen.Count == 0 ? "最近没有谁经过这里。" : "最近经过这里的：" + string.Join("，", seen) + "。";
            }
            default:
                return "它听不懂你问什么。";
        }
    }

    static bool Near(GameObject o, GameObject from) => Distance(o, from) <= Reach;
    static float Distance(GameObject a, GameObject b) => Vector2.Distance(new(a.Position.X, a.Position.Y), new(b.Position.X, b.Position.Y));

    static string List(IEnumerable<(string Name, int Count, GameObject Nearest)> groups, GameObject from)
    {
        var sb = new StringBuilder();
        foreach (var (name, count, nearest) in groups)
        {
            if (sb.Length > 0) sb.Append('，');
            sb.Append(name);
            if (count > 1) sb.Append('×').Append(count);
            sb.Append('（').Append(Direction(nearest, from)).Append("边）");
        }
        return sb.ToString();
    }

    static string Direction(GameObject o, GameObject from)
    {
        var d = new Vector2(o.Position.X - from.Position.X, o.Position.Y - from.Position.Y);
        if (d.LengthSquared() < 1f) return "这";
        string[] names = { "东", "东北", "北", "西北", "西", "西南", "南", "东南" };
        int i = (int)MathF.Round(MathF.Atan2(d.Y, d.X) / (MathF.PI / 4));
        return names[(i + 8) % 8];
    }
}
