using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>U line: ordinary items made with the Craft skill (MundaneCraft), PHB 3.5 Craft; 專案資料/k2_audit/製作規則-原書條文.md R79-R84.</summary>
public class MundaneCraftTests
{
    const int Longsword = 1;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        return w;
    }

    static Creature Maker(World w, int craftWeapon = 10)
    {
        var maker = new Creature();
        w.Register(maker);
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        w.AddToArea(maker, area, new System.Numerics.Vector3(10, 10, 0), 0, exact: true, enterEvent: false);
        maker.Skills = new int[40];
        maker.Skills[MundaneCraft.SkillWeapon] = craftWeapon;
        return maker;
    }

    [Fact]
    public void ALongswordIsAMartialWeaponAtDc15AndItsMaterialsCostAThird()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plan = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        Assert.Empty(plan.Problems);
        Assert.Equal(15, plan.Dc);
        Assert.Equal((int)Math.Ceiling(plan.PriceGp / 3m), plan.RawGp);
        Assert.True(plan.Weeks >= 1);
    }

    [Fact]
    public void RaisingTheDcByTenCostsNothingButNeedsTheSkill()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plain = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        var hurry = MundaneCraft.Evaluate(w, maker, "item:1", "", false, true);
        Assert.Equal(plain.Dc + 10, hurry.Dc);
        Assert.True(hurry.Weeks <= plain.Weeks);
    }

    [Fact]
    public void AWeekAddsResultTimesDcAndAMissByFiveRuinsHalfTheMaterials()
    {
        var w = Make();
        w.PnpOff3Choice = 1 << ((int)PnpRule.CraftTools - 64);   // the weekly rule alone: no tool penalty
        var maker = Maker(w, 10); maker.Gold = 100;
        var job = new MundaneCraftJobs.Job { Maker = maker.Id, Key = "item:1", Skill = MundaneCraft.SkillWeapon, Dc = 15, PriceSp = 1000, RawGp = 40 };
        MundaneCraft.Week(w, maker, job, 10);   // 10 + rank 10 = 20 >= 15
        Assert.True(job.ProgressSp >= 20 * 15 - 15 * 3);   // result times DC (a skill bonus may add)
        int before = job.ProgressSp;
        MundaneCraft.Week(w, maker, job, 1);   // 11 : misses 15 by 4, nothing happens
        Assert.Equal(before, job.ProgressSp);
        Assert.Equal(100, maker.Gold);
        maker.Skills[MundaneCraft.SkillWeapon] = 0;
        MundaneCraft.Week(w, maker, job, 5);   // 5 : misses by 10, half of 40 gold is ruined
        Assert.Equal(before, job.ProgressSp);
        Assert.Equal(80, maker.Gold);
    }

    [Fact]
    public void TheMasterworkPartComesAfterTheItem()
    {
        var job = new MundaneCraftJobs.Job { PriceSp = 100, MasterworkGp = 300, ProgressSp = 100 };
        Assert.False(MundaneCraft.Advance(job));
        Assert.Equal(1, job.Component);
        Assert.Equal(0, job.ProgressSp);
        job.ProgressSp = 3000;
        Assert.True(MundaneCraft.Advance(job));
    }

    [Fact]
    public void WithoutTheTimeRuleTheWorkIsOneCheckAndTheItemAppears()
    {
        var w = Make();
        var maker = Maker(w, 30); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 0;
        Assert.True(MundaneCraft.Begin(w, maker, "item:1", "", false, false));
        Assert.Contains(w.Inventory.AllItems(maker), i => i.BaseItem == Longsword);
        Assert.True(maker.Gold < 1000);
    }

    [Fact]
    public void WithTheTimeRuleTheRawMaterialsArePaidAndAJobIsKept()
    {
        var w = Make();
        var maker = Maker(w, 10); maker.Gold = 1000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        int raw = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false).RawGp;
        Assert.True(MundaneCraft.Begin(w, maker, "item:1", "", false, false));
        Assert.Equal(1000 - raw, maker.Gold);
        Assert.Single(w.System<MundaneCraftJobs>().Of(maker));
    }

    [Fact]
    public void AMasterworkWeaponAddsThreeHundredGoldAtDcTwenty()
    {
        var w = Make();
        var maker = Maker(w, 30); maker.Gold = 5000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var plain = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        var mw = MundaneCraft.Evaluate(w, maker, "item:1", "", true, false);
        Assert.Equal(300, mw.MasterworkGp);
        Assert.Equal(20, mw.MasterworkCheckDc);
        Assert.True(mw.RawGp > plain.RawGp);
    }

    [Fact]
    public void ACompositeBowCostsAHundredPerPointAndRaisesTheDc()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 5000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        string bow = "item:" + MundaneCraft.Longbow;
        var plain = MundaneCraft.Evaluate(w, maker, bow, "", false, false);
        var strong = MundaneCraft.Evaluate(w, maker, bow, "", false, false, 3);
        Assert.Equal(plain.PriceGp + 300, strong.PriceGp);
        Assert.Equal(15 + 6, strong.Dc);
        Assert.Equal(3, strong.Mighty);
        Assert.Equal(0, MundaneCraft.Evaluate(w, maker, "item:1", "", false, false, 3).Mighty);   // a sword takes no strength rating
    }

    [Fact]
    public void AmmunitionIsABatchOfTwentyAndTheMasterworkPartCostsSixEach()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 5000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 1;
        var option = MundaneCraft.AmmoOptions(w).FirstOrDefault(o => o.BaseItem == MundaneCraft.Arrow);
        Assert.NotNull(option);
        var plan = MundaneCraft.Evaluate(w, maker, option!.Key, "", true, false);
        Assert.Equal(120, plan.MasterworkGp);
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 0;
        maker.Skills[MundaneCraft.SkillWeapon] = 40;
        Assert.True(MundaneCraft.Begin(w, maker, option.Key, "", false, false));
        Assert.Contains(w.Inventory.AllItems(maker), i => i.BaseItem == MundaneCraft.Arrow && i.StackSize == 20);
    }

    [Fact]
    public void AnAlchemicalItemNeedsTheAlchemySkillRowOfTheModule()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 500;
        var acid = MundaneCraft.AlchemicalOptions(w).FirstOrDefault(o => o.Resref == "x1_wmgrenade001");
        if (acid == null) return;   // a base game without the expansion has no flask
        var plan = MundaneCraft.Evaluate(w, maker, acid.Key, "", false, false);
        Assert.Equal(10, plan.PriceGp);
        Assert.Equal(15, plan.Dc);
        if (MundaneCraft.SkillRows(w, "CraftAlchemy").Length == 0) Assert.Contains("This module has no Craft (alchemy) skill.", plan.Problems);
    }

    [Fact]
    public void OnlyTheTwoMagicalDrugsAreListedAsTheOldVersion()
    {
        Assert.Equal(["prc_agony", "prc_terran_brndy"], MundaneCraft.OldAlchemical.Select(a => a.Resref));
        Assert.DoesNotContain(MundaneCraft.Alchemical, a => MundaneCraft.OldAlchemical.Any(o => o.Resref == a.Resref));
        Assert.True(MundaneCraft.IsOld(new MundaneCraft.Option(-1, "", MundaneCraft.Part.Alchemical, 200, 0, 25, "prc_agony")));
    }

    [Fact]
    public void ThrownWeaponsAreMadeInTheirOwnBatches()
    {
        var w = Make();
        var maker = Maker(w, 40); maker.Gold = 5000;
        w.Module.Locals.Ints[ItemCrafting.VarTime] = 0;
        foreach (var (baseItem, count) in new[] { (MundaneCraft.Dart, 10), (MundaneCraft.Shuriken, 5), (MundaneCraft.ThrowingAxe, 1) })
        {
            var option = MundaneCraft.AmmoOptions(w).Single(o => o.BaseItem == baseItem);
            Assert.True(MundaneCraft.Finish(w, maker, option.Key, "", false));
            Assert.Equal(count, w.Inventory.AllItems(maker).Where(i => i.BaseItem == baseItem).Sum(i => i.StackSize));
        }
        Assert.Equal(30, MundaneCraft.BatchMasterworkGp(MundaneCraft.Shuriken));
        Assert.Equal(300, MundaneCraft.BatchMasterworkGp(MundaneCraft.ThrowingAxe));
        Assert.Equal(120, MundaneCraft.BatchMasterworkGp(MundaneCraft.Arrow));
    }

    [Fact]
    public void TheCraftingTokenCountsInAnNpcsHandsNearbyAndNotInTheMakersOwn()
    {
        var w = Make();
        var maker = Maker(w);
        var token = new Item { Tag = ForkCraftToken.Tag, BaseItem = 24 };
        w.Register(token);
        var keeper = new Creature();
        w.Register(keeper);
        w.AddToArea(keeper, maker.Area!, maker.Position + new System.Numerics.Vector3(3, 0, 0), 0, exact: true, enterEvent: false);
        w.Module.Locals.Ints[ItemCrafting.VarFeat] = 1;
        const string NoFeat = "You don't have the feat to make this.";
        Assert.False(ForkCraftToken.Near(w, maker));
        Assert.False(ItemEnchanting.HasMakingFeat(w, maker, CraftKind.Wondrous));
        Assert.Contains(NoFeat, ItemCreation.Evaluate(w, maker, CraftKind.Wand, 0, 255, 1).Problems);
        Assert.NotNull(w.Inventory.CreateOn(token, keeper, 1, ForkCraftToken.Tag));
        Assert.True(ForkCraftToken.Near(w, maker));
        Assert.True(ItemEnchanting.HasMakingFeat(w, maker, CraftKind.Wondrous));
        Assert.DoesNotContain(NoFeat, ItemCreation.Evaluate(w, maker, CraftKind.Wand, 0, 255, 1).Problems);
        keeper.Position = maker.Position + new System.Numerics.Vector3(ForkCraftToken.Reach + 1, 0, 0);
        Assert.False(ForkCraftToken.Near(w, maker));
    }

    [Fact]
    public void BlanksHaveTheirOwnKeys()
    {
        var o = new MundaneCraft.Option(-1, "Blank wand", MundaneCraft.Part.Misc, 1, 0, MundaneCraft.MiscDc, "x2_it_cfm_wand");
        Assert.Equal("blank:x2_it_cfm_wand", o.Key);
    }

    [Fact]
    public void Prc8sSwitchesTurnCraftingOffAndScaleTheMaterials()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 1000;
        var plain = MundaneCraft.Evaluate(w, maker, "item:1", "", false, false);
        w.Module.Locals.Ints[ForkCraftSwitches.Scale] = 200;
        Assert.Equal(plain.RawGp * 2, MundaneCraft.Evaluate(w, maker, "item:1", "", false, false).RawGp);
        Assert.Null(ForkCraftSwitches.Refusal(w, maker));
        maker.Area!.Locals.Ints[ForkCraftSwitches.AreaDisable] = 1;
        Assert.Contains("Crafting is turned off in this area.", MundaneCraft.Evaluate(w, maker, "item:1", "", false, false).Problems);
        w.Module.Locals.Ints[ForkCraftSwitches.Invert] = 1;   // only marked areas craft
        Assert.Null(ForkCraftSwitches.Refusal(w, maker));
        w.Module.Locals.Ints[ForkCraftSwitches.Disable] = 1;
        Assert.Contains("Crafting is turned off.", MundaneCraft.Evaluate(w, maker, "item:1", "", false, false).Problems);
        Assert.False(MundaneCraft.Begin(w, maker, "item:1", "", false, false));
    }

    [Fact]
    public void PlainAccessoriesAreDc12ItemsMadeWithTheGeneralCraftSkill()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 500;
        var options = MundaneCraft.MiscOptions(w).ToList();
        var ring = options.Single(o => o.BaseItem == 52);
        Assert.Equal(MundaneCraft.MiscDc, ring.Dc);
        Assert.Contains(options, o => o.BaseItem == 17);   // helmet
        Assert.Contains(MundaneCraft.Options(w), o => o.Key == ring.Key);
        var plan = MundaneCraft.Evaluate(w, maker, ring.Key, "", true, false);
        Assert.False(plan.Masterwork);
        Assert.Equal(ring.Price, plan.PriceGp);
        if (MundaneCraft.SkillRows(w, "CraftGeneral").Length == 0) Assert.Contains("This module has no general Craft skill.", plan.Problems);
        Assert.True(MundaneCraft.Finish(w, maker, ring.Key, "", false));
        Assert.Contains(w.Inventory.AllItems(maker), i => i.BaseItem == 52);
    }

    [Fact]
    public void ACopyBuysAPlainItemAndEnchantsItLikeTheTemplateWithoutItsQualityOrMaterial()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 100000;
        var sword = new Item { BaseItem = Longsword };
        w.Register(sword);
        sword.Properties.Add(ItemEnchanting.Parse("6,0,2,1,255,0")!);
        sword.Properties.Add(ItemEnchanting.Parse("86,0,2,1,255,0")!);   // quality: not copied
        w.Inventory.CreateOn(sword, maker, 1, "");
        var template = MundaneClone.Templates(w, maker).First(i => i.BaseItem == Longsword);
        var abilities = MundaneClone.Abilities(template);
        Assert.Single(abilities);
        Assert.Equal(6, abilities[0].Type);
        var q = MundaneClone.Evaluate(w, maker, template);
        Assert.True(q.PlainGold > 0);
        Assert.True(q.Plan.Quote.Gold > 0);
    }

    [Fact]
    public void ToolsChangeTheCheckUnlessTheRuleIsLeftOut()
    {
        var w = Make();
        var maker = Maker(w, 10);
        w.PnpOff3Choice = 1 << ((int)PnpRule.CraftTools - 64);
        Assert.Equal(0, MundaneCraft.ToolMod(w, maker));                                  // rule left out: nothing changes
        w.PnpOff3Choice = 0;
        Assert.Equal(-2, MundaneCraft.ToolMod(w, maker));                                 // no tools: -2
        var kit = w.Items.FromBlueprint(MundaneClone.PlainResref(w, 1)!)!;
        kit.Locals.Ints[MundaneCraft.ToolLocal] = 1;
        var own = w.Inventory.CreateOn(kit, maker, 1, "")!;
        Assert.Equal(0, MundaneCraft.ToolMod(w, maker));                                  // ordinary tools: no penalty
        own.Locals.Ints[MundaneCraft.ToolLocal] = 2;
        Assert.Equal(2, MundaneCraft.ToolMod(w, maker));                                  // masterwork tools: +2
    }

    [Fact]
    public void AWorkshopNearbyCountsAsTools()
    {
        var w = Make();
        var maker = Maker(w, 10);
        var bench = new Placeable();
        w.Register(bench);
        bench.Locals.Ints[MundaneCraft.WorkshopLocal] = 1;
        w.AddToArea(bench, maker.Area!, new System.Numerics.Vector3(14, 10, 0), 0, exact: true, enterEvent: false);
        Assert.Equal(0, MundaneCraft.ToolMod(w, maker));                                  // 4 m away: a workshop
        bench.Position = new System.Numerics.Vector3(40, 10, 0);
        Assert.Equal(-2, MundaneCraft.ToolMod(w, maker));                                 // too far
    }

    [Fact]
    public void ADragoncraftComponentFollowsTheItemAndTheMasterworkPart()
    {
        var job = new MundaneCraftJobs.Job { PriceSp = 100, MasterworkGp = 15, DragonGp = 300, DragonDc = 25 };
        job.ProgressSp = 100;
        Assert.False(MundaneCraft.Advance(job));
        Assert.Equal(1, job.Component);                                // the masterwork part next
        job.ProgressSp = 150;
        Assert.False(MundaneCraft.Advance(job));
        Assert.Equal(2, job.Component);                                // then the dragoncraft component
        job.ProgressSp = 2999;
        Assert.False(MundaneCraft.Advance(job));
        job.ProgressSp = 3000;
        Assert.True(MundaneCraft.Advance(job));                        // a gp is 10 sp
    }

    [Fact]
    public void ABroughtDragonPartTakesAThirdOffTheComponent()
    {
        var e = new MundaneDragoncraft.Entry("dragoncraftarmorheavy", "x", "hide", 11000, 25, "armor", "");
        Assert.Equal(11000, MundaneDragoncraft.ComponentGold(e, false));
        Assert.Equal(7334, MundaneDragoncraft.ComponentGold(e, true));
    }

    [Fact]
    public void DragoncraftNeedsTheFeatAndAKnownEntry()
    {
        var w = Make();
        var maker = Maker(w); maker.Gold = 100000;
        var plan = MundaneCraft.Evaluate(w, maker, "item:" + 1, "", false, false, 0, "nothing-like-it");
        Assert.Contains("This item can't be made as dragoncraft.", plan.Problems);
        Assert.False(MundaneDragoncraft.HasFeat(w, maker));
    }

    [Fact]
    public void AJobKeepsItsDragoncraftThroughTheWire()
    {
        var w = Make();
        var maker = Maker(w);
        var j = new MundaneCraftJobs.Job { Maker = maker.Id, Key = "item:1", Dragon = "dragonfangweapon", DragonGp = 300, DragonDc = 25, Energy = "fire", DragonKind = "red", NextMs = 5, StartMs = 1 };
        w.System<MundaneCraftJobs>().Add(j);
        w.Module.Locals.Strings.TryGetValue(MundaneCraftJobs.Variable, out var wire);
        Assert.Contains("dragonfangweapon", wire);
        var back = w.System<MundaneCraftJobs>().Jobs.Single();
        Assert.Equal(("dragonfangweapon", 300, 25, "fire", "red"), (back.Dragon, back.DragonGp, back.DragonDc, back.Energy, back.DragonKind));
    }

    [Fact]
    public void EachDragonHasItsEnergyAndTheElixirItsOwnPrice()
    {
        Assert.Equal(10, MundaneDragoncraft.Dragons.Length);
        Assert.Equal("fire", MundaneDragoncraft.EnergyOf("red"));
        Assert.Equal("cold", MundaneDragoncraft.EnergyOf("silver"));
        Assert.Equal("", MundaneDragoncraft.EnergyOf(""));
        var elixir = new MundaneDragoncraft.Entry(MundaneDragoncraft.Elixir, "x", "blood", 0, 25, "potion", "");
        Assert.Equal(1700, MundaneDragoncraft.PriceOf(elixir, "gold"));
        var armor = elixir with { Label = "dragoncraftarmorlight", Price = 3000 };
        Assert.Equal(3000, MundaneDragoncraft.PriceOf(armor, "gold"));
    }

    [Fact]
    public void ADragonItemOfItsOwnIsAllComponent()
    {
        var job = new MundaneCraftJobs.Job { Key = "drg:zh_dc_mantle", Dragon = MundaneDragoncraft.Mantle, DragonGp = 100, DragonDc = 25, Component = 2 };
        job.ProgressSp = 999;
        Assert.False(MundaneCraft.Advance(job));
        job.ProgressSp = 1000;
        Assert.True(MundaneCraft.Advance(job));
        var w = Make();
        Assert.Empty(MundaneCraft.DragonOptions(w));   // the base game has neither the table nor the blueprints
    }

    [Fact]
    public void APartThatSaysItsDragonGoesFirst()
    {
        var plain = new Item();
        var red = new Item(); red.Locals.Strings[ForkDragonParts.KindLocal] = "red";
        var blue = new Item(); blue.Locals.Strings[ForkDragonParts.KindLocal] = "blue";
        Assert.Same(red, MundaneDragoncraft.BestParts([plain, red], "")[0]);
        Assert.Same(blue, MundaneDragoncraft.BestParts([plain, red, blue], "blue")[0]);
        Assert.DoesNotContain(red, MundaneDragoncraft.BestParts([plain, red, blue], "blue"));
    }

    [Fact]
    public void ADragoncraftMaterialIsNotAnOrdinaryOne()
    {
        var w = Make();
        var maker = Maker(w, 10); maker.Gold = 100000;
        var plan = MundaneCraft.Evaluate(w, maker, "item:1", MundaneDragoncraft.FangMaterial, false, false);
        Assert.Equal("", plan.Material);
        Assert.Contains("This item can't be made of that material.", plan.Problems);
    }
}
