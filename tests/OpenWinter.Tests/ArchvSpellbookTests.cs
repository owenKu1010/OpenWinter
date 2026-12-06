using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PRC's <c>cls_spell_archv</c> is not a flat "spells the Archivist can pick" table. AL=0 is the normal
/// list; AL=1 is the Advanced Learning pool, which mixes in pure arcane spells (Color Spray, Acid Storm,
/// ...). The port must honor both the AL column (normal picks) and PRC's GetIsDivineSpell rule (scribing),
/// otherwise every AL=1 row shows up as a normal level-up choice.
/// </summary>
public class ArchvSpellbookTests
{
    const string SpellsText = """
2DA V2.0

    Label Name Cleric Druid Ranger Paladin Bard Wiz_Sorc Innate
0   **** 0 **** **** **** **** **** **** ****
3   Barkskin 0 **** 2 2 **** **** **** 2
6   Bless 0 1 **** **** **** **** **** 1
24  Color_Spray 0 **** **** **** **** **** 1 1
66  Grease 0 **** 1 1 **** 1 1 1
100 Light 0 0 0 **** **** 0 0 0
165 Sleep 0 **** 1 2 **** 1 1 1
3106 Acid_Storm 0 **** **** **** **** **** 6 6
20000 PRC_Only 0 **** **** **** **** **** **** 1
""";

    const string ArchvText = """
2DA V2.0

    Label Level FeatID IPFeatID SpellID RealSpellID ReqFeat AL
0   ****  ****  **** **** **** **** **** ****
1   Archivist_Bless 1 **** **** 9001 6 **** 0
2   Archivist_Light 0 **** **** 9002 100 **** 0
3   Archivist_Color_Spray 1 **** **** 9003 24 **** 1
4   Archivist_Barkskin 2 **** **** 9004 3 **** 1
5   Archivist_Extended_Barkskin 3 12 **** 9005 3 12 1
6   Archivist_Grease 1 **** **** 9006 66 **** 1
7   Archivist_Sleep 1 **** **** 9007 165 **** 1
8   Archivist_Acid_Storm 6 **** **** 9008 3106 **** 1
9   Archivist_PRC_Only 1 **** **** 9009 20000 **** 1
""";

    static readonly TwoDA Spells = TwoDA.Parse(SparseRows.Dense(Encoding.UTF8.GetBytes(SpellsText)));
    static readonly TwoDA Archv = TwoDA.Parse(SparseRows.Dense(Encoding.UTF8.GetBytes(ArchvText)));

    [Fact]
    public void ArcaneOnlyAdvancedLearningSpellsAreNotInTheCatalog()
    {
        var (catalog, stats) = ArchvSpellbook.BuildCatalog(Archv, Spells);

        // 纯奥术：彩喷、酸雨暴
        Assert.False(catalog.ContainsKey(24));
        Assert.False(catalog.ContainsKey(3106));
        // 神术；双表（睡眠有德鲁伊环）与 PRC 自造（没有职业列）都保留
        Assert.True(catalog.ContainsKey(6));
        Assert.True(catalog.ContainsKey(100));
        Assert.True(catalog.ContainsKey(3));
        Assert.True(catalog.ContainsKey(66));
        Assert.True(catalog.ContainsKey(165));
        Assert.True(catalog.ContainsKey(20000));

        Assert.Equal(6, catalog.Count);
        Assert.Equal(6, stats.Spells);
        Assert.Equal(2, stats.Normal);
        Assert.Equal(4, stats.Advanced);
        Assert.Equal(2, stats.DroppedArcane);
        Assert.Equal(2, stats.DroppedArcaneSpells);
    }

    [Fact]
    public void MetamagicVariantsCollapseOntoTheBaseRow()
    {
        var (catalog, _) = ArchvSpellbook.BuildCatalog(Archv, Spells);
        var barkskin = catalog[3];
        Assert.Equal(2, barkskin.Level);
        Assert.Equal(-1, barkskin.RequiredFeat);
        Assert.True(barkskin.AdvancedLearning);
    }

    [Fact]
    public void NormalPicksUseOnlyAlZero()
    {
        var (catalog, _) = ArchvSpellbook.BuildCatalog(Archv, Spells);

        Assert.Equal(new[] { 6 }, ArchvSpellbook.NormalSpellsOfLevel(catalog, 1).ToArray());
        Assert.Equal(new[] { 100 }, ArchvSpellbook.NormalSpellsOfLevel(catalog, 0).ToArray());
        Assert.Empty(ArchvSpellbook.NormalSpellsOfLevel(catalog, 2)); // 树肤是 AL=1
        Assert.DoesNotContain(24, ArchvSpellbook.NormalSpellsOfLevel(catalog, 1));
    }

    [Fact]
    public void PRCDivineAndArcaneDefinitions()
    {
        Assert.True(PrcSpellLists.IsDivineSpell(Spells, 6));
        Assert.False(PrcSpellLists.IsArcaneSpell(Spells, 6));
        Assert.True(PrcSpellLists.IsArcaneSpell(Spells, 24));
        Assert.False(PrcSpellLists.IsDivineSpell(Spells, 24));
        Assert.True(PrcSpellLists.IsDivineSpell(Spells, 66));  // 德鲁伊 / 游侠
        Assert.True(PrcSpellLists.IsArcaneSpell(Spells, 66));  // 同时也在奥术表
    }

    [Fact]
    public void TableReaderCarriesTheAdvancedLearningFlag()
    {
        var rows = PrcSpellLists.ReadTable(Archv);
        Assert.False(rows[1].AdvancedLearning); // 祝福
        Assert.True(rows[3].AdvancedLearning);  // 彩喷
        Assert.True(rows[4].AdvancedLearning);  // 树肤
    }

