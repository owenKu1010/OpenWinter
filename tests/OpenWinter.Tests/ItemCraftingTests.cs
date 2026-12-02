using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Magic item creation: the 3.5 price tables (DMG pp.286-287) and the classic (HotU) differences.</summary>
public class ItemCraftingTests
{
    [Theory]
    [InlineData(0, 1, 25)]      // 0 level counts half: 12.5 -> 25 per two... checked below by decimal
    public void Placeholder(int sl, int cl, int _) => Assert.True(sl >= 0 && cl >= 1);

    [Theory]
    [InlineData(CraftKind.Potion, 1, 1, 50)]
    [InlineData(CraftKind.Potion, 2, 3, 300)]
    [InlineData(CraftKind.Potion, 3, 5, 750)]
    [InlineData(CraftKind.Scroll, 3, 5, 375)]
    [InlineData(CraftKind.Scroll, 9, 17, 3825)]
    [InlineData(CraftKind.Wand, 1, 1, 750)]
    [InlineData(CraftKind.Wand, 4, 7, 21000)]
    public void SpellItemPricesMatchTheDmgTables(CraftKind kind, int sl, int cl, int price) =>
        Assert.Equal(price, ItemCrafting.SpellMarketPrice(kind, sl, cl));

    [Fact]
    public void ZeroLevelSpellsCountHalf()
    {
        Assert.Equal(12.5m, ItemCrafting.SpellMarketPrice(CraftKind.Scroll, 0, 1));
        Assert.Equal(25m, ItemCrafting.SpellMarketPrice(CraftKind.Potion, 0, 1));
        Assert.Equal(375m, ItemCrafting.SpellMarketPrice(CraftKind.Wand, 0, 1));
    }

    [Fact]
    public void ComponentGoldIsFiftyTimesForAWand() =>
        Assert.Equal(750m + 50 * 100, ItemCrafting.SpellMarketPrice(CraftKind.Wand, 1, 1, componentGold: 100));

    [Fact]
    public void TabletopCostsHalfGoldAndAFiftiethOfXp()
    {
        var q = ItemCrafting.Cost(750m, ItemCrafting.Tabletop, oneDay: true);       // 3rd-level potion at its minimum caster level
        Assert.Equal((375, 30, 1), (q.Gold, q.Xp, q.Days));
        var big = ItemCrafting.Cost(3825m, ItemCrafting.Tabletop);                  // 9th-level scroll: 1912.5 gp + 153 XP
        Assert.Equal((1913, 153, 4), (big.Gold, big.Xp, big.Days));
        Assert.Equal(1, ItemCrafting.Cost(12.5m, ItemCrafting.Tabletop).Xp);        // the 0-level scroll's 1 XP
    }

    [Fact]
    public void WandOf4thLevelCosts10500GoldAnd840Xp()
    {
        var q = ItemCrafting.Cost(21000m, ItemCrafting.Tabletop);
        Assert.Equal((10500, 840, 21), (q.Gold, q.Xp, q.Days));
    }

    [Fact]
    public void ClassicPaysTheWholePriceAndNoTime()
    {
        var q = ItemCrafting.Cost(750m, ItemCrafting.Classic);
        Assert.Equal((750, 30, 0), (q.Gold, q.Xp, q.Days));
    }

    [Fact]
    public void SwitchesTurnCostsOff()
    {
        var s = ItemCrafting.Tabletop with { SpendXp = false, TakesTime = false, GoldPercent = 100 };
        var q = ItemCrafting.Cost(1000m, s);
        Assert.Equal((1000, 0, 0), (q.Gold, q.Xp, q.Days));
    }

    [Fact]
    public void StaffPricesTheDearestSpellInFull()
    {
        Assert.Equal(375m * 3 * 8, ItemCrafting.StaffMarketPrice([3], 8));
        // a 3rd and a 1st at caster level 8: 9000 + 75% of 3000
        Assert.Equal(9000m + 0.75m * 3000m, ItemCrafting.StaffMarketPrice([1, 3], 8));
    }

