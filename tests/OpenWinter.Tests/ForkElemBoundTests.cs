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
            + "0   burning weapon fire 2 9 2 **** **** ****\r\n1   earthbound weapon earth 1 9 **** **** 2 2\r\n2   burning_armor armor fire 90000 11 **** cold:10 **** ****\r\n"));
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
}
