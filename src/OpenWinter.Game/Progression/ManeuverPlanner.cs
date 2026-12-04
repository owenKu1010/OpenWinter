using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// 武术（ToB）职业的「学招式」——模型和术士学法术一样：
/// 每级按 <c>cls_mvkn_&lt;职业&gt;.2da</c> 的累计差给 N 个已知名额（外加架势名额），
/// 玩家从本职业的招式表里挑，选中的招式以**法术 id**（<c>cls_move.SpellID</c> = 派发 spell）写进
/// <see cref="CreatureClass.KnownSpells"/>，之后法术书 / 施放 / 准配备全是现成的那套。
///
/// 和普通施法职业的区别只有三点：
/// <list type="number">
/// <item>名额来自 cls_mvkn，而不是 cls_spkn / cls_spgn；</item>
/// <item>能选什么由 ToB 规则过滤（武术家等级 ⌈IL/2⌉ 上限、职业流派、同流派前置）；</item>
/// <item>架势和普通招式各占各的名额——界面上合成一个「选法术」步骤，
///   服务端按条目类型分开计数（见 <see cref="LevelPlan.ManeuverSlots"/> / <see cref="LevelPlan.StanceSlots"/>）。</item>
/// </list>
/// </summary>
public static class ManeuverPlanner
{
    /// <summary>给这一级生成一个合并的 <see cref="SpellPick"/>（招式 + 架势），并校验/落地玩家的选择。</summary>
    public static void Plan(World w, Creature s, LevelChoice ch, LevelPlan plan, int cls, CreatureClass cc)
    {
        // cc.Level 在规划里就是「这次要得到的职业等级」（PlanSpells 里法师的 cc.Level == 1 分支同理），不要再 +1。
        int newClassLevel = cc.Level;
        var (maneuverSlots, stanceSlots) = ManeuverLearning.Gains(w, cls, newClassLevel);
        Core(w, s, ch, plan, cls, cc, maneuverSlots, stanceSlots, PrcManeuvers.AllowedDisciplines(cls), cls, -1,
            PrcManeuvers.CanSwapManeuvers(cls, newClassLevel));
    }

    /// <summary>
    /// A level of a Tome of Battle prestige class (191–197) adds maneuvers and stances to the primary blade class's
    /// list, from the prestige class's own disciplines (PRC8 tob_jadephoenix and the rest). False when the class is
    /// none of them or the character has no blade class.
    /// </summary>
    public static bool PlanPrestige(World w, Creature s, LevelChoice ch, LevelPlan plan, int cls)
    {
        if (!MartialPrestige.IsBladePrestige(cls)) return false;
        int blade = MartialPrestige.PrimaryBladeClass(s);
        if (blade < 0 || !PrcManeuvers.Exists(w, blade) || s.Classes.FirstOrDefault(x => x.Class == blade) is not { } bladeClass) return false;
        int level = CreatureRules.ClassLevel(s, cls);
        var now = MartialPrestige.Grants(cls, level);
        var before = MartialPrestige.Grants(cls, level - 1);
        Core(w, s, ch, plan, blade, bladeClass, Math.Max(0, now.Maneuvers - before.Maneuvers), Math.Max(0, now.Stances - before.Stances),
            MartialPrestige.Disciplines(cls), cls, blade, false);
        return true;
    }

