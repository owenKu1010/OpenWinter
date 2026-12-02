using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 225: items that exist for a while (Minor Creation, Summon Armor).</summary>
public class ForkTempItemsTests
{
    static (World W, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, pc);
    }

    static void Wait(World w, int seconds) { for (int i = 0; i < seconds; i++) w.Step(1f); }

    [DataFact]
    public void ItGoesWhenItsTimeIsUpAndNoStoreBuysIt()
    {
        var (w, pc) = Make();
        var sword = ForkTempItems.Create(w, pc, "nw_wswls001", 10f)!;
        var plain = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        Assert.True(ForkTempItems.IsTemporary(sword));
        Assert.False(ForkTempItems.IsTemporary(plain));
        var store = new Store { MarkUp = 150, MarkDown = 50 };
        w.Register(store);
        Assert.Equal(-1, w.Inventory.BuyPrice(store, sword, pc));
        Assert.True(w.Inventory.BuyPrice(store, plain, pc) > 0);
        Wait(w, 5);
        Assert.False(sword.IsDestroyed);
        Wait(w, 7);
        Assert.True(sword.IsDestroyed);
        Assert.False(plain.IsDestroyed);
        Assert.Null(ForkTempItems.Create(w, pc, "nw_wswls001", 0f));
    }

    [DataFact]
    public void SummonedArmorGoesOnceItHasBeenOffLongEnough()
    {
        var (w, pc) = Make();
        var armor = ForkTempItems.Create(w, pc, "nw_it_mboots001", 600f, offBody: 6f)!;   // any piece worn
        Assert.True(w.Inventory.Equip(pc, armor, EquipSlot.Index(EquipSlot.Boots)));
        Wait(w, 10);
        Assert.False(armor.IsDestroyed);                                           // worn: stays
        Assert.True(w.Inventory.Unequip(pc, armor));
        Wait(w, 3);
        Assert.True(w.Inventory.Equip(pc, armor, EquipSlot.Index(EquipSlot.Boots)));                              // back on in time
        Wait(w, 3);
        Assert.True(w.Inventory.Unequip(pc, armor));
        Wait(w, 4);
        Assert.False(armor.IsDestroyed);                                           // the first wait doesn't count
        Wait(w, 4);
        Assert.True(armor.IsDestroyed);
    }
}