    [Fact]
    public void EnhancementBonusPricesAndCasterLevel()
    {
        Assert.Equal(8000m, ItemCrafting.EnhancementPrice(true, 2));
        Assert.Equal(9000m, ItemCrafting.EnhancementPrice(false, 3));
        Assert.Equal(9, ItemCrafting.EnhancementCasterLevel(3));
    }

    [Fact]
    public void SimilarAbilitiesDiscount() =>
        Assert.Equal(1000m + 0.75m * 800m + 0.5m * 400m, ItemCrafting.SimilarAbilities([400m, 1000m, 800m]));

    [Fact]
    public void ClassicWandChargesAreClassLevelsPlusD20()
    {
        Assert.Equal(50, ItemCrafting.WandCharges(ItemCrafting.Tabletop, 9, 5));
        Assert.Equal(14, ItemCrafting.WandCharges(ItemCrafting.Classic, 9, 5));
        Assert.Equal(15, ItemCrafting.WandCharges(ItemCrafting.Classic, 0, 5));
    }

    static ItemCrafting.Maker Maker(bool feat = true, int cl = 12, int gold = 100000, int xp = 100000, int floor = 0, params int[] feats) =>
        new(feat, cl, gold, xp, floor, feats);

    [Fact]
    public void TabletopAsksForFeatCasterLevelGoldAndXp()
    {
        var s = ItemCrafting.Tabletop;
        var q = ItemCrafting.Cost(750m, s, oneDay: true);
        Assert.Empty(ItemCrafting.Problems(CraftKind.Potion, s, Maker(), 3, 5, 5, q));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(feat: false), 3, 5, 5, q), p => p.Contains("feat"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(cl: 2), 3, 5, 5, q), p => p.Contains("caster level 3"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(), 3, 4, 5, q), p => p.Contains("at least caster level 5"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(cl: 5), 3, 9, 5, q), p => p.Contains("higher"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(gold: 100), 3, 5, 5, q), p => p.Contains("gold"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(xp: 1010, floor: 1000), 3, 5, 5, q), p => p.Contains("lose a level"));
    }

    [Fact]
    public void ClassicAsksNoCasterLevelAndTheXpSwitchLetsOneThrough()
    {
        var q = ItemCrafting.Cost(750m, ItemCrafting.Classic);
        Assert.Empty(ItemCrafting.Problems(CraftKind.Potion, ItemCrafting.Classic, Maker(cl: 1), 3, 1, 5, q));
        var noXp = ItemCrafting.Tabletop with { SpendXp = false, NeedCasterLevel = false };
        var q2 = ItemCrafting.Cost(750m, noXp);
        Assert.Empty(ItemCrafting.Problems(CraftKind.Potion, noXp, Maker(cl: 1, xp: 0), 3, 1, 5, q2));
    }

    [Fact]
    public void PotionsStopAtThirdLevelAndWandsAtFourth()
    {
        var s = ItemCrafting.Tabletop;
        var q = ItemCrafting.Cost(1m, s);
        Assert.Contains(ItemCrafting.Problems(CraftKind.Potion, s, Maker(), 4, 9, 7, q), p => p.Contains("level 3"));
        Assert.Contains(ItemCrafting.Problems(CraftKind.Wand, s, Maker(), 5, 9, 9, q), p => p.Contains("level 4"));
        Assert.DoesNotContain(ItemCrafting.Problems(CraftKind.Scroll, s, Maker(cl: 17), 9, 17, 17, q), p => p.Contains("level"));
    }

    [Fact]
    public void ConstructNeedsBothCraftFeats()
    {
        var s = ItemCrafting.Tabletop;
        var q = ItemCrafting.Cost(1m, s);
        Assert.NotEmpty(ItemCrafting.Problems(CraftKind.Construct, s, Maker(), 0, 5, 5, q));
        Assert.Empty(ItemCrafting.Problems(CraftKind.Construct, s, Maker(feats: [ItemCrafting.FeatArmsArmor, ItemCrafting.FeatWondrous]), 0, 5, 5, q));
    }

    [Fact]
    public void ScrollsCoverOneDayEachAndADailyItemCoversAll()
    {
        // a work of 1440 days needs 1440 casts of each prerequisite spell
        Assert.False(ItemCrafting.PrerequisiteMet(1440, [new(ItemCrafting.SupplyKind.Scrolls, 1439)]));
        Assert.True(ItemCrafting.PrerequisiteMet(1440, [new(ItemCrafting.SupplyKind.Scrolls, 1440)]));
        Assert.True(ItemCrafting.PrerequisiteMet(1440, [new(ItemCrafting.SupplyKind.Scrolls, 1000), new(ItemCrafting.SupplyKind.Scrolls, 440)]));
        Assert.True(ItemCrafting.PrerequisiteMet(1440, [new(ItemCrafting.SupplyKind.DailyItem)]));
        Assert.True(ItemCrafting.PrerequisiteMet(1440, [new(ItemCrafting.SupplyKind.Assistant)]));
        Assert.False(ItemCrafting.PrerequisiteMet(30, [new(ItemCrafting.SupplyKind.Charges, 29)]));
        Assert.Equal(29, ItemCrafting.DaysCovered(30, [new(ItemCrafting.SupplyKind.Charges, 29)]));
    }

    [Fact]
    public void WorkWithoutTimeNeedsOneCast()
    {
        Assert.Equal(1, ItemCrafting.CastsNeeded(0));
        Assert.True(ItemCrafting.PrerequisiteMet(0, [new(ItemCrafting.SupplyKind.Scrolls, 1)]));
        Assert.False(ItemCrafting.PrerequisiteMet(0, []));
    }
}

