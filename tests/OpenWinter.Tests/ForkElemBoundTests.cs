using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 582: fork_elembound, binding an elemental into a weapon or armour.</summary>
public class ForkElemBoundTests
{
    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r582");
        source.Set(ResKey.Of(ForkElemBound.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n    Label Kind Element Price CL Init Resist GroundAtk GroundDmg\r\n"
            + "0   burning weapon fire 2 9 2 **** **** **** 255\r\n1   earthbound weapon earth 1 9 **** **** 2 2 ****\r\n2   burning_armor armor fire 90000 11 **** cold:10 **** **** ****\r\n"));
        rm.AddFirst(source);
        return new World(rm);
    }

    [DataFact]
    public void ABoundItemGivesItsPropertyAndTheBindingChecksTheItem()
    {
        var w = Make();
        var c = new Creature();
        w.Register(c);
        var sword = new Item { BaseItem = 1 };
        Assert.Equal(ForkElemBound.NoSuchProperty, ForkElemBound.Bind(w, sword, "nothing", 9));
        Assert.Equal(ForkElemBound.TooLow, ForkElemBound.Bind(w, sword, "burning", 8));
        Assert.Equal(ForkElemBound.WrongKind, ForkElemBound.Bind(w, sword, "burning_armor", 11));
        Assert.Equal(ForkElemBound.Bound, ForkElemBound.Bind(w, sword, "burning", 9));
        Assert.Equal(ForkElemBound.AlreadyBound, ForkElemBound.Bind(w, sword, "earthbound", 9));
        c.Equipment[EquipSlot.RightHand] = sword;
        Assert.Equal(2, ForkElemBound.Initiative(w, c));

        var axe = new Item { BaseItem = 1 };
        axe.Locals.Strings[ForkElemBound.Local] = "earthbound";
        var foe = new Creature();
        w.Register(foe);
        Assert.Equal((2, 2), ForkElemBound.Ground(w, axe, c, foe));
        Assert.Equal((0, 0), ForkElemBound.Ground(w, sword, c, foe));

        var armour = new Item { BaseItem = 16 };
        armour.Locals.Strings[ForkElemBound.Local] = "burning_armor";
        c.Equipment[EquipSlot.Chest] = armour;
        Assert.Equal(10, ForkElemBound.Resist(w, c, CombatK.DamageCold));
        Assert.Equal(0, ForkElemBound.Resist(w, c, CombatK.DamageFire));
    }

    [DataFact]
    public void ABurningBlowSetsTheTargetOnFireUnlessItSaves()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Burner");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("r582b");
        source.Set(ResKey.Of(ForkElemBound.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n    Label Kind Element Price CL IgniteDc\r\n0   burning weapon fire 2 9 255\r\n1   plain weapon earth 1 9 ****\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        pc.Locals.Ints.Remove("OW_RULES_CLASSIC"); w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        var attacker = new Creature { CurrentHitPoints = 20, MaxHitPoints = 20 };
        w.Register(attacker);
        pc.CurrentHitPoints = pc.MaxHitPoints;
        var sword = new Item { BaseItem = 1 };
        sword.Locals.Strings[ForkElemBound.Local] = "plain";
        var a = new AttackContext { World = w, Attacker = attacker, Target = pc, Dice = new RandomDice(), Weapon = sword };
        var fire = w.System<ForkBurning>();
        for (int i = 0; i < 40; i++) ForkElemBound.Ignite(w, a, pc);
        Assert.False(fire.IsBurning(pc));                                                       // no IgniteDc
        sword.Locals.Strings[ForkElemBound.Local] = "burning";
        for (int i = 0; i < 40 && !fire.IsBurning(pc); i++) ForkElemBound.Ignite(w, a, pc);     // DC 255: only a natural 20 saves
        Assert.True(fire.IsBurning(pc));
    }

    [DataFact]
    public void TheOtherColumnsGiveWhatTheBookSays()
    {
        var w = Make();
        var source = new MemorySource("r582c");
        source.Set(ResKey.Of(ForkElemBound.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n    Label Kind CL DmgAdd Finesse Dex Dr KeepSoul FlareRounds FlareUses WhirlRounds WhirlUses WhirlSize\r\n0   fine weapon 9 fire:1d6 1 2 **** 1 **** **** **** **** ****\r\n1   stone armor 11 **** **** **** 5 **** 11 3 4 1 ****\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        var c = new Creature { CurrentHitPoints = 20, MaxHitPoints = 20 };
        w.Register(c);
        var sword = new Item { BaseItem = 1 };
        sword.Locals.Strings[ForkElemBound.Local] = "fine";
        var armour = new Item { BaseItem = 16 };
        armour.Locals.Strings[ForkElemBound.Local] = "stone";
        c.Equipment[EquipSlot.RightHand] = sword;
        c.Equipment[EquipSlot.Chest] = armour;
        var extra = Assert.Single(ForkElemBound.DmgAdd(w, sword, CombatK.DamageSlashing));
        Assert.Equal((CombatK.DamageFire, 1, 6), (extra.Type, extra.Dice, extra.Faces));
        Assert.True(ForkElemBound.Finesse(w, sword));
        Assert.Equal(2, ForkElemBound.Dexterity(w, c));
        Assert.Equal(5, ForkElemBound.Reduction(w, c));
        Assert.Equal(2, ForkElemBound.Flare(w, c));
        Assert.Equal(1, ForkElemBound.Flare(w, c));
        Assert.Equal(0, ForkElemBound.Flare(w, c));
        Assert.Equal(-1, ForkElemBound.Flare(w, c));
        var victim = new Creature();
        w.Register(victim);
        ForkElemBound.Killed(w, victim, c.Id);
        Assert.True(ForkSoulBind.IsBound(w, victim));
    }

    [DataFact]
    public void WhirlwindArmourOnceADay()                                          // request 691
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Whirler");
        var w = f.Server.World;
        var pc = session.Creature!;
        ForkBeholderTests.Table(w, ForkElemBound.Table, "  Label Kind WhirlRounds WhirlUses WhirlSize\n0 storm armor 4 1 ****\n");
        var armour = new Item { BaseItem = 16 };
        w.Register(armour);
        armour.Locals.Strings[ForkElemBound.Local] = "storm";
        pc.Equipment[EquipSlot.Chest] = armour;
        var whirl = w.System<OpenWinter.Game.Combat.ForkWhirlwind>();
        Assert.Equal(0, ForkElemBound.Whirl(w, pc));
        Assert.True(OpenWinter.Game.Combat.ForkWhirlwind.Whirling(pc));
        Assert.Equal((16, 2, 6), whirl.Strength(pc));
        Assert.Equal(0, ForkElemBound.Whirl(w, pc));                               // said again: it ends
        Assert.False(OpenWinter.Game.Combat.ForkWhirlwind.Whirling(pc));
        Assert.False(pc.Locals.Floats.ContainsKey(OpenWinter.Game.Combat.ForkWhirlwind.ReadyLocal));
        Assert.Equal(-1, ForkElemBound.Whirl(w, pc));                              // the day's one use is gone
    }
}
