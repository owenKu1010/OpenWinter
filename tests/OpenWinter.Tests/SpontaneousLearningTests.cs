using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 自发施法职业（术士、诗人、天佑者、战法师……）在 OW 自己的界面学法术、换法术、高阶学习，不弹 PRC 的 NUI
/// （<see cref="SpontaneousLearning"/>、<see cref="SpontaneousPlanner"/>）。
/// </summary>
public class SpontaneousLearningTests
{
    const int Sorcerer = SpontaneousLearning.ClassSorcerer, Wizard = 10, Cleric = 2;

    static World Pnp() => new(TestData.Module);

    static World Classic()
    {
        var w = new World(TestData.Module);
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    const int Warmage = SpontaneousLearning.ClassWarmage, Hexblade = SpontaneousLearning.ClassHexblade, Spellthief = 300;

    static string Table(string header, IEnumerable<string> rows) => "2DA V2.0\n\n    " + header + "\n" + string.Join("\n", rows) + "\n";

    /// <summary>
    /// 测试模组不带 PRC：合成一个只有战法师（会全表、有 AL 池）和咒剑士（按表选）的世界。
    /// 战法师 1 级已知 0 环、2 级起开放 1 环；cls_spell 里 AL=1 的是高阶学习池。
    /// </summary>
    static World PrcLike()
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", ""));
        var src = new MemorySource("spontaneous fixture");
        void Set(string name, string text) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(text));
        Set("classes", Table("Label SpellCaster SpellGainTable SpellKnownTable MemorizesSpells",
            ["0 **** **** **** **** ****", $"{Hexblade} Hexblade 1 CLS_SPGN_HEXB CLS_SPKN_HEXB 0", $"{Warmage} Warmage 1 CLS_SPGN_WARMAGE CLS_SPKN_WARMAGE 0",
             $"{Spellthief} Spellthief 1 CLS_SPGN_STH CLS_SPKN_STH 0"]));
        // 盗法者（CA p.14）：4 级 1 环、7 级 2 环、10 级 3 环、13 级 4 环；没有 0 环。
        static int SthTop(int lvl) => lvl >= 13 ? 4 : lvl >= 10 ? 3 : lvl >= 7 ? 2 : lvl >= 4 ? 1 : -1;
        static string SthRow(int i) => $"{i} {i + 1} {SthTop(i + 1) + 1} " + string.Join(" ", Enumerable.Range(0, 5).Select(l => l >= 1 && l <= SthTop(i + 1) ? "1" : "****"));
        Set("cls_spgn_sth", Table("Level NumSpellLevels SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3 SpellLevel4", Enumerable.Range(0, 20).Select(SthRow)));
        Set("cls_spkn_sth", Table("Level NumSpellLevels SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3 SpellLevel4", Enumerable.Range(0, 20).Select(SthRow)));
        Set("cls_spgn_hexb", Table("Level NumSpellLevels SpellLevel0 SpellLevel1 SpellLevel2",
            Enumerable.Range(0, 20).Select(i => $"{i} {i + 1} 3 0 1 1")));
        Set("cls_spkn_hexb", Table("Level SpellLevel0 SpellLevel1 SpellLevel2",
            Enumerable.Range(0, 20).Select(i => $"{i} {i + 1} 0 1 1")));
        Set("cls_spell_hexb", Table("Label Level FeatID IPFeatID SpellID RealSpellID ReqFeat AL",
            ["0 **** **** **** **** **** **** **** ****", "1 Hex_Sleep 1 **** **** 165 165 **** 0", "2 Hex_Grease 1 **** **** 66 66 **** 0"]));
        Set("cls_spgn_warmage", Table("Level NumSpellLevels SpellLevel0 SpellLevel1",
            Enumerable.Range(0, 20).Select(i => $"{i} {i + 1} {(i == 0 ? 1 : 2)} 3 {(i == 0 ? "****" : "2")}")));
        Set("cls_spkn_warmage", Table("Level SpellLevel0 SpellLevel1",
            Enumerable.Range(0, 20).Select(i => $"{i} {i + 1} 2 {(i == 0 ? 0 : 2)}")));
        Set("cls_spell_warmage", Table("Label Level FeatID IPFeatID SpellID RealSpellID ReqFeat AL",
            ["0 **** **** **** **** **** **** **** ****",
             "1 WM_Light 0 **** **** 100 100 **** 0",
             "2 WM_Flare 0 **** **** 101 101 **** 0",
             "3 WM_Sleep 1 **** **** 165 165 **** 0",
             "4 WM_Grease 1 **** **** 66 66 **** 0",
             "5 WM_Dancing_Lights 0 **** **** 102 102 **** 1",
             "6 WM_Color_Spray 1 **** **** 24 24 **** 1"]));
        Set("spells", Table("Label Name Cleric Druid Ranger Paladin Bard Wiz_Sorc Innate",
            ["0 **** 0 **** **** **** **** **** **** ****", "24 Color_Spray 0 **** **** **** **** **** 1 1",
             "66 Grease 0 **** **** **** **** 1 1 1", "100 Light 0 0 0 **** **** 0 0 0", "101 Flare 0 **** **** **** **** 0 0 0",
             "102 Dancing_Lights 0 **** **** **** **** 0 0 0", "165 Sleep 0 **** **** **** **** 1 1 1"]));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    static Creature SorcererAt(World w, int level)
    {
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Sorcerer));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 20);
        for (int i = 1; i < level; i++) LevelAsPlayer(w, c, new LevelChoice { Class = Sorcerer });
        return c;
    }

    /// <summary>照玩家升级：包裹补齐技能/专长，法术按本级的选项挑前几个，不换法术。</summary>
    static LevelPlan LevelAsPlayer(World w, Creature c, LevelChoice choice)
    {
        var ch = PackageBuilder.Complete(w, c, choice);
        ch.Spells.Clear();
        var plan = ProgressionRules.Plan(w, c, ch, player: true);
        foreach (var pick in plan.Spells)
            foreach (var (lvl, n) in pick.PerLevel) ch.Spells[lvl] = pick.Choices[lvl].Take(n).ToList();
        plan = ProgressionRules.Plan(w, c, ch, player: true);
        Assert.True(plan.Ok, string.Join("; ", plan.Errors));
        LevelApplier.Apply(w, c, ch, plan, hitDie: ProgressionRules.HitDie(w, choice.Class));
        return plan;
    }

    [DataFact]
    public void SpontaneousCastersAreHandledButPreparedOnesAreNot()
    {
        var w = Pnp();
        Assert.True(SpontaneousLearning.Handles(w, Sorcerer));
        Assert.True(SpontaneousLearning.Handles(w, SpontaneousLearning.ClassBard));
        Assert.True(SpontaneousLearning.Handles(w, SpontaneousLearning.ClassFavouredSoul));
        Assert.False(SpontaneousLearning.Handles(w, Wizard));
        Assert.False(SpontaneousLearning.Handles(w, Cleric));
        Assert.False(SpontaneousLearning.Handles(w, -1));
        Assert.False(SpontaneousLearning.KnowsAll(w, Sorcerer));
        var prc = PrcLike();
        Assert.True(SpontaneousLearning.KnowsAll(prc, Warmage));
        Assert.True(SpontaneousLearning.Handles(prc, Hexblade));
        Assert.False(SpontaneousLearning.KnowsAll(prc, Hexblade));
    }

    /// <summary>PRC 开 prcLevelUpNui 前把职业写进 NUILevelUpSelectedClass：自发施法职业就不弹。</summary>
    [DataFact]
    public void PrcLevelUpWindowIsSuppressedForSpontaneousCasters()
    {
        var w = Pnp();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 4 });
        c.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = Sorcerer;
        Assert.True(ArchvSpellbook.SuppressesNui(w, c, ArchvSpellbook.PrcLevelUpWindowId));
        Assert.False(ArchvSpellbook.SuppressesNui(w, c, "someOtherWindow"));
        c.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = Wizard;
        Assert.False(ArchvSpellbook.SuppressesNui(w, c, ArchvSpellbook.PrcLevelUpWindowId));
    }

    [Fact]
    public void AdvancedLearningFollowsTheBooks()
    {
        int Count(int cls, int lvl) => SpontaneousLearning.AdvancedLearningCount(cls, lvl);
        Assert.Equal(new[] { 0, 0, 1, 1, 1, 1, 2 }, Enumerable.Range(1, 7).Select(l => Count(SpontaneousLearning.ClassBeguiler, l)));
        Assert.Equal(5, Count(SpontaneousLearning.ClassBeguiler, 20));
        Assert.Equal(new[] { 0, 0, 0, 1, 1, 1, 1, 2 }, Enumerable.Range(1, 8).Select(l => Count(SpontaneousLearning.ClassDreadNecromancer, l)));
        Assert.Equal(new[] { 0, 0, 1, 1, 1, 2 }, Enumerable.Range(1, 6).Select(l => Count(SpontaneousLearning.ClassWarmage, l)));
        Assert.Equal(3, Count(SpontaneousLearning.ClassWarmage, 11));
        Assert.Equal(4, Count(SpontaneousLearning.ClassWarmage, 20));
        Assert.Equal(0, Count(Sorcerer, 20));
    }

    /// <summary>战法师表里 AL=1 的行（高阶学习池）不算普通职业法术；高阶学习池跟普通表不重叠。</summary>
    [Fact]
    public void AdvancedLearningRowsStayOutOfTheClassList()
    {
        var w = PrcLike();
        Assert.Equal([100, 101], ProgressionRules.ClassSpells(w, Warmage, 0).OrderBy(x => x));
        Assert.Equal([66, 165], ProgressionRules.ClassSpells(w, Warmage, 1).OrderBy(x => x));
        Assert.Equal([(0, 102), (1, 24)], PrcSpellLists.AdvancedLearningSpells(w, Warmage).OrderBy(e => e.Level));

        // 高阶学习池：环位不超过已知的最高环、已会的不列
        var cc = new CreatureClass { Class = Warmage, Level = 1 };
        Assert.Equal([0], SpontaneousLearning.AdvancedLearningPool(w, Warmage, SpontaneousLearning.HighestKnownLevel(w, Warmage, 1), cc).Keys);
        cc.KnownSpells[1].Add(24);
        Assert.Equal([0], SpontaneousLearning.AdvancedLearningPool(w, Warmage, 1, cc).Keys);
    }

    [DataFact]
    public void PnpSwapLevelsFollowEachClass()
    {
        var w = Pnp();
        bool Can(int cls, int lvl) => SpontaneousLearning.Swap(w, cls, lvl, lvl, learnsNew: true).Can;
        Assert.Equal(new[] { 4, 6, 8, 10 }, Enumerable.Range(1, 10).Where(l => Can(Sorcerer, l)));
        Assert.Equal(new[] { 5, 8 }, Enumerable.Range(1, 10).Where(l => Can(SpontaneousLearning.ClassBard, l)));
        var prc = PrcLike();
        Assert.Equal(new[] { 12, 15, 18 }, Enumerable.Range(1, 20).Where(l => SpontaneousLearning.Swap(prc, Hexblade, l, l, true).Can));
        Assert.False(SpontaneousLearning.Swap(prc, Warmage, 6, 6, true).Can); // 会全表的不换

        // 被换的要比能施放的最高环低 2 环以上
        var (_, max4) = SpontaneousLearning.Swap(w, Sorcerer, 4, 4, true);
        Assert.Equal(ProgressionRules.MaxSpellLevel(w, Sorcerer, 4) - 2, max4);
        var (_, max12) = SpontaneousLearning.Swap(w, Sorcerer, 12, 12, true);
        Assert.Equal(ProgressionRules.MaxSpellLevel(w, Sorcerer, 12) - 2, max12);
    }

    [Fact]
    public void SpellthiefSwapsAtTwelveFifteenEighteenUnderBothRules()
    {
        // CA p.15：12 级起每 3 级（15、18）换一个，被换的比能施放的最高环低 2 环以上。新职业，经典也照书。
        var pnp = PrcLike();
        var classic = PrcLike();
        classic.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        foreach (var w in new[] { pnp, classic })
        {
            Assert.Equal(new[] { 12, 15, 18 }, Enumerable.Range(1, 20).Where(l => SpontaneousLearning.Swap(w, Spellthief, l, l, learnsNew: true).Can));
            Assert.Equal((true, 1), SpontaneousLearning.Swap(w, Spellthief, 12, 12, true)); // 最高 3 环
            Assert.Equal((true, 2), SpontaneousLearning.Swap(w, Spellthief, 15, 15, true)); // 最高 4 环
            Assert.Equal((true, 2), SpontaneousLearning.Swap(w, Spellthief, 18, 18, true));
            Assert.Equal((false, -1), SpontaneousLearning.Swap(w, Spellthief, 13, 13, true));
            Assert.Equal((12, 3, 18), SpontaneousLearning.PnpSwapRule(w, Spellthief));
        }
        Assert.Null(SpontaneousLearning.PnpSwapRule(pnp, Warmage));
        Assert.Equal((12, 3, 18), SpontaneousLearning.PnpSwapRule(pnp, Hexblade));
    }

    /// <summary>经典照 PRC：学新法术的那一级可以换一个同环的，不看等级表。</summary>
    [DataFact]
    public void ClassicSwapsOnAnyLevelThatLearnsSpells()
    {
        var w = Classic();
        Assert.Equal((true, 9), SpontaneousLearning.Swap(w, Sorcerer, 3, 3, learnsNew: true));
        Assert.Equal((false, -1), SpontaneousLearning.Swap(w, Sorcerer, 4, 4, learnsNew: false));
    }

    [Fact]
    public void ApplyAndUndoSwapKeepTheForgottenLedger()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        var c = new Creature();
        var cc = new CreatureClass { Class = Sorcerer, Level = 4 };
        c.Classes.Add(cc);
        cc.KnownSpells[1].AddRange([100, 101]);

        Assert.Equal(-1, SpontaneousLearning.ApplySwap(w, c, Sorcerer, 999, 102)); // 不认识
        Assert.Equal(-1, SpontaneousLearning.ApplySwap(w, c, Sorcerer, 100, 101)); // 已经会
        Assert.Equal(1, SpontaneousLearning.ApplySwap(w, c, Sorcerer, 100, 102));
        Assert.Equal([101, 102], cc.KnownSpells[1]);
        Assert.True(SpontaneousLearning.IsForgotten(c, Sorcerer, 100));

        SpontaneousLearning.UndoSwap(c, Sorcerer, 1, 100, 102);
        Assert.Equal([101, 100], cc.KnownSpells[1]);
        Assert.False(SpontaneousLearning.IsForgotten(c, Sorcerer, 100));
    }

    /// <summary>刷新法术书不能再把术士学的法术清掉（以前 PRC 职业一律换成 PRC 数组的内容）。</summary>
    [DataFact]
    public void RefreshKnownKeepsSpellsLearntInOurUi()
    {
        var w = Pnp();
        var c = SorcererAt(w, 3);
        var sorc = c.Classes.Single(k => k.Class == Sorcerer);
        var before = sorc.KnownSpells.Select(l => l.OrderBy(x => x).ToList()).ToList();
        Assert.NotEmpty(before[0]);
        PrcSpellLists.RefreshKnown(w, c);
        for (int l = 0; l < 10; l++) Assert.Equal(before[l], sorc.KnownSpells[l].OrderBy(x => x));
    }

    /// <summary>
    /// 旧存档：PRC NUI 给自发施法新法术书学的法术存在 Spellbook&lt;职业&gt; 持久数组（值是 cls_spell 行号），
    /// 要读得出来；超出个数的残留条目不算。
    /// </summary>
    [Fact]
    public void PrcSpontaneousArrayIsReadForOldSaves()
    {
        var w = PrcLike();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Hexblade, Level = 4 });
        c.Locals.Strings[$"Spellbook{Hexblade}"] = "1";
        c.Locals.Strings[$"Spellbook{Hexblade}_0"] = "2";
        c.Locals.Strings[$"Spellbook{Hexblade}_1"] = "1"; // 个数是 1：这条是残留
        Assert.Equal(new[] { (1, 66) }, PrcSpellLists.Known(w, c, Hexblade).ToArray());
    }

    /// <summary>会全表的：开放的环整环学会；换掉（忘记）的不再补回；AL 池不自动学。</summary>
    [Fact]
    public void KnowsAllFillsOpenLevelsButNotForgottenSpells()
    {
        var w = PrcLike();
        var c = new Creature();
        var cc = new CreatureClass { Class = Warmage, Level = 1 };
        c.Classes.Add(cc);
        c.Locals.Ints[SpontaneousLearning.ForgottenLocal(Warmage, 101)] = 1;
        Assert.Equal(1, SpontaneousLearning.FillKnowsAll(w, c, cc));
        Assert.Equal([100], cc.KnownSpells[0]);
        Assert.Empty(cc.KnownSpells[1]); // 1 级还没开放 1 环
        cc.Level = 2;
        Assert.Equal(2, SpontaneousLearning.FillKnowsAll(w, c, cc));
        Assert.Equal([66, 165], cc.KnownSpells[1].OrderBy(x => x));
        Assert.DoesNotContain(24, cc.KnownSpells[1]);
    }

    [Fact]
    public void SwapChoiceSurvivesJson()
    {
        var ch = new LevelChoice { Class = Sorcerer, SpellSwapForget = 12, SpellSwapLearn = 34 };
        var back = LevelChoice.FromJson(JsonSerializer.SerializeToElement(ch.ToJson()));
        Assert.Equal(12, back.SpellSwapForget);
        Assert.Equal(34, back.SpellSwapLearn);
        var none = LevelChoice.FromJson(JsonSerializer.SerializeToElement(new LevelChoice { Class = Sorcerer }.ToJson()));
        Assert.Equal(-1, none.SpellSwapForget);
        Assert.Equal(-1, none.SpellSwapLearn);
    }

    /// <summary>
    /// PnP 术士 4 级：可以把一个 0 环（最高能施放 2 环，低 2 环）换成别的；存档重读合法；降级把换的撤回。
    /// </summary>
    [DataFact]
    public void SorcererFourSwapsACantripAndUndoesItOnDelevel()
    {
        var w = Pnp();
        var c = SorcererAt(w, 3);
        var sorc = c.Classes.Single(k => k.Class == Sorcerer);

        var ch = PackageBuilder.Complete(w, c, new LevelChoice { Class = Sorcerer });
        ch.Spells.Clear();
        var plan = ProgressionRules.Plan(w, c, ch, player: true);
        foreach (var (lvl, n) in plan.Spells.Single().PerLevel) ch.Spells[lvl] = plan.Spells[0].Choices[lvl].Take(n).ToList();
        plan = ProgressionRules.Plan(w, c, ch, player: true);
        Assert.True(plan.Ok, string.Join("; ", plan.Errors));
        Assert.True(plan.CanSwapSpells);
        Assert.Equal(Sorcerer, plan.SpellSwapClass);
        Assert.Equal(0, plan.SpellSwapMaxLevel);
        Assert.All(plan.SwappableSpells, k => Assert.Equal(0, k.Level));

        // 换成不同环的、或只填一半：拒绝
        int forget = sorc.KnownSpells[0][0];
        ch.SpellSwapForget = forget;
        Assert.Contains(ProgressionRules.Plan(w, c, ch, player: true).Errors, e => e.Code == "spell-swap");
        ch.SpellSwapLearn = ProgressionRules.ClassSpells(w, Sorcerer, 1).First(sp => !sorc.KnownSpells[1].Contains(sp));
        Assert.Contains(ProgressionRules.Plan(w, c, ch, player: true).Errors, e => e.Code == "spell-swap");

        int learn = plan.SwapChoices[0].First();
        Assert.DoesNotContain(learn, ch.Spells.GetValueOrDefault(0) ?? []);
        ch.SpellSwapLearn = learn;
        plan = ProgressionRules.Plan(w, c, ch, player: true);
        Assert.True(plan.Ok, string.Join("; ", plan.Errors));
        LevelApplier.Apply(w, c, ch, plan, hitDie: 4);
        Assert.Equal(4, sorc.Level);
        Assert.DoesNotContain(forget, sorc.KnownSpells[0]);
        Assert.Contains(learn, sorc.KnownSpells[0]);
        Assert.True(SpontaneousLearning.IsForgotten(c, Sorcerer, forget));

        // 刷新法术书不会把忘掉的合并回来
        PrcSpellLists.RefreshKnown(w, c);
        Assert.DoesNotContain(forget, sorc.KnownSpells[0]);

        // 存档重读：同样的已知法术，仍然合法
        var bic = Gff.Read(Gff.Write(ObjectSerializer.CreatureGff(w, c, 0xFFFFFFFF, asCharacter: true), "BIC "));
        var again = w.Creatures.FromTemplate(bic.DeepClone());
        var sorc2 = again.Classes.Single(k => k.Class == Sorcerer);
        Assert.Equal(sorc.KnownSpells[0].OrderBy(x => x), sorc2.KnownSpells[0].OrderBy(x => x));
        Assert.True(SpontaneousLearning.IsForgotten(again, Sorcerer, forget));
        var elc = LegalCharacterCheck.Check(w, bic);
        var last = bic.GetList("LvlStatList")[^1]; // GFF 欄位名最多 16 字：存檔後還讀得到
        Assert.Equal(forget, (int)last.GetInt("OwSpSwapForget", -1));
        Assert.True(elc.Count == 0, string.Join("; ", elc));

        // 降级：换的撤回、本级学的拿掉
        Assert.True(CreatureRules.RemoveLastLevel(w, c));
        Assert.Equal(3, sorc.Level);
        Assert.Contains(forget, sorc.KnownSpells[0]);
        Assert.DoesNotContain(learn, sorc.KnownSpells[0]);
        Assert.False(SpontaneousLearning.IsForgotten(c, Sorcerer, forget));
    }

    /// <summary>PnP 术士 3 级没有换法术；经典 3 级有新法术就能换。</summary>
    [DataFact]
    public void SwapOfferDependsOnTheRules()
    {
        var pnp = Pnp();
        var c = SorcererAt(pnp, 2);
        var plan = ProgressionRules.Plan(pnp, c, PackageBuilder.Complete(pnp, c, new LevelChoice { Class = Sorcerer }), player: true);
        Assert.False(plan.CanSwapSpells);

        var classic = Classic();
        var d = SorcererAt(classic, 2);
        var ch = PackageBuilder.Complete(classic, d, new LevelChoice { Class = Sorcerer });
        var plan2 = ProgressionRules.Plan(classic, d, ch, player: true);
        Assert.Equal(plan2.Spells.Single().PerLevel.Values.Sum() > 0, plan2.CanSwapSpells);
    }
}