public class ItemCreationTests
{
    [Fact]
    public void BlankItemsMapToKinds()
    {
        Assert.Equal(OpenWinter.Game.Rules.CraftKind.Potion, OpenWinter.Game.Rules.ItemCreation.KindOf(101));
        Assert.Equal(OpenWinter.Game.Rules.CraftKind.Scroll, OpenWinter.Game.Rules.ItemCreation.KindOf(102));
        Assert.Equal(OpenWinter.Game.Rules.CraftKind.Wand, OpenWinter.Game.Rules.ItemCreation.KindOf(103));
        Assert.Null(OpenWinter.Game.Rules.ItemCreation.KindOf(0));
    }
}

public class ItemCreationJobTests
{
    static OpenWinter.Game.World Make() => new(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));

    [Fact]
    public void JobsAreKeptInAModuleLocalAndComeBack()
    {
        var w = Make();
        var jobs = w.System<OpenWinter.Game.Rules.ItemCreationJobs>();
        jobs.Add(new OpenWinter.Game.Rules.ItemCreationJobs.Job { Maker = 77, Spell = 5, SpellRow = 9, Kind = 2, CasterLevel = 11, Charges = 50, Days = 1440, Done = 1, StartMs = 123456, Resref = "x2_it_pcwand" });
        Assert.Contains("x2_it_pcwand", w.Module.Locals.Strings[OpenWinter.Game.Rules.ItemCreationJobs.Variable]);
        // as a loaded save: the local is read afresh
        w.Module.Locals.Strings[OpenWinter.Game.Rules.ItemCreationJobs.Variable] += "\n88|6|1|0|3|0|1|1|5|x2_it_pcpotion|1";
        var all = jobs.Jobs;
        Assert.Equal(2, all.Count);
        Assert.Equal(1440, all[0].Days);
        Assert.Equal("x2_it_pcpotion", all[1].Resref);
        Assert.True(all[1].Waiting);
        for (int i = 0; i < 100; i++) jobs.Step(0.03f);   // no such maker: nothing happens
        Assert.Equal(2, jobs.Jobs.Count);
    }

    [Fact]
    public void CraftingRulesHaveTheirOwnNumbers()
    {
        var nums = new[] { OpenWinter.Game.PnpRule.CraftXp, OpenWinter.Game.PnpRule.CraftCasterLevel, OpenWinter.Game.PnpRule.CraftFeat, OpenWinter.Game.PnpRule.CraftGold, OpenWinter.Game.PnpRule.CraftTime }.Select(r => (int)r).ToArray();
        Assert.Equal(new[] { 26, 27, 28, 29, 30 }, nums);
    }
}