    /// <param name="cls">The blade class whose list learns.</param>
    /// <param name="pickClass">The class being levelled (the pick's class).</param>
    /// <param name="learnInto">The blade class when it isn't the one levelled; -1 otherwise.</param>
    static void Core(World w, Creature s, LevelChoice ch, LevelPlan plan, int cls, CreatureClass cc, int maneuverSlots, int stanceSlots,
        int disciplines, int pickClass, int learnInto, bool canSwap)
    {
        int newClassLevel = cc.Level;
        // Maneuvers the list should hold and doesn't (prestige levels taken before they gave any) are learnt now too.
        var (tableKnown, _, tableStances) = PrcManeuvers.Budget(w, cls, cc.Level);
        var bonus = MartialPrestige.Bonus(s, cls);
        var knownFeats = PrcManeuvers.Known(w, s, cls);
        var catalogNow = PrcManeuvers.Catalog(w, cls);
        int haveManeuvers = catalogNow.Count(m => m.Feat >= 0 && knownFeats.Contains(m.Feat) && m.Type != PrcManeuvers.TypeStance);
        int haveStances = catalogNow.Count(m => m.Feat >= 0 && knownFeats.Contains(m.Feat) && m.Type == PrcManeuvers.TypeStance);
        maneuverSlots = Math.Max(maneuverSlots, tableKnown + bonus.Maneuvers - haveManeuvers);
        stanceSlots = Math.Max(stanceSlots, tableStances + bonus.Stances - haveStances);
        plan.ManeuverSlots = maneuverSlots;
        plan.StanceSlots = stanceSlots;
        if (maneuverSlots == 0 && stanceSlots == 0) { RejectIfPicked(w, cls, ch, plan); return; }

        // s already carries the new level (LevelPlanner adds it before planning): its initiator level is the one after.
        int il = PrcManeuvers.InitiatorLevel(w, s, cls);
        Console.WriteLine($"[maneuver-plan] cls={cls} classLevel={newClassLevel} slots={maneuverSlots} stances={stanceSlots} IL={il} cap={ManeuverLearning.MaxManeuverLevel(il)}");
        int cap = ManeuverLearning.MaxManeuverLevel(il);

        // 已会 = 这个职业法术书里所有的招式法术（不论存在哪一环）。
        // 前置/去重还要认「其它武术职业书里已经有的同一招」：九剑的先决是「同流派招式数」，
        // 不分它是从哪个职业学来的；同一个真实效果在三个职业表里的 SpellID 不同，但 RealSpellID 相同。
        var known = new HashSet<int>();
        var knownAny = new HashSet<int>();
        for (int lvl = 0; lvl < 10; lvl++)
            foreach (var sp in cc.KnownSpells[lvl])
                if (ManeuverLearning.IsManeuverSpell(w, cls, sp)) known.Add(sp);
        knownAny.UnionWith(known);
        foreach (var other in s.Classes)
        {
            if (!PrcManeuvers.Exists(w, other.Class)) continue;
            var otherCatalog = PrcManeuvers.Catalog(w, other.Class);
            for (int lvl = 0; lvl < 10; lvl++)
                foreach (var sp in other.KnownSpells[lvl])
                    if (otherCatalog.Any(m => m.Spell == sp)) knownAny.Add(sp);
        }

        // 玩家这一级选了什么：按类型分开
        var chosenManeuvers = new List<(int Level, int Spell)>();
        var chosenStances = new List<(int Level, int Spell)>();
        foreach (var (level, spells) in ch.Spells)
            foreach (var spell in spells)
                if (ManeuverLearning.Entry(w, cls, spell) is { } m
                    && (m.Discipline & disciplines) != 0)
                    (m.Type == PrcManeuvers.TypeStance ? chosenStances : chosenManeuvers).Add((level, spell));

        // A pick that needs another (a level-2 strike asks for one maneuver of its discipline) is judged after the pick it
        // needs, whatever order the player made them in: each round takes the picks that can stand on what is known so far.
        var runningNow = new HashSet<int>(knownAny);
        var order = new List<(int Level, int Spell, bool Stance)>();
        var waiting = chosenManeuvers.Select(x => (x.Level, x.Spell, Stance: false)).Concat(chosenStances.Select(x => (x.Level, x.Spell, Stance: true)))
            .OrderBy(x => x.Level).ToList();
        while (waiting.Count > 0)
        {
            var ready = waiting.Where(x => ManeuverLearning.WhySpell(w, cls, il, x.Spell, x.Stance, runningNow, disciplines) == null).ToList();
            if (ready.Count == 0) break;
            foreach (var x in ready) { order.Add(x); runningNow.Add(x.Spell); waiting.Remove(x); }
        }
        order.AddRange(waiting);   // these will be refused below, each with its reason

        var running = new HashSet<int>(knownAny);
        int validManeuvers = 0, validStances = 0;
        foreach (var (level, spell, stance) in order)
        {
            if (ManeuverLearning.Entry(w, cls, spell) is not { } m) continue;
            if (ManeuverLearning.WhySpell(w, cls, il, spell, stance, running, disciplines) is { } why)
            {
                plan.Errors.Add(new("spells", why));
                continue;
            }
            cc.KnownSpells[Math.Clamp(m.Level, 0, 9)].Add(spell);
            running.Add(spell);
            if (stance) validStances++; else validManeuvers++;
        }
        void CheckCount(int valid, bool stance, int slots)
        {
            if (valid > slots)
                plan.Errors.Add(new("spells", stance ? $"This level only allows {slots} more stances." : $"This level only allows {slots} more maneuvers."));
            else if (valid < slots)
                plan.Errors.Add(new("spells", stance
                    ? $"You still have to choose {slots - valid} more stances."
                    : $"You still have to choose {slots - valid} more maneuvers."));
        }
        CheckCount(validManeuvers, false, maneuverSlots);
        CheckCount(validStances, true, stanceSlots);

        // 界面用：一个合并的 pick（名额 = 招式 + 架势）。
        // 候选用 running（已会 + 本级已选）算：这样先选了狼咬，同流派需求前置的「嗜血」才会出现。
        var pick = new SpellPick { Class = pickClass, LearnInto = learnInto, AnyLevel = maneuverSlots + stanceSlots, MaxLevel = cap };
        var plainChoices = ManeuverLearning.ChoicesByLevel(w, cls, il, false, running, disciplines);
        var stanceChoices2 = ManeuverLearning.ChoicesByLevel(w, cls, il, true, running, disciplines);
        Merge(pick.Choices, plainChoices);
        Merge(pick.Choices, stanceChoices2);
        foreach (var (_, spell) in chosenManeuvers.Concat(chosenStances))
            if (ManeuverLearning.Entry(w, cls, spell) is { } m && running.Contains(spell))
            {
                if (!pick.Choices.TryGetValue(m.Level, out var list)) pick.Choices[m.Level] = list = new List<int>();
                if (!list.Contains(spell)) list.Add(spell);
            }
        plan.Spells.Add(pick);
        // 给界面：哪些是架势、哪些是招式（客户端据此把名额用完的置灰）
        plan.ManeuverChoices.AddRange(plainChoices.Values.SelectMany(x => x));
        plan.StanceChoices.AddRange(stanceChoices2.Values.SelectMany(x => x));
        // 已选的也放进集合：否则一选它就从「可选架势」里消失，界面会把它当成普通招式。
        plan.StanceChoices.AddRange(chosenStances.Select(x => x.Spell));
        plan.ManeuverChoices.AddRange(chosenManeuvers.Select(x => x.Spell));

        // 换招式：三个武术职业都在第 4 级及之后的每个偶数等级可以换 1 个普通招式；
        // 架势不能换，也不能把普通招式换成架势（战斗卷册各职业「招式」段）。
        foreach (var m in PrcManeuvers.Catalog(w, cls))
            if (m.Spell >= 0 && known.Contains(m.Spell)) plan.KnownManeuvers.Add((m.Spell, m.Level, m.Type == PrcManeuvers.TypeStance));
        plan.CanSwapManeuvers = canSwap
            && plan.KnownManeuvers.Any(k => !k.Stance);
        if (plan.CanSwapManeuvers && ch.ManeuverSwapForget >= 0 && ch.ManeuverSwapLearn >= 0)
        {
            var forgetInfo = ManeuverLearning.Entry(w, cls, ch.ManeuverSwapForget);
            if (forgetInfo == null || !known.Contains(ch.ManeuverSwapForget))
                plan.Errors.Add(new("spells", "The maneuver to swap out is not among your known maneuvers."));
            else if (forgetInfo.Value.Type == PrcManeuvers.TypeStance)
                plan.Errors.Add(new("spells", "A stance cannot be swapped: only ordinary maneuvers can be replaced."));
            else
            {
                var learnInfo = ManeuverLearning.Entry(w, cls, ch.ManeuverSwapLearn);
                if (learnInfo == null || learnInfo.Value.Type == PrcManeuvers.TypeStance)
                    plan.Errors.Add(new("spells", "A maneuver can only be swapped for an ordinary maneuver, not a stance."));
                else
                {
                    var without = new HashSet<int>(known);
                    without.Remove(ch.ManeuverSwapForget);
                    if (ManeuverLearning.WhySpell(w, cls, il, ch.ManeuverSwapLearn, false, without, disciplines) is { } why)
                        plan.Errors.Add(new("spells", why));
                }
            }
        }

        // 界面用：把这个职业招式表里的条目全列出来，不满足条件的标成不可选（界面置灰）。
        var pickedNow = new HashSet<int>(chosenManeuvers.Select(x => x.Spell).Concat(chosenStances.Select(x => x.Spell)));
        int pickedManeuversNow = chosenManeuvers.Count(x => running.Contains(x.Spell));
        int pickedStancesNow = chosenStances.Count(x => running.Contains(x.Spell));
        foreach (var m in PrcManeuvers.Catalog(w, cls))
        {
            if (m.Spell < 0 || m.Level < 1) continue;
            // 只列出本职业表里、且当前武术家等级已能开的环；超出的环与别的流派直接不显示。
            if (m.Level > cap) continue;
            if ((m.Discipline & disciplines) == 0) continue;
            bool stance = m.Type == PrcManeuvers.TypeStance;
            if (pickedNow.Contains(m.Spell)) { plan.ManeuverEntries.Add((m.Spell, m.Level, stance, true, "")); continue; }
            string? why =
                (m.Discipline & disciplines) == 0 ? "Not a discipline of this class"
                : m.Level > cap ? $"Initiator level too low (up to level {cap})"
                : known.Contains(m.Spell) ? "Already known"
                : ManeuverLearning.WhySpell(w, cls, il, m.Spell, stance, running, disciplines);
            if (why == null && (stance ? pickedStancesNow >= stanceSlots : pickedManeuversNow >= maneuverSlots))
                why = stance ? "No stance slots left" : "No maneuver slots left";
            plan.ManeuverEntries.Add((m.Spell, m.Level, stance, why == null, why ?? ""));
        }
    }

    static void Merge(Dictionary<int, List<int>> into, Dictionary<int, List<int>> from)
    {
        foreach (var (level, spells) in from)
        {
            if (!into.TryGetValue(level, out var list)) into[level] = list = new List<int>();
            foreach (var sp in spells) if (!list.Contains(sp)) list.Add(sp);
        }
    }

    static void RejectIfPicked(World w, int cls, LevelChoice ch, LevelPlan plan)
    {
        foreach (var (_, spells) in ch.Spells)
            foreach (var spell in spells)
                if (ManeuverLearning.IsManeuverSpell(w, cls, spell))
                    plan.Errors.Add(new("spells", "There are no new maneuver slots at this level."));
    }
}
