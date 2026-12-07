using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 564 item 13: an object's volume in cubic feet, by its own local first and then fork_volume.</summary>
public class ForkVolumeTests
{
    [DataFact]
    public void TheLocalWinsThenTheTableThenUnknown()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r564v");
        source.Set(ResKey.Of(ForkVolume.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Type Row Cuft\r\n0  Placeable 4 12\r\n1  Item 1 2\r\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        var chest = new Placeable { Appearance = 4 };
        var sword = new Item { BaseItem = 1 };
        var other = new Placeable { Appearance = 9 };
        Assert.Equal(12, ForkVolume.Of(w, chest));
        Assert.Equal(2, ForkVolume.Of(w, sword));
        Assert.Equal(-1, ForkVolume.Of(w, other));
        other.Locals.Ints[ForkVolume.Local] = 30;
        Assert.Equal(30, ForkVolume.Of(w, other));
        chest.Locals.Ints[ForkVolume.Local] = 5;
        Assert.Equal(5, ForkVolume.Of(w, chest));
        Assert.Equal(-1, ForkVolume.Of(w, null));
    }
}
