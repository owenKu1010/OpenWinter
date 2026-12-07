using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 723: other classes' favoured enemies rise too.</summary>
public class ForkRequest723Tests
{
    [DataFact]
    public void ARiseFromAnotherClassIsPlacedLikeTheRangers()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r723");
        source.Set(ResKey.Of(ForkFavoredEnemy.RiseTable, ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n    Class Level Rises NeedPrior\r\n0   4     2     ****  ****\r\n1   4     4     1     ****\r\n2   4     1     3     1\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = f.Join("Maiden").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        Assert.Equal(0, ForkFavoredEnemy.Steps(w, pc));
        pc.Classes[0].Level = 2;
        Assert.Equal(1, ForkFavoredEnemy.Steps(w, pc));
        pc.Classes[0].Level = 5;
        Assert.Equal(2, ForkFavoredEnemy.Steps(w, pc));
        // NeedPrior: counts once there is a favoured enemy besides the class's own
        pc.Feats.Add(261);
        pc.Feats.Add(262);
        Assert.Equal(5, ForkFavoredEnemy.Steps(w, pc));
    }
}
