using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// 自发施法职业这一级学什么（见 <see cref="SpontaneousLearning"/>）：
/// <list type="bullet">
/// <item>升的就是自发施法职业：已知法术表按<b>施法者等级</b>的差（PnP：进阶职业推高过的也算；经典：只看本职等级）逐环选；会全表的整环自动学会，
/// 外加高阶学习从 AL 池任选（<see cref="SpellPick.AnyLevel"/>）。</item>
/// <item>（只限 PnP）升的是推高某个自发施法职业施法者等级的进阶职业：同样按差逐环选，学进那个本职（<see cref="SpellPick.LearnInto"/>）。</item>
/// <item>换法术：<see cref="LevelChoice.SpellSwapForget"/> / <see cref="LevelChoice.SpellSwapLearn"/>。</item>
/// </list>
/// 返回 false 表示这一级跟自发施法无关（交回原来的流程）。
/// </summary>
static class SpontaneousPlanner
{
    public static bool Plan(World w, Creature before, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        int cls = ch.Class;
        int target;
        // A dragon's Hit Dice raise its innate casting (ForkExtraCasterLevels): once it has levels in its sorcerer
        // class, that class learns the new spells known as the age comes, not the racial row.
        if (cls == ForkExtraCasterLevels.DragonRow && ForkExtraCasterLevels.DragonClass(w, s) is var innate && innate != cls
            && CreatureRules.ClassLevel(s, innate) > 0 && SpontaneousLearning.Handles(w, innate)) target = innate;
        else if (SpontaneousLearning.Handles(w, cls)) target = cls;
        else if (w.ClassicRules) return false; // 经典（同原版 NWN）：进阶职业只加法术位，不加已知法术
        else
        {
            // 进阶职业推高了哪个自发施法职业（每次只认一个；PRC 的 _SPELLCASTING_ 专长也只选一个）
            target = s.Classes.Where(k => k.Class != cls && SpontaneousLearning.Handles(w, k.Class))
                .Select(k => k.Class)
                .FirstOrDefault(k => CreatureRules.CasterLevel(w, s, k) > CreatureRules.CasterLevel(w, before, k), -1);
            if (target < 0) return false;
        }
        var into = target == cls ? cc : s.Classes.First(k => k.Class == target);
        // PnP（3.5 / PRC 新法术书）：已知法术按施法者等级（进阶职业推高的也算）；
        // 经典（原版 NWN，parity prestige_casting）：按本职的职业等级。
        int casterBefore = w.ClassicRules ? into.Level - 1 : CreatureRules.CasterLevel(w, before, target);
        // A pure dragon's racial row counts Hit Dice, not sorcerer levels: what it knows follows its age (CasterLevel), never its Hit Dice (OwnLevels is 0 for it).
        int casterAfter = w.ClassicRules ? into.Level : Math.Max(ForkExtraCasterLevels.OwnLevels(w, s, target), CreatureRules.CasterLevel(w, s, target));

        var pick = new SpellPick { Class = cls, LearnInto = target == cls ? -1 : target };
        bool knowsAll = SpontaneousLearning.KnowsAll(w, target);
        bool listLost = target == cls && !w.ClassicRules && into.KnownSpells.All(k => k.Count == 0);
        for (int lvl = 0; lvl < 10; lvl++)
        {
            int now = ProgressionRules.KnownCount(w, target, casterAfter, lvl, s);
            if (knowsAll)
            {
                if (now <= 0) continue;
                var all = ProgressionRules.ClassSpells(w, target, lvl).Where(sp => !into.KnownSpells[lvl].Contains(sp)).ToList();
                if (all.Count > 0) pick.Granted[lvl] = all;
                continue;
            }
            // One whose whole list was lost (an earlier version emptied it when the spellbook opened, and the save kept it empty) learns what the table gave up to the level before as well.
            int given = ProgressionRules.KnownCount(w, target, casterBefore, lvl, s);
            int need = now - (listLost ? Math.Min(given, into.KnownSpells[lvl].Count) : given);
            // Request 717: the known domain's spell of a level the class has come to, over the table's number.
            if (now > 0 && ForkSpellLists.KnownDomainSpell(w, s, target, lvl) is >= 0 and var domainSpell && !into.KnownSpells[lvl].Contains(domainSpell))
                pick.Granted[lvl] = new() { domainSpell };
            // Requests 554 and 716: the sect's spell is learnt without a choice and takes one of the known places.
            if (need > 0 && Spells.ForkElementCaster.SectSpell(w, s, target, lvl) is >= 0 and var sectSpell && !into.KnownSpells[lvl].Contains(sectSpell)
                && !(pick.Granted.GetValueOrDefault(lvl)?.Contains(sectSpell) ?? false))
            {
                if (!pick.Granted.TryGetValue(lvl, out var gl)) pick.Granted[lvl] = gl = new();
                gl.Add(sectSpell);
                need--;
            }
            if (need <= 0) continue;
            var options = CreatureRules.ClassSpellsFor(w, s, target, lvl)
                .Where(sp => !into.KnownSpells[lvl].Contains(sp) && !(pick.Granted.GetValueOrDefault(lvl)?.Contains(sp) ?? false) && ForkSchools.MayLearn(w, s, target, sp)).Distinct().ToList();
            // Once the picks left are only the ones the preferred element still asks for, nothing else is offered (while the list has that many).
            if (Spells.ForkElementCaster.Shortfall(w, s, target, casterAfter, lvl, into.KnownSpells[lvl]) is > 0 and var lack && lack >= need)
            {
                string pref = Spells.ForkElementCaster.Preferred(s, target);
                var ofElement = options.Where(sp => Spells.ForkElementCaster.ElementOf(w, sp) == pref).ToList();
                if (ofElement.Count >= need) options = ofElement;
            }
            if (options.Count == 0) continue;
            pick.PerLevel[lvl] = Math.Min(need, options.Count);
            pick.Choices[lvl] = options;
        }
        if (knowsAll && target == cls)
        {
            // 高阶学习：按本职等级（原书 / PRC 都按职业等级），从 AL 池选，环位不超过已知的最高环。
            int gain = SpontaneousLearning.AdvancedLearningCount(target, cc.Level) - SpontaneousLearning.AdvancedLearningCount(target, cc.Level - 1);
            if (gain > 0)
            {
                int max = SpontaneousLearning.HighestKnownLevel(w, target, casterAfter);
                var pool = SpontaneousLearning.AdvancedLearningPool(w, target, max, into);
                int available = pool.Values.Sum(l => l.Count);
                if (available > 0)
                {
                    foreach (var (lvl, list) in pool) pick.Choices[lvl] = list;
                    pick.AnyLevel = Math.Min(gain, available);
                    pick.AdvancedLearning = true;
                    pick.MaxLevel = max;
                }
            }
        }

        bool learnsNew = pick.PerLevel.Values.Any(n => n > 0);
        // PnP：换法术按本职的职业等级算（「升到术士 4 级时」），进阶职业的等级不给；经典照 PRC，有新法术就能换。
        var (canSwap, swapMax) = target == cls || !w.Pnp(PnpRule.SpellSwap)
            ? SpontaneousLearning.Swap(w, target, into.Level, casterAfter, learnsNew)
            : (false, -1);

        if (pick.PerLevel.Count == 0 && pick.AnyLevel == 0 && pick.Granted.Count == 0 && !canSwap)
        {
            if (target != cls && !CreatureRules.IsSpellCaster(w, cls)) { Reject(w, ch, plan); return true; }
            if (target != cls) return false;
            Reject(w, ch, plan);
            return true;
        }
        if (pick.PerLevel.Count > 0 || pick.AnyLevel > 0 || pick.Granted.Count > 0) plan.Spells.Add(pick);

        // 已知法术（换之前、本级新学之前）：换法术只能换已经会的
        var knownBefore = new List<(int Spell, int Level)>();
        for (int lvl = 0; lvl < 10; lvl++) foreach (int sp in into.KnownSpells[lvl]) knownBefore.Add((sp, lvl));

        // 校验本级的选择
        int anyPicked = 0;
        var seen = new HashSet<int>();
        foreach (var (lvl, list) in ch.Spells)
        {
            var options = pick.Choices.GetValueOrDefault(lvl) ?? new List<int>();
            foreach (var sp in list)
            {
                if (!seen.Add(sp)) { plan.Errors.Add(new("spells", $"{ProgressionRules.SpellName(w, sp)} chosen twice.")); continue; }
                if (!options.Contains(sp)) plan.Errors.Add(new("spells", $"{ProgressionRules.SpellName(w, sp)} can't be learnt as a level {lvl} spell now."));
            }
            if (pick.AnyLevel > 0) anyPicked += list.Count;
            else if (list.Count > pick.PerLevel.GetValueOrDefault(lvl)) plan.Errors.Add(new("spells", $"Too many level {lvl} spells: {pick.PerLevel.GetValueOrDefault(lvl)} can be learnt."));
            into.KnownSpells[lvl].AddRange(list.Where(sp => options.Contains(sp) && !into.KnownSpells[lvl].Contains(sp)));
        }
        foreach (var (lvl, n) in pick.PerLevel)
        {
            int got = ch.Spells.GetValueOrDefault(lvl)?.Count ?? 0;
            if (got < n) plan.Errors.Add(new("spells", $"Choose {n - got} more level {lvl} spell(s)."));
        }
        // The preferred element (request 554), asked only where a pick of this level could have been one of it.
        foreach (var (lvl, n) in pick.PerLevel)
        {
            string pref = Spells.ForkElementCaster.Preferred(s, target);
            if (Spells.ForkElementCaster.Shortfall(w, s, target, casterAfter, lvl, into.KnownSpells[lvl]) is > 0 and var short_
                && Math.Min(short_, Math.Min(
                    (ch.Spells.GetValueOrDefault(lvl) ?? []).Count(sp => Spells.ForkElementCaster.ElementOf(w, sp) != pref),
                    (pick.Choices.GetValueOrDefault(lvl) ?? []).Count(sp => !into.KnownSpells[lvl].Contains(sp) && Spells.ForkElementCaster.ElementOf(w, sp) == pref))) is > 0 and var lack)
                plan.Errors.Add(new("spells", $"Level {lvl} spells: {lack} more of your preferred element are needed."));
        }
        if (pick.AnyLevel > 0 && anyPicked != pick.AnyLevel)
            plan.Errors.Add(new("spells", anyPicked < pick.AnyLevel ? $"Choose {pick.AnyLevel - anyPicked} more Advanced Learning spell(s)." : $"Only {pick.AnyLevel} Advanced Learning spell(s) can be learnt."));
        foreach (var (lvl, list) in pick.Granted) into.KnownSpells[lvl].AddRange(list);

        // 换法术
        if (canSwap)
        {
            plan.SpellSwapClass = target;
            plan.SpellSwapMaxLevel = swapMax;
            foreach (var k in knownBefore.Where(k => k.Level <= swapMax)) plan.SwappableSpells.Add(k);
            for (int lvl = 0; lvl <= swapMax; lvl++)
            {
                if (!plan.SwappableSpells.Any(k => k.Level == lvl)) continue;
                var options = CreatureRules.ClassSpellsFor(w, s, target, lvl)
                    .Where(sp => !into.KnownSpells[lvl].Contains(sp) && ForkSchools.MayLearn(w, s, target, sp)).Distinct().ToList();
                if (options.Count > 0) plan.SwapChoices[lvl] = options;
            }
            plan.CanSwapSpells = plan.SwapChoices.Count > 0;
        }
        if (ch.SpellSwapForget >= 0 || ch.SpellSwapLearn >= 0)
        {
            if (!plan.CanSwapSpells) plan.Errors.Add(new("spell-swap", "No known spell can be exchanged at this level."));
            else if (ch.SpellSwapForget < 0 || ch.SpellSwapLearn < 0) plan.Errors.Add(new("spell-swap", "Choose both the spell to forget and the spell to learn."));
            else
            {
                var forget = plan.SwappableSpells.FirstOrDefault(k => k.Spell == ch.SpellSwapForget, (Spell: -1, Level: -1));
                if (forget.Spell < 0) plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapForget)} can't be exchanged now."));
                else if (plan.SwapChoices.GetValueOrDefault(forget.Level)?.Contains(ch.SpellSwapLearn) != true)
                    plan.Errors.Add(new("spell-swap", $"{ProgressionRules.SpellName(w, ch.SpellSwapLearn)} can't replace a level {forget.Level} spell."));
                else
                {
                    into.KnownSpells[forget.Level].Remove(forget.Spell);
                    into.KnownSpells[forget.Level].Add(ch.SpellSwapLearn);
                }
            }
        }
        return true;
    }

    static void Reject(World w, LevelChoice ch, LevelPlan plan)
    {
        if (ch.Spells.Values.Any(l => l.Count > 0)) plan.Errors.Add(new("spells", "No new spells are learnt at this level."));
        if (ch.SpellSwapForget >= 0 || ch.SpellSwapLearn >= 0) plan.Errors.Add(new("spell-swap", "No known spell can be exchanged at this level."));
    }
}
