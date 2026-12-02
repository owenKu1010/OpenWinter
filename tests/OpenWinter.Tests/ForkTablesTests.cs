using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 57, 58, 60, 120 and 124: burrowers by table, ceilings by area, stock and drops by table, feats that run a script, terrain for scripts.</summary>
public class ForkTablesTests
{
    static (World W, Area Area) Make(string tileset = "", bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("fork tables");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_ceiling", " Tileset Meters\n0 tall01 9.5\n");
        Table("fork_burrow", " ResRef Appearance Burrow Tremor Hunts\n0 **** 77 20 60 1\n1 zh_digger **** 10 **** ****\n");
        Table("fork_passive", " Feat Script Pnp\n0 30000 zh_always ****\n1 30001 zh_book 1\n");
        Table("fork_storestock", " Module Store Item Price Count\n0 **** shop* nw_it_gem001 500 -1\n1 **** other nw_it_gem002 **** 3\n");
        Table("fork_drops", " Module ResRef Appearance Race Tag Item Chance Count NoSummons\n0 **** **** 77 **** **** nw_it_gem001 100 2 1\n1 **** **** **** **** **** nw_it_gem002 100 1 0\n");
        rm.AddFirst(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "tables", Width = 8, Height = 8, Tileset = tileset };
        w.Register(area);
        w.Areas.Add(area);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, int appearance = 0, string resref = "")
    {
        var c = new Creature { AppearanceType = appearance, ResRef = resref, Faction = FactionTable.Commoner };
        c.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        w.Register(c);
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void ACeilingIsAsHighAsTheAreaOrItsTilesetSays()
    {
        var (w, area) = Make("TALL01");
        Assert.Equal(9.5f, CreatureRules.CeilingMetres(w, area));
        area.Locals.Floats[CreatureRules.CeilingMetresLocal] = 4f;
        Assert.Equal(4f, CreatureRules.CeilingMetres(w, area));
        area.Locals.Floats[CreatureRules.CeilingMetresLocal] = 500f;
        Assert.Equal(60f, CreatureRules.CeilingMetres(w, area));
        var (w2, plain) = Make("tin01");
        Assert.Equal(CreatureRules.CeilingHeight, CreatureRules.CeilingMetres(w2, plain));
        Assert.Equal(CreatureRules.CeilingHeight, CreatureRules.CeilingMetres(w2, null));
    }

    [DataFact]
    public void AMonsterBurrowsByItsKindUnderTheTabletopRulesOnly()
    {
        var (w, area) = Make();
        var hulk = Spawn(w, area, appearance: 77);
        Assert.Equal(20, hulk.Locals.Ints[CreatureRules.BurrowSpeedLocal]);
        Assert.Equal(60, hulk.Locals.Ints[ForkBurrow.TremorLocal]);
        Assert.Equal(1, hulk.Locals.Ints[ForkBurrow.HuntsLocal]);

        // The blueprint's row wins over the appearance's, and gives only what it lists.
        var digger = Spawn(w, area, appearance: 77, resref: "ZH_Digger");
        Assert.Equal(10, digger.Locals.Ints[CreatureRules.BurrowSpeedLocal]);
        Assert.False(digger.Locals.Ints.ContainsKey(ForkBurrow.TremorLocal));

        // Its own speed is kept.
        var own = new Creature { AppearanceType = 77, Faction = FactionTable.Commoner };
        own.Locals.Ints[CreatureRules.BurrowSpeedLocal] = 40;
        w.Register(own);
        w.AddToArea(own, area, new Vector3(4, 4, 0), 0, exact: true, enterEvent: false);
        Assert.Equal(40, own.Locals.Ints[CreatureRules.BurrowSpeedLocal]);
        Assert.False(own.Locals.Ints.ContainsKey(ForkBurrow.TremorLocal));

        Assert.False(Spawn(w, area, appearance: 78).Locals.Ints.ContainsKey(CreatureRules.BurrowSpeedLocal));
        var (classic, old) = Make(classic: true);
        Assert.False(Spawn(classic, old, appearance: 77).Locals.Ints.ContainsKey(CreatureRules.BurrowSpeedLocal));
    }

    [DataFact]
    public void IceSkatesAddSpeedOnFrozenLandOnly()
    {
        var (w, ice) = Make("tti01");
        var skater = Spawn(w, ice);
        Assert.Equal(Terrain.Frozen, ForkTerrain.Of(w, skater));
        int plain = CreatureRules.LandSpeedFeet(w, skater);
        skater.Locals.Ints[CreatureRules.IceSpeedLocal] = 60;
        Assert.Equal(plain + 60, CreatureRules.LandSpeedFeet(w, skater));

        var (w2, forest) = Make("ttf01");
        var walker = Spawn(w2, forest);
        walker.Locals.Ints[CreatureRules.IceSpeedLocal] = 60;
        Assert.Equal(plain, CreatureRules.LandSpeedFeet(w2, walker));
    }

    [DataFact]
    public void AFeatsScriptRunsWhenWhatItGaveMayBeGoneAndOnceMoreWhenTheFeatIs()
    {
        var (w, area) = Make();
        var passive = w.System<ForkPassive>();
        var ran = new List<(string Script, int Has, int Why)>();
        var c = Spawn(w, area);
        c.Feats.Add(30000);
        passive.Ran = (who, script, _, has, why) => { if (who == c) ran.Add((script, has, why)); };

        passive.Step(2f);
        Assert.Equal([("zh_always", 1, ForkPassive.Entered)], ran);
        ran.Clear();
        passive.Step(2f);
        Assert.Empty(ran);

        c.Feats.Add(30001);
        passive.Step(2f);
        Assert.Equal([("zh_book", 1, ForkPassive.Gained)], ran);
        ran.Clear();

        c.Classes[0].Level++;
        passive.Step(2f);
        Assert.Equal([("zh_always", 1, ForkPassive.Levelled), ("zh_book", 1, ForkPassive.Levelled)], ran);
        ran.Clear();

        c.IsResting = true;
        passive.Step(2f);
        Assert.Empty(ran);
        c.IsResting = false;
        passive.Step(2f);
        Assert.Equal(ForkPassive.Rested, ran[0].Why);
        ran.Clear();

        // Dead, nothing runs; standing up again, everything does.
        c.IsDead = true;
        passive.Step(2f);
        Assert.Empty(ran);
        c.IsDead = false;
        passive.Step(2f);
        Assert.Equal(2, ran.Count(r => r.Why == ForkPassive.Revived));
        ran.Clear();

        // The classic rules take the tabletop-only row back.
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        passive.Step(2f);
        Assert.Contains(("zh_book", 0, ForkPassive.RulesChanged), ran);
        Assert.Contains(("zh_always", 1, ForkPassive.RulesChanged), ran);
        ran.Clear();

        c.Feats.Remove(30000);
        passive.Step(2f);
        Assert.Equal([("zh_always", 0, ForkPassive.Lost)], ran);
        ran.Clear();

        passive.Again(c);
        passive.Step(2f);
        Assert.Empty(ran);                       // it holds no row now
        Assert.False(c.Locals.Ints.ContainsKey(ForkPassive.WhyLocal));
    }

    [DataFact]
    public void AStoreIsStockedOnceFromTheTable()
    {
        var (w, _) = Make();
        var inventory = w.System<InventorySystem>();
        var shop = new Store { Tag = "ShopOfGems" };
        w.Register(shop);
        ForkStock.Stock(w, inventory, shop);
        var gem = Assert.Single(shop.Inventory);
        Assert.True(gem.Infinite);
        Assert.Equal(500, inventory.Rules.GoldValue(gem));
        ForkStock.Stock(w, inventory, shop);
        Assert.Single(shop.Inventory);

        var other = new Store { Tag = "other" };
        w.Register(other);
        ForkStock.Stock(w, inventory, other);
        Assert.Equal(3, other.Inventory.Sum(i => i.StackSize));
        Assert.All(other.Inventory, i => Assert.False(i.Infinite));
    }

    [DataFact]
    public void WhatDiesDropsWhatTheTableListsOnce()
    {
        var (w, area) = Make();
        var inventory = w.System<InventorySystem>();
        var dragon = Spawn(w, area, appearance: 77);
        ForkStock.Drop(w, dragon);
        Assert.Equal(2, inventory.Items(dragon).Sum(i => i.StackSize));
        ForkStock.Drop(w, dragon);
        Assert.Equal(2, inventory.Items(dragon).Sum(i => i.StackSize));

        // A summoned one drops nothing where the row says so.
        var summoned = Spawn(w, area, appearance: 77);
        summoned.AssociateType = 4;
        ForkStock.Drop(w, summoned);
        Assert.Empty(inventory.Items(summoned));
    }
}