    [Fact]
    public void ArchivistStillCountsAsASpellbookClass()
    {
        var world = SyntheticWorld();

        // 修复牧师误判时不能把卷宗一起修掉：卷宗没有 SpellbookRestricted=1，
        // 靠自己的 cls_spell_archv + 逐个学，仍然必须是法术书职业。
        Assert.True(ProgressionRules.HasSpellbook(world, ArchvSpellbook.ClassArchivist));
    }

    /// <summary>升级路径（ProgressionRules.ClassSpells）不能再从 AL=1 池里取候选。</summary>
    [Fact]
    public void LevelUpChoicesComeFromTheNormalTable()
    {
        var world = SyntheticWorld();

        var level1 = ProgressionRules.ClassSpells(world, ArchvSpellbook.ClassArchivist, 1).ToList();
        Assert.Contains(6, level1);
        Assert.DoesNotContain(24, level1); // 彩喷
        Assert.DoesNotContain(3, level1);  // 树肤（AL=1，抄卷轴可学，升级不出现）

        var level2 = ProgressionRules.ClassSpells(world, ArchvSpellbook.ClassArchivist, 2).ToList();
        Assert.Empty(level2);

        Assert.Equal(2, ArchvSpellbook.Statistics(world).DroppedArcane);
    }

    /// <summary>抄录 DC 跟 PRC 脚本走：先 spells.Cleric，空/0 再取 Innate，不是卷宗目录的环。</summary>
    [Fact]
    public void LoreDcUsesClericThenInnate()
    {
        var world = SyntheticWorld();
        Assert.Equal(16, ArchvSpellbook.LoreDc(world, 6));   // 祝福：Cleric 1
        Assert.Equal(17, ArchvSpellbook.LoreDc(world, 3));   // 树肤：Cleric 空，Innate 2
        Assert.Equal(16, ArchvSpellbook.LoreDc(world, 24));  // 彩喷：Cleric 空，Innate 1
    }

    /// <summary>旧存档里被 bug 写进书的纯奥术，刷新法术书时清掉。</summary>
    [Fact]
    public void RefreshKnownDropsArcaneSpellsLearnedByTheOldBug()
    {
        var world = SyntheticWorld();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = ArchvSpellbook.ClassArchivist, Level = 3 });
        c.Classes[0].KnownSpells[1].Add(24); // 彩喷
        c.Classes[0].KnownSpells[1].Add(6);  // 祝福

        PrcSpellLists.RefreshKnown(world, c);

        Assert.DoesNotContain(24, c.Classes[0].KnownSpells[1]);
        Assert.Contains(6, c.Classes[0].KnownSpells[1]);
    }

    /// <summary>便利性 mod：升级取整张表，但抄录仍只认神术目录。</summary>
    [Fact]
    public void AllSpellsModExpandsLevelUpButNotScribing()
    {
        var world = SyntheticWorld();
        Assert.DoesNotContain(24, ArchvSpellbook.LevelUpSpellsOfLevel(world, 1));
        Assert.DoesNotContain(3, ArchvSpellbook.LevelUpSpellsOfLevel(world, 2));

        world.ArchvAllSpells = true;
        Assert.Contains(24, ArchvSpellbook.LevelUpSpellsOfLevel(world, 1)); // 彩喷
        Assert.Contains(3, ArchvSpellbook.LevelUpSpellsOfLevel(world, 2));  // 树肤（AL=1）
        Assert.NotNull(ArchvSpellbook.LevelUpFind(world, 24));
        Assert.Null(ArchvSpellbook.Find(world, 24));                        // 抄录仍拒绝
        Assert.Contains(24, ProgressionRules.ClassSpells(world, ArchvSpellbook.ClassArchivist, 1));
    }

    /// <summary>
    /// A bard or sorcerer learns its spells at the native level-up, so they are in the class's own known
    /// list and not in PRC's arrays. Opening the spellbook must not empty that list.
    /// </summary>
    [Fact]
    public void RefreshKnownKeepsSpellsLearntAtLevelUpByAKnownTableClass()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("bard fixture");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label SpellGainTable SpellKnownTable
0   **** **** ****
1   Bard CLS_SPGN_BARD CLS_SPKN_BARD
"""));
        source.Set(ResKey.Of("cls_spell_bard", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Level FeatID IPFeatID SpellID RealSpellID ReqFeat
0   ****  ****  **** **** **** **** ****
1   Bard_Light 0 **** **** 9002 100 ****
2   Bard_Grease 1 **** **** 9006 66 ****
3   Bard_Sleep 1 **** **** 9007 165 ****
"""));
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(SpellsText));
        SparseRows.Densify(source);
        rm.Add(source);
        var world = new World(rm);
        Assert.True(PrcSpellLists.Exists(world, 1));
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 1, Level = 2 });
        c.Classes[0].KnownSpells[0].Add(100);
        c.Classes[0].KnownSpells[1].Add(66);
        c.Locals.Ints["Spellbook_Known_1_1_0"] = 165; // 另由 PRC 学到的照样并进来

        PrcSpellLists.RefreshKnown(world, c);

        Assert.Contains(100, c.Classes[0].KnownSpells[0]);
        Assert.Contains(66, c.Classes[0].KnownSpells[1]);
        Assert.Contains(165, c.Classes[0].KnownSpells[1]);
    }

    static World SyntheticWorld()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("archv fixture");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label SpellGainTable SpellKnownTable
0   **** **** ****
190 Archivist CLS_SPGN_ARCHV ****
"""));
        source.Set(ResKey.Of("cls_spell_archv", ResType.TwoDA), Encoding.UTF8.GetBytes(ArchvText));
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(SpellsText));
        SparseRows.Densify(source);
        rm.Add(source);
        return new World(rm);
    }
}
