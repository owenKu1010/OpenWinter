using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 637 item 1: feat.2da ForkExclusive.</summary>
public class ForkExclusiveFeatTests
{
    [DataFact]
    public void OnlyOneFeatOfAnExclusiveGroup()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r637");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   LABEL ForkExclusive\r\n0  A Heritage\r\n1  B heritage\r\n2  C ****\r\n3  D Other\r\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        Assert.Equal(0, ProgressionRules.ExclusiveClash(w, 1, new[] { 2, 0 }));
        Assert.Equal(-1, ProgressionRules.ExclusiveClash(w, 0, new[] { 0, 2, 3 }));   // itself, a feat of no group, another group
        Assert.Equal(-1, ProgressionRules.ExclusiveClash(w, 2, new[] { 0, 1 }));      // a feat of no group clashes with nothing
    }
}
