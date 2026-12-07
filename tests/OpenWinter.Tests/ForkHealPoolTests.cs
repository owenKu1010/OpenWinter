using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 617: a day's pool of healing points, 5 x (1 + level).</summary>
public class ForkHealPoolTests
{
    const int Feat = 39090;

    [DataFact]
    public void ThePoolIsFiveTimesOnePlusTheLevelAndHealsOnlyWhatIsMissing()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Healer").Item1.Creature!;
        var ally = f.Join("Patient").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r617p");
        source.Set(ResKey.Of(ForkHealPool.Table, ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n   Feat Mult Plus Classes\r\n0  {Feat} 5 1 ****\r\n"));
        w.Resources.AddFirst(source);
        Assert.Equal(0, ForkHealPool.Total(w, pc, Feat));                                // no feat
        pc.Feats.Add(Feat);
        int level = Math.Max(1, pc.TotalLevel);
        Assert.Equal(5 * (1 + level), ForkHealPool.Total(w, pc, Feat));
        ally.MaxHitPoints = 100; ally.CurrentHitPoints = 90;
        Assert.Equal(10, ForkHealPool.Heal(w, pc, Feat, ally, 50));                      // only the 10 it is missing
        Assert.Equal(100, ally.CurrentHitPoints);
        Assert.Equal(5 * (1 + level) - 10, ForkHealPool.Left(w, pc, Feat));
        Assert.Equal(0, ForkHealPool.Heal(w, pc, Feat, ally, 50));                       // nothing missing, nothing spent
        ally.CurrentHitPoints = 1;
        Assert.Equal(5 * (1 + level) - 10, ForkHealPool.Heal(w, pc, Feat, ally, 9999));  // what is left, no more
        Assert.Equal(0, ForkHealPool.Left(w, pc, Feat));
        pc.Locals.Ints.Remove(ForkHealPool.UsedPrefix + Feat);                           // a rest
        Assert.Equal(5 * (1 + level), ForkHealPool.Left(w, pc, Feat));
    }
}
