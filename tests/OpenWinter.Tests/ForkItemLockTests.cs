using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 360: property choices for a base item, and the lock on an item being worked on.</summary>
public class ForkItemLockTests
{
    [DataFact]
    public void ALockedItemStaysEquippedFreeAndWithItsOwnerUntilUnlocked()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Smith");
        var w = f.Server.World; var pc = session.Creature!;
        foreach (var worn in pc.Equipment.Values.ToArray()) w.Inventory.Unequip(pc, worn);
        pc.Feats.Add(45);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "SWORD")!;
        Assert.True(w.Inventory.Equip(pc, sword, 4));

        ForkItemLock.Set(w, sword, true);
        Assert.True(ForkItemLock.Locked(sword));
        Assert.NotEqual(sword, pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));      // taken off
        Assert.False(w.Inventory.Equip(pc, sword, 4));
        var chest = new Placeable { Tag = "chest" };
        w.AddToArea(chest, pc.Area!, pc.Position, 0);
        Assert.Null(w.Inventory.MoveTo(sword, chest));

        ForkItemLock.Set(w, sword, false);
        Assert.False(ForkItemLock.Locked(sword));
        Assert.True(w.Inventory.Equip(pc, sword, 4));
    }

    [DataFact]
    public void TheChoicesForABaseItemListWhatItsPropColumnAllowsMinusWhatItAlreadyHas()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Smith");
        var w = f.Server.World; var pc = session.Creature!;
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "SWORD")!;
        var all = ItemProperties.Choices(w, sword.BaseItem);
        Assert.NotEmpty(all);
        Assert.All(all, c => Assert.True(w.Inventory.Rules.AllowsProperty(sword.BaseItem, c.Type)));
        var enh = all.First(c => c.Type == ItemRules.PropEnhancement);
        Assert.NotEmpty(enh.CostValues);
        sword.Properties.Add(new ItemProperty { Type = ItemRules.PropEnhancement, CostTableValue = 1 });
        Assert.DoesNotContain(ItemProperties.Choices(w, sword.BaseItem, sword), c => c.Type == ItemRules.PropEnhancement);
    }
}

public class RacialHitDiceRuleTests
{
    [DataFact]
    public void ARaceWithHitDiceMayOnlyTakeItsRaceClassUntilThoseLevelsAreIn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Born");
        var w = f.Server.World; var pc = session.Creature!;
        var src = new OpenWinter.Game.Persistence.MemorySource("rhd347");
        string nl = "\n";
        string rows = string.Concat(Enumerable.Range(0, pc.Race).Select(i => i + " x 0 **** **** ****" + nl)) + pc.Race + " x 0 x 4 2" + nl;
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("ecl", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0" + nl + nl + "  Name LA RaceClassName RaceClass RaceHD" + nl + rows));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        Assert.NotNull(OpenWinter.Game.Progression.ProgressionRules.RacialHitDiceOwed(w, pc, 0));
        Assert.Single(OpenWinter.Game.Progression.ProgressionRules.ClassErrors(w, pc, 0, true), e => e.Message.Contains("Hit Dice come first"));
        Assert.DoesNotContain(OpenWinter.Game.Progression.ProgressionRules.ClassErrors(w, pc, 0, false), e => e.Message.Contains("Hit Dice"));
        Assert.Null(OpenWinter.Game.Progression.ProgressionRules.RacialHitDiceOwed(w, pc, 4));
    }

    /// <summary>
    /// Player report 12-07 (Arkamoi, 4 HD of Monstrous): the race's class isn't a player class, so the level after the
    /// first was refused both ways: every other class by its owed Hit Dice, its own class as not open to players.
    /// </summary>
    [DataFact]
    public void TheRaceClassIsOpenWhileItsHitDiceAreOwedEvenIfNotAPlayerClass()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Arka");
        var w = f.Server.World; var pc = session.Creature!;
        const int monstrous = 15;
        Assert.False(OpenWinter.Game.Progression.ProgressionRules.IsPlayerClass(w, monstrous));
        var src = new OpenWinter.Game.Persistence.MemorySource("rhd347m");
        string nl = "\n";
        string rows = string.Concat(Enumerable.Range(0, pc.Race).Select(i => i + " x 0 **** **** ****" + nl)) + pc.Race + " x 4 x " + monstrous + " 4" + nl;
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("ecl", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0" + nl + nl + "  Name LA RaceClassName RaceClass RaceHD" + nl + rows));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        Assert.Empty(OpenWinter.Game.Progression.ProgressionRules.ClassErrors(w, pc, monstrous, true));
        Assert.Contains(OpenWinter.Game.Progression.ProgressionRules.ClassErrors(w, pc, 4, true), e => e.Message.Contains("Hit Dice come first"));
    }
}
