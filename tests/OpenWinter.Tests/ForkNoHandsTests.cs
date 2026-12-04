using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A creature without hands (MM p.26 beholder): the slots that need hands stay empty, and only scrolls and what it wears are used.</summary>
public class ForkNoHandsTests
{
    [DataFact]
    public void AHandlessCreatureWearsNoGlovesOrSwordsAndUsesOnlyScrolls()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { Tag = "eye", ResRef = "eye" };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature { Tag = "eye", MaxHitPoints = 20, CurrentHitPoints = 20, AppearanceType = 6, Race = 6 };
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassFighter, Level = 1 });
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0);
        CreatureRules.EnsureInit(w, c);
        Item Make(string resref) { var i = w.Items.FromBlueprint(resref)!; w.Register(i); w.Inventory.MoveTo(i, c); return i; }
        var sword = Make("nw_wswls001");
        var ring = Make("nw_it_mring001");
        var boots = Make("nw_it_mboots001");
        var potion = Make("nw_it_mpotion001");

        c.Locals.Ints[ForkNoHands.Local] = 1;
        Assert.True(ForkNoHands.Has(w, c));
        Assert.False(w.Inventory.Equip(c, sword, EquipSlot.Index(EquipSlot.RightHand)));
        Assert.False(w.Inventory.Equip(c, ring, EquipSlot.Index(EquipSlot.LeftRing)));
        Assert.False(w.Inventory.CanWield(c, sword));
        Assert.True(w.Inventory.Equip(c, boots, EquipSlot.Index(EquipSlot.Boots)));     // no feet are asked about
        Assert.False(ForkNoHands.MayUse(w, c, potion));
        Assert.True(ForkNoHands.MayUse(w, c, boots));
        var scroll = new Item { BaseItem = OpenWinter.Game.Inventory.ItemRules.SpellScrollBaseItem };
        Assert.True(ForkNoHands.MayUse(w, c, scroll));                                   // reading needs only eyes

        ForkNoHands.HandItem = (_, _, item) => item == potion;                          // the arcane hand's hook
        try { Assert.True(ForkNoHands.MayUse(w, c, potion)); }
        finally { ForkNoHands.HandItem = ForkNoHands.DefaultHandItem; }

        c.Locals.Ints[ForkNoHands.Local] = -1;                                           // hands after all
        Assert.True(ForkNoHands.MayEquip(w, c, sword, EquipSlot.Index(EquipSlot.RightHand)));
        Assert.True(ForkNoHands.MayUse(w, c, potion));
    }
}
