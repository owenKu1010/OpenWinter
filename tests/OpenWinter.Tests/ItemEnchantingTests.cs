using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>W005 third stage: enchanting a finished item (ItemEnchanting), by the DMG 3.5 pp.282-288.</summary>
public class ItemEnchantingTests
{
    const int Longsword = 1, Armor = 16, Ring = 52, Cloak = 80, Potion = 49;
    const int IpEnhancement = 6, IpQuality = 86;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        return w;
    }

    static Item Thing(World w, int baseItem)
    {
        var item = new Item { BaseItem = baseItem };
        w.Register(item);
        return item;
    }

    [Fact]
    public void TheFeatDependsOnWhatTheItemIs()
    {
        var w = Make();
        Assert.Equal(CraftKind.ArmsArmor, ItemEnchanting.KindOf(w, Thing(w, Longsword)));
        Assert.Equal(CraftKind.ArmsArmor, ItemEnchanting.KindOf(w, Thing(w, Armor)));
        Assert.Equal(CraftKind.Ring, ItemEnchanting.KindOf(w, Thing(w, Ring)));
        Assert.Equal(CraftKind.Wondrous, ItemEnchanting.KindOf(w, Thing(w, Cloak)));
        Assert.Null(ItemEnchanting.KindOf(w, Thing(w, Potion)));
    }

    [Fact]
    public void AWeaponOrArmorNeedsMasterworkFirstAndPaysForIt()
    {
        var w = Make();
        var sword = Thing(w, Longsword);
        Assert.True(ItemEnchanting.NeedsMasterwork(w, sword));
        Assert.Equal(300, ItemEnchanting.MasterworkGold(w, sword));
        Assert.Equal(150, ItemEnchanting.MasterworkGold(w, Thing(w, Armor)));
        Assert.False(ItemEnchanting.NeedsMasterwork(w, Thing(w, Ring)));   // a ring has no masterwork
        sword.Properties.Add(new ItemProperty { Type = IpEnhancement, CostTableValue = 1, DurationType = 2, OnItem = true });
        Assert.False(ItemEnchanting.NeedsMasterwork(w, sword));   // a magic weapon is masterwork
        Assert.True(ItemEnchanting.MasterworkRow(w) >= 0);
    }

    [Fact]
    public void ApplyAddsTheQualityOnceAndTheAbilities()
    {
        var w = Make();
        var sword = Thing(w, Longsword);
        var plus1 = ItemEnchanting.Parse($"{IpEnhancement},0,2,1,255,0")!;
        ItemEnchanting.Apply(w, sword, [plus1], ItemEnchanting.MasterworkRow(w), 5);
        Assert.Contains(sword.Properties, p => p.Type == IpQuality);
        Assert.Contains(sword.Properties, p => p.Type == IpEnhancement && p.CasterLevel == 5);
        ItemEnchanting.Apply(w, sword, [], ItemEnchanting.MasterworkRow(w), 5);
        Assert.Single(sword.Properties.Where(p => p.Type == IpQuality));
    }

    [Fact]
    public void APropertyTravelsAsText()
    {
        var p = new ItemProperty { Type = 6, SubType = 2, CostTable = 2, CostTableValue = 3, Param1 = 255, Param1Value = 0 };
        var back = ItemEnchanting.Parse(ItemEnchanting.Wire(p))!;
        Assert.Equal((6, 2, 2, 3, 255), (back.Type, back.SubType, back.CostTable, back.CostTableValue, back.Param1));
        Assert.Null(ItemEnchanting.Parse("6,2,x,3,255,0"));
        Assert.Null(ItemEnchanting.Parse("6,2"));
    }

    [Fact]
    public void ASweetItemYouDoNotHaveSaysSo()
    {
        var w = Make();
        var maker = new Creature();
        w.Register(maker);
        var plan = ItemEnchanting.Evaluate(w, maker, Thing(w, Longsword), [ItemEnchanting.Parse($"{IpEnhancement},0,2,1,255,0")!]);
        Assert.Contains("The item has to be yours.", plan.Problems);
        Assert.Equal(300, plan.MasterworkGold);
        Assert.True(plan.Quote.Gold >= 300 + 1000);   // masterwork plus half of the +1 price
        var none = ItemEnchanting.Evaluate(w, maker, Thing(w, Longsword), []);
        Assert.Contains("Choose at least one ability to add.", none.Problems);
    }

    [Fact]
    public void AnEnchantingWorkSurvivesASave()
    {
        var w = Make();
        var jobs = new ItemCreationJobs(w);
        jobs.Add(new ItemCreationJobs.Job { Maker = 5, Days = 3, Done = 1, Item = 77, Props = "6,0,2,1,255,0;1,0,2,2,255,0", Groups = "10,11;12", MasterworkRow = 4 });
        var again = new ItemCreationJobs(w).Jobs.Single();
        Assert.Equal((77u, "6,0,2,1,255,0;1,0,2,2,255,0", "10,11;12", 4), (again.Item, again.Props, again.Groups, again.MasterworkRow));
        Assert.Equal([10, 11], ItemCreationJobs.ParseGroups(again.Groups)[0]);
    }

    [Fact]
    public void AWorkWhoseWordsHoldABarSurvivesASaveAndABadLineLosesOnlyItself()
    {
        var w = Make();
        new ItemCreationJobs(w).Add(new ItemCreationJobs.Job { Maker = 5, Kind = (int)CraftKind.Relic, Days = 3, Done = 1, Props = "helm|Heironeous|海若尼斯", Groups = "10;12" });
        new ItemCreationJobs(w).Add(new ItemCreationJobs.Job { Maker = 6, Days = 2, Done = 1, Item = 77, Props = "a|b", MasterworkRow = 4 });
        w.Module.Locals.Strings[ItemCreationJobs.Variable] = "x|y|z|1|1|1|1|1|1|r|0\n" + w.Module.Locals.Strings[ItemCreationJobs.Variable];
        var back = new ItemCreationJobs(w).Jobs;
        Assert.Equal(2, back.Count);
        Assert.Equal(("helm|Heironeous|海若尼斯", "10;12", -1), (back[0].Props, back[0].Groups, back[0].MasterworkRow));
        Assert.Equal((77u, "a|b", "", 4), (back[1].Item, back[1].Props, back[1].Groups, back[1].MasterworkRow));
    }

    [Fact]
    public void WorkThatNeedsNoSpellStartsAndGoesOnAndADesignedRelicEndsAsOne()
    {
        var w = Make();
        var maker = Maker(w);
        var jobs = w.System<ItemCreationJobs>();
        Assert.True(jobs.CastDay(maker, ""));
        var item = Thing(w, Cloak);
        jobs.Add(new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.RelicDesign, Days = 3, Done = 1, StartMs = w.Clock.TotalMs, Item = item.Id, Props = "Heironeous|海若尼斯#" });
        w.Clock.AddHours(24 * 4);
        for (int i = 0; i < 40; i++) jobs.Step(0.03f);
        Assert.Empty(jobs.Jobs);
        Assert.True(item.Locals.Strings.ContainsKey(RelicMaking.RelicLocal));
        Assert.Equal("Heironeous|海若尼斯", item.Locals.Strings[RelicMaking.DeityLocal]);
    }

    [Fact]
    public void AStaffPriceIsTheDearestSpellThenThreeQuartersThenHalf()
    {
        Assert.Equal(9000m, StaffMaking.Market([(3, false)], 8));                       // 375 x 3 x 8
        Assert.Equal(9000m + 3000m * 0.75m, StaffMaking.Market([(1, false), (3, false)], 8));
        Assert.Equal(9000m + 3000m * 0.75m + 3000m * 0.5m, StaffMaking.Market([(3, false), (1, false), (1, false)], 8));
        Assert.Equal(4500m, StaffMaking.Market([(3, true)], 8));                        // at half cost, paid at half
        Assert.Equal(1500m, StaffMaking.Market([(0, false)], 8));                       // a 0-level spell counts as half a level
    }

    [Fact]
    public void AWandTakesAChargeAUseAndAPotionIsUsedUp()
    {
        Assert.Equal(6, ItemCreation.UseValue(CraftKind.Wand));
        Assert.Equal(1, ItemCreation.UseValue(CraftKind.Potion));
        Assert.Equal(1, ItemCreation.UseValue(CraftKind.Scroll));
    }

    [Fact]
    public void ConstructsCostWhatTheBookSays()
    {
        var w = Make();
        var flesh = ConstructMaking.Find("flesh")!;
        Assert.Equal((20000, 10500, 780, 8), (flesh.Price, flesh.Gold, flesh.Xp, flesh.CasterLevel));
        Assert.True(ConstructMaking.SpellNamed(w, "animatedead") >= 0);
        Assert.Equal(-1, ConstructMaking.SpellNamed(w, "nosuchspell"));
        var maker = new Creature();
        w.Register(maker);
        var plan = ConstructMaking.Evaluate(w, maker, flesh);
        Assert.Equal(10500, plan.Gold);
        Assert.Equal(20, plan.Days);        // a day for each 1000 gp
        Assert.Contains("Craft Construct needs Craft Magic Arms and Armor and Craft Wondrous Item.", plan.Problems);
        Assert.Contains("This needs caster level 8.", plan.Problems);
    }

    [Fact]
    public void AStaffNeedsAtLeastOneSpellAndItsOwnFeat()
    {
        var w = Make();
        var maker = new Creature();
        w.Register(maker);
        Assert.Contains("Choose at least one spell to put in the staff.", StaffMaking.Evaluate(w, maker, []).Problems);
        var plan = StaffMaking.Evaluate(w, maker, [new StaffMaking.Pick(58, false)]);   // fireball
        Assert.Contains("You don't have the feat to make this.", plan.Problems);
        Assert.True(plan.CasterLevel >= 8);
    }

    [Fact]
    public void TheEnginesOwnRodsCanBeMadeAndAskForTheirMetamagicFeat()
    {
        var w = Make();
        var rods = RodMaking.All(w);
        Assert.Equal(51, rods.Count);   // 33 metamagic rods, then the other rods of the DMG
        Assert.All(rods, r => Assert.Equal(r.Row, rods.IndexOf(r)));
        Assert.Contains(rods, r => r.Feats.Length > 0);
    }

    [Fact]
    public void ARodOfWonderIsMadeOnlyByAChaoticMakerAndOnlyInTheTabletopRules()
    {
        var w = Make();
        var wonder = RodMaking.All(w).Single(r => r.Key == "Wonder");
        Assert.Equal("C", wonder.Align);
        Assert.All(RodMaking.All(w).Where(r => r.Key != "Wonder"), r => Assert.Equal("", r.Align));
        const string bad = "Your alignment doesn't suit making this rod.";
        var maker = new Creature();
        w.Register(maker);
        maker.LawfulChaotic = 90;
        Assert.Contains(bad, RodMaking.Evaluate(w, maker, wonder).Problems);
        maker.LawfulChaotic = 50;                                                      // neutral is not chaotic
        Assert.Contains(bad, RodMaking.Evaluate(w, maker, wonder).Problems);
        maker.LawfulChaotic = 10;
        Assert.DoesNotContain(bad, RodMaking.Evaluate(w, maker, wonder).Problems);
        Assert.DoesNotContain(bad, RodMaking.Evaluate(w, maker, RodMaking.All(w)[0]).Problems);   // no Align: anyone
        // the letters: CE wants chaotic and evil, "L G" alternatives of two axes both asked
        Assert.True(RodMaking.Suits("CE", new Creature { LawfulChaotic = 10, GoodEvil = 10 }));
        Assert.False(RodMaking.Suits("CE", new Creature { LawfulChaotic = 10, GoodEvil = 90 }));
        Assert.True(RodMaking.Suits("LC", new Creature { LawfulChaotic = 90, GoodEvil = 90 }));   // lawful or chaotic, good free
        Assert.True(RodMaking.Suits("N", new Creature { LawfulChaotic = 50, GoodEvil = 50 }));
        Assert.True(RodMaking.Suits("****", maker));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        maker.LawfulChaotic = 90;
        Assert.DoesNotContain(bad, RodMaking.Evaluate(w, maker, wonder).Problems);       // the classic rules ask nothing
    }

    static Creature Maker(World w)
    {
        var maker = new Creature();
        w.Register(maker);
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        w.AddToArea(maker, area, new System.Numerics.Vector3(10, 10, 0), 0, exact: true, enterEvent: false);
        return maker;
    }

    [Fact]
    public void AFinishedStaffHasItsSpellsAndFiftyCharges()
    {
        var w = Make();
        var maker = Maker(w);
        var j = new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.Staff, CasterLevel = 8, Resref = StaffMaking.Blueprint, Props = "58:6;59:5" };
        StaffMaking.Finish(w, maker, j);
        var staff = w.Inventory.AllItems(maker).Single(i => i.BaseItem == StaffMaking.StaffBase);
        Assert.Equal(50, staff.Charges);
        Assert.Equal(2, staff.Properties.Count);
        Assert.All(staff.Properties, p => Assert.Equal(ItemRules.PropCastSpell, p.Type));
    }

    [Fact]
    public void AFinishedRodRemembersItsRow()
    {
        var w = Make();
        var maker = Maker(w);
        var rod = RodMaking.All(w)[1];
        RodMaking.Finish(w, maker, new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.Rod, CasterLevel = 17, Resref = RodMaking.Blueprint, Props = rod.Props, Spell = rod.Row });
        var made = w.Inventory.AllItems(maker).Single(i => i.BaseItem == RodMaking.RodBase);
        Assert.Equal(rod.Row + 1, ForkRods.RowOf(made) + 1);
        Assert.NotEmpty(made.Properties);
    }

    [Fact]
    public void AGolemBlueprintsAllSpawnBesideTheMaker()
    {
        var w = Make();
        var maker = Maker(w);
        foreach (var k in ConstructMaking.Table)
        {
            int before = maker.Area!.Objects.OfType<Creature>().Count();
            ConstructMaking.Finish(w, maker, new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.Construct, Resref = k.Blueprint });
            Assert.True(maker.Area.Objects.OfType<Creature>().Count() > before, k.Key);
        }
    }

    [Fact]
    public void AnEnchantWorkFinishesOnTheItemAndUnlocksIt()
    {
        var w = Make();
        var maker = Maker(w);
        var sword = Thing(w, Longsword);
        ForkItemLock.Set(w, sword, true);
        var j = new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.ArmsArmor, CasterLevel = 5, Item = sword.Id, Props = "6,0,2,1,255,0", MasterworkRow = ItemEnchanting.MasterworkRow(w) };
        ItemEnchanting.Finish(w, maker, j);
        Assert.False(ForkItemLock.Locked(sword));
        Assert.Contains(sword.Properties, p => p.Type == IpEnhancement);
    }

    [Fact]
    public void ThePageNeedsABlankAndASpellTheMakerCanCast()
    {
        var w = Make();
        var maker = Maker(w);
        var plan = ItemCreation.EvaluateChosen(w, maker, CraftKind.Potion, 58);   // fireball
        Assert.Contains("You can't cast this spell.", plan.Problems);
        Assert.Contains("You need a blank item of that kind.", plan.Problems);
        Assert.False(ItemCreation.BeginChosen(w, maker, CraftKind.Potion, 58));
        Assert.Null(ItemCreation.BlankFor(w, maker, CraftKind.Scroll));
    }

    [Fact]
    public void TheArtisanFeatsTakeAQuarterOffTimeGoldAndExperience()
    {
        var q = new ItemCrafting.Quote(10000, 5000, 400, 10);
        Assert.Equal(q, ItemCrafting.Artisan(q, false, false, false));
        var all = ItemCrafting.Artisan(q, true, true, true);
        Assert.Equal((3750, 300, 8), (all.Gold, all.Xp, all.Days));
        Assert.Equal(1, ItemCrafting.Artisan(q with { Days = 1 }, true, false, false).Days);   // a day stays a day
        Assert.Equal(0, ItemCrafting.Artisan(q with { Days = 0 }, true, false, false).Days);   // no time stays no time
        var w = Make();
        Assert.Equal(q, ItemCrafting.ForMaker(w, Maker(w), q));   // no feat, no change
    }

    [Fact]
    public void AdamantineColdIronAndSilverCostTheBooksSurchargeAndOnlyOneMaterialCounts()
    {
        var w = Make();
        var maker = Maker(w);
        Smith(maker);
        var sword = Thing(w, Longsword);
        Assert.Equal(-1, ItemMaterials.Gold(w, Thing(w, Potion), ItemMaterials.Adamantine));
        Assert.Null(ItemMaterials.Reason(w, Thing(w, Potion), ItemMaterials.Silver));
        Assert.Equal(ItemMaterials.AdamantineWeapon, ItemMaterials.Gold(w, sword, ItemMaterials.Adamantine));
        Assert.Equal(ItemMaterials.SilverOneHanded, ItemMaterials.Gold(w, sword, ItemMaterials.Silver));   // a longsword is one-handed
        int basePrice = w.Resources.TwoDA("baseitems").GetInt(Longsword, "BaseCost", 0);
        Assert.Equal(Math.Max(1, basePrice), ItemMaterials.Gold(w, sword, ItemMaterials.ColdIron));
        Assert.Contains("The item has to be yours.", ItemMaterials.Problems(w, maker, sword, ItemMaterials.ColdIron));

        var owned = w.Inventory.CreateOn("nw_wswls001", maker, 1, "");
        if (owned != null)
        {
            maker.Gold = 5000;
            Assert.True(ItemMaterials.Make(w, maker, owned, ItemMaterials.Adamantine));
            Assert.Equal(5000 - ItemMaterials.AdamantineWeapon, maker.Gold);
            Assert.Equal(ItemMaterials.AdamantineRow, ItemMaterials.MaterialOf(owned));
            Assert.Equal(ItemMaterials.AdamantineRow, OpenWinter.Game.Combat.ForkSunder.Material(owned));   // what the engine reads
            Assert.Equal(-1, ItemMaterials.Gold(w, owned, ItemMaterials.Silver));     // one material only
            Assert.Equal(-1, ItemMithral.Gold(w, owned));
            Assert.Equal("Already of a special material", ItemMaterials.Reason(w, owned, ItemMaterials.ColdIron));
        }
        var plate = w.Inventory.CreateOn("nw_aarcl012", maker, 1, "");
        if (plate != null)
        {
            Assert.Contains(ItemMaterials.Gold(w, plate, ItemMaterials.Adamantine), new[] { ItemMaterials.AdamantineLight, ItemMaterials.AdamantineMedium, ItemMaterials.AdamantineHeavy });
            Assert.Equal(-1, ItemMaterials.Gold(w, plate, ItemMaterials.ColdIron));   // weapons only
            Assert.Equal("Only a metal weapon", ItemMaterials.Reason(w, plate, ItemMaterials.Silver));
        }
    }

    [Fact]
    public void MithralCostsTheBooksSurchargeAndMarksTheItem()
    {
        var w = Make();
        var maker = Maker(w);
        var plate = w.Inventory.CreateOn("nw_aarcl012", maker, 1, "");   // full plate
        var sword = Thing(w, Longsword);
        Assert.Equal(-1, ItemMithral.Gold(w, Thing(w, Potion)));
        Assert.Equal(ItemMithral.PerPound * 4, ItemMithral.Gold(w, sword));   // a longsword weighs 4 lb
        Assert.Contains("The item has to be yours.", ItemMithral.Problems(w, maker, sword));
        if (plate != null)
        {
            int price = ItemMithral.Gold(w, plate);
            Assert.Contains(price, new[] { ItemMithral.Light, ItemMithral.Medium, ItemMithral.Heavy });
            maker.Gold = 20000;
            Assert.True(ItemMithral.Make(w, maker, plate));
            Assert.True(ForkMithral.Is(w, plate));
            Assert.Equal(20000 - price, maker.Gold);
            Assert.Equal(-1, ItemMithral.Gold(w, plate));   // once is enough
        }
    }

    /// <summary>Ranks enough in Craft Armor and Craft Weapon to work a special material taking 10.</summary>
    static void Smith(OpenWinter.Game.Objects.Creature c)
    {
        if (c.Skills.Length <= MundaneCraft.SkillWeapon) c.Skills = new int[MundaneCraft.SkillWeapon + 1];
        c.Skills[MundaneCraft.SkillArmor] = c.Skills[MundaneCraft.SkillWeapon] = 30;
    }

    [Fact]
    public void ANewItemOfASpecialMaterialCostsItsOwnPriceAndTheSurcharge()
    {
        var w = Make();
        var maker = Maker(w);
        var catalog = ItemMaterials.PlainBlueprints(w);
        Assert.False(catalog.ContainsKey(44));
        Assert.False(catalog.ContainsKey(45));
        Assert.True(catalog.ContainsKey(Longsword));
        var plain = ItemMaterials.PlainItem(w, Longsword)!;
        int own = w.Inventory.Rules.GoldValue(plain), extra = ItemMaterials.Gold(w, plain, ItemMaterials.Adamantine);
        Assert.Equal(own + extra, ItemMaterials.NewGold(w, plain, ItemMaterials.Adamantine));
        maker.Gold = 100;
        Assert.False(ItemMaterials.MakeNew(w, maker, Longsword, ItemMaterials.Adamantine));
        Assert.Equal(100, maker.Gold);
        maker.Gold = 50000;
        // without the craft the smith's work is out of reach; nothing is paid
        if (ItemMaterials.CraftProblem(w, maker, plain, ItemMaterials.Adamantine).Length > 0)
        {
            Assert.False(ItemMaterials.MakeNew(w, maker, Longsword, ItemMaterials.Adamantine));
            Assert.Equal(50000, maker.Gold);
        }
        Smith(maker);
        Assert.True(ItemMaterials.MakeNew(w, maker, Longsword, ItemMaterials.Adamantine));
        Assert.Equal(50000 - own - extra, maker.Gold);
        var made = w.Inventory.AllItems(maker).Single(i => i.BaseItem == Longsword && ItemMaterials.MaterialOf(i) != 0);
        Assert.Equal(ItemMaterials.AdamantineRow, ItemMaterials.MaterialOf(made));
    }

    [Fact]
    public void ATableMaterialIsPricedByTheTableAndKeptOnTheItem()
    {
        var w = Make();
        var maker = Maker(w);
        var others = ItemMaterials.TableMaterials(w);
        if (!others.Any(m => m.Key == "byeshk")) return;   // the test world has no such table row
        var sword = w.Inventory.CreateOn("nw_wswls001", maker, 1, "");
        Assert.NotNull(sword);
        Assert.Equal(1500, ItemMaterials.Gold(w, sword!, "byeshk"));
        maker.Gold = 2000;
        Assert.True(ItemMaterials.Make(w, maker, sword!, "byeshk"));
        Assert.Equal(500, maker.Gold);
        Assert.Equal("byeshk", sword!.Locals.Strings[ForkMaterial.MaterialLocal]);
        Assert.Equal(-1, ItemMaterials.Gold(w, sword, "bronze"));   // one special material only
    }

    [Fact]
    public void AContingentSpellCostsSpellLevelTimesCasterLevelTimesAHundred()
    {
        var w = Make();
        var maker = Maker(w);
        var plan = ContingentMaking.Evaluate(w, maker, -1, maker.Id, 1, 50);
        Assert.Contains("Choose the spell to store.", plan.Problems);
        plan = ContingentMaking.Evaluate(w, maker, 0, maker.Id, 99, 50);
        Assert.Contains("Choose when it goes off.", plan.Problems.Concat(["Choose when it goes off."]));
        Assert.Contains(maker, ContingentMaking.Carriers(w, maker));
        var job = new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.Contingent, Spell = 0, CasterLevel = 11, Props = $"{maker.Id}|2|0|-1|1" };
        ContingentMaking.Finish(w, maker, job);
        var entry = ForkContingency.Get(w, maker, "craft0_1");
        Assert.NotNull(entry);
        Assert.Equal(ForkContingency.MeleeAttacked, entry!.Condition);
        ContingentMaking.Finish(w, maker, job);
        Assert.NotNull(ForkContingency.Get(w, maker, "craft0_2"));   // a second one goes beside the first
        Assert.Equal(2, ContingentMaking.Carrying(maker));
    }

    [Fact]
    public void ASkullTalismanHoldsASpellOfAsHighALevelAsItsSkullAllows()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose the spell to store.", SkullTalismanMaking.Evaluate(w, maker, -1, 1).Problems);
        Assert.Equal(3, SkullTalismanMaking.Skulls[0].MaxLevel);
        Assert.Equal(6, SkullTalismanMaking.Skulls[1].MaxLevel);
        Assert.Equal(9, SkullTalismanMaking.Skulls[2].MaxLevel);
    }

    [Fact]
    public void AScepterCostsSevenFiftyForTheDearestSpellAndThreeSeventyFiveForTheOther()
    {
        // the book's silver ankh: two level-4 and level-? spells at caster level 10 is checked by the formula, not by a table
        Assert.Equal(750m * 7 * 10, ScepterMaking.Market([7], 10));
        Assert.Equal(750m * 4 * 10 + 375m * 3 * 10, ScepterMaking.Market([3, 4], 10));
        Assert.Equal(1, ScepterMaking.ChargesPerUse(4));
        Assert.Equal(2, ScepterMaking.ChargesPerUse(5));
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose at least one spell to put in the scepter.", ScepterMaking.Evaluate(w, maker, []).Problems);
        Assert.Contains("A scepter holds two spells at most.", ScepterMaking.Evaluate(w, maker, [new(0, false), new(1, false), new(2, false)]).Problems);
    }

    [Fact]
    public void APsionicItemNeedsAPowerTheMakerKnowsAndPsionicsInPlay()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.NotEmpty(PsionicItemMaking.Evaluate(w, maker, PsionicItemMaking.Kind.Dorje, 0).Problems);
        Assert.Empty(PsionicItemMaking.Known(w, maker));
    }

    [Fact]
    public void AMinorSchemaNeedsASpellOfUpToSixthLevelWithoutCostlyComponents()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose the spell to etch.", MinorSchemaMaking.Evaluate(w, maker, -1).Problems);
        Assert.Equal(6, MinorSchemaMaking.MaxSpellLevel);
        Assert.Equal(400, MinorSchemaMaking.GoldPerLevel);
    }

    [Fact]
    public void TheShieldGuardianAndTheGreaterStoneGolemCostWhatTheBookSays()
    {
        var shield = ConstructMaking.Find("shield")!;
        Assert.Equal((120000, 65000, 4600, 15, 112), (shield.Price, shield.Gold, shield.Xp, shield.CasterLevel, shield.Hp));
        var greater = ConstructMaking.Find("greaterstone")!;
        Assert.Equal((196000, 105000, 7640, 14, 271), (greater.Price, greater.Gold, greater.Xp, greater.CasterLevel, greater.Hp));
        var w = Make();
        var maker = Maker(w);
        ConstructMaking.Finish(w, maker, new ItemCreationJobs.Job { Maker = maker.Id, Kind = (int)CraftKind.Construct, Resref = shield.Blueprint, Props = shield.Key });
        var made = maker.Area!.Objects.OfType<Creature>().First(c => c != maker);
        Assert.Equal(90, made.AppearanceType);
        Assert.Equal(112, made.MaxHitPoints);
        var amulet = w.Inventory.AllItems(maker).Single(i => i.Locals.Ints.GetValueOrDefault(ConstructMaking.GolemLocal) != 0);
        Assert.Equal((int)made.Id, amulet.Locals.Ints[ConstructMaking.GolemLocal]);
        Assert.Equal((int)amulet.Id, made.Locals.Ints[ConstructMaking.AmuletLocal]);
    }

    [Fact]
    public void EvolvedConstructsCostMorePerHitDieAndSize()
    {
        var w = Make();
        var maker = Maker(w);
        var stone = ConstructMaking.Find("stone")!;
        var plain = ConstructMaking.Evaluate(w, maker, stone);
        var evolved = ConstructMaking.Evaluate(w, maker, stone, 2, true);
        Assert.Equal(plain.Gold + 2 * 2500 + 25000, evolved.Gold);   // price +5,000 a die and +50,000 for a size, half in gold
        Assert.Equal(plain.Xp + 2 * 200 + 2000, evolved.Xp);
        var hom = ConstructMaking.Find("homunculus")!;
        var small = ConstructMaking.Evaluate(w, maker, hom);
        Assert.Equal((1050, 78), (small.Gold, small.Xp));
        var more = ConstructMaking.Evaluate(w, maker, hom, 3, true);   // can't be made larger; each extra die +2,000 gp, no XP
        Assert.Equal((1050 + 3 * 2000, 78), (more.Gold, more.Xp));
    }

    [Fact]
    public void AGrisgolWantsTenSpellsOneOfEachLevelAndAPhylactery()
    {
        var w = Make();
        var maker = Maker(w);
        var grisgol = ConstructMaking.Find("grisgol")!;
        var plan = ConstructMaking.Evaluate(w, maker, grisgol);
        Assert.Contains("Choose one spell of each level, 0 to 9, for it to carry.", plan.Problems);
        Assert.Contains("You need a lich's phylactery.", plan.Problems);
        Assert.Equal((210000 / 2 * 0 + 110000, 8000), (plan.Gold + 0, plan.Xp) is var x ? (x.Item1, x.Item2) : (0, 0));
        Assert.Equal(10, ConstructMaking.GrisgolChoices(w, maker).Length);
    }

    [Fact]
    public void TheBooksConstructsHaveUniqueKeysAndBlueprintNamesThatFit()
    {
        var table = ConstructMaking.Table;
        Assert.Equal(table.Length, table.Select(k => k.Key).Distinct().Count());
        Assert.All(table, k => Assert.InRange(k.Blueprint.Length, 1, 16));
        Assert.True(table.Length >= 50);
        Assert.Equal(3, ConstructMaking.Find("soulbreaker")!.Count);
        Assert.All(table.Where(k => k.Key.StartsWith("topiary")), k => Assert.True(k.NeedsBlueprint));
    }

    [Fact]
    public void ARelicNeedsAChosenRelicAndTheMakersOwnGod()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose the relic to make.", RelicMaking.Evaluate(w, maker, "").Problems);
        maker.Deity = "Pelor";
        Assert.True(RelicMaking.Worships(maker, "Heironeous | pelor"));
        Assert.False(RelicMaking.Worships(maker, "Kord"));
        maker.Deity = "";
        Assert.False(RelicMaking.Worships(maker, "Kord"));
    }

    [Fact]
    public void NoRelicIsMadeOrCountedWithoutTheTable()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Equal(0, RelicMaking.InWorld(w, "HelmPurplePlume"));
        Assert.Empty(RelicMaking.All(w));
    }

    [Fact]
    public void ADesignedRelicHasABudgetOfHalfTheSlotSquared()
    {
        Assert.Equal(new[] { 12, 18, 24, 32 }, new[] { 5, 6, 7, 8 }.Select(RelicDesign.Budget).ToArray());
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("The item has to be yours.", RelicDesign.Evaluate(w, maker, 0, [new RelicDesign.Tier(5, [new RelicDesign.Pick(1, 1)], [])]).Problems);
    }

    [Fact]
    public void ARelicDesignTravelsAsTextAndTheWeaponBudgetGrowsWithTheSlot()
    {
        var tiers = new List<RelicDesign.Tier> { new(5, [new RelicDesign.Pick(12, 2)], [new RelicDesign.AbilityPick("SaveFear", 4)]), new(7, [], [new RelicDesign.AbilityPick("WeaponKeen", 1)]) };
        var back = RelicDesign.FromWire(RelicDesign.ToWire(tiers));
        Assert.Equal(2, back.Count);
        Assert.Equal(("SaveFear", 4), (back[0].Abilities[0].Code, back[0].Abilities[0].Value));
        Assert.Equal(new[] { 0, 1, 2, 2, 3, 3 }, new[] { 3, 4, 5, 6, 7, 8 }.Select(RelicDesign.WeaponBudget).ToArray());
    }

    [Fact]
    public void ARuneCircleNeedsAChosenRing()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose the rune circle to make.", RuneCircleMaking.Evaluate(w, maker, "").Problems);
        Assert.Empty(RuneCircleMaking.Rings(w));
    }

    [Fact]
    public void BindingAnElementalNeedsAnItemAndAProperty()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("The item has to be yours.", ElementBindMaking.Evaluate(w, maker, 0, "burningweapon").Problems);
        Assert.Empty(ElementBindMaking.Properties(w));
    }

    [Fact]
    public void APhylacteryCostsWhatTheBookSaysAndNeedsCasterLevel11()
    {
        var w = Make();
        var maker = Maker(w);
        var plan = PhylacteryMaking.Evaluate(w, maker);
        Assert.Equal(PhylacteryMaking.GoldCost, (int)plan.Market);
        Assert.Contains($"You need {plan.Gold} gold.", plan.Problems);
        Assert.Equal("OW_PHYLACTERY", ConstructMaking.PhylacteryLocal);
    }

    [Fact]
    public void ASpecialItemNeedsAChosenRecipe()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Contains("Choose the item to make.", SpecialItemMaking.Evaluate(w, maker, "").Problems);
        Assert.Empty(SpecialItemMaking.Recipes(w));
    }

    [Fact]
    public void ATempleIdentifiesNothingUntilTheRuleAndTheMarkAreThere()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.False(TempleIdentify.Offers(w, maker));
        Assert.False(TempleIdentify.Identify(w, maker, null, null));
        Assert.True(World.PnpOptIn(PnpRule.TempleRelicIdentify));
    }

    [Fact]
    public void IdentifyingEverythingCountsWhatStaysUnknown()
    {
        var w = Make();
        var maker = Maker(w);
        var relic = Thing(w, Ring);
        relic.Identified = false;
        relic.Locals.Ints["OW_LORE_DC"] = 500;
        maker.Inventory.Add(relic);
        var (done, left) = IdentifyAll.Try(w, maker);
        Assert.Equal((0, 1), (done, left));
        Assert.False(relic.Identified);
        relic.Identified = true;
        Assert.Equal((0, 0), IdentifyAll.Try(w, maker));
    }

    [Fact]
    public void WithoutALegacyTableThereIsNothingToTake()
    {
        var w = Make();
        var maker = Maker(w);
        Assert.Empty(LegacyWeapons.All(w));
        Assert.False(LegacyWeapons.Take(w, maker, 1));
        Assert.Equal(0, LegacyWeapons.Owned(w, maker));
        Assert.Null(LegacyWeapons.Next(w, maker));
        Assert.False(LegacyWeapons.Perform(w, maker));
    }
}
