using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 569: deities and the alignment grid.</summary>
public class ForkDeityTests
{
    [DataFact]
    public void DistanceCountsStepsAlongTheGridAndTheDiagonalIsTwo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Believer");
        var w = f.Server.World;
        var pc = session.Creature!;
        var src = new MemorySource("deity569");
        src.Set(ResKey.Of(ForkDeity.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Deity Align Pantheon Name\n0 Moradin|Mora LG Core Moradin\n1 Olidammara CN Core Olidammara\n2 Weird XX Core ****\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();

        Assert.Equal("LG", ForkDeity.AlignmentOf(w, " mora "));
        Assert.Equal("", ForkDeity.AlignmentOf(w, "Nobody"));
        pc.GoodEvil = 100; pc.LawfulChaotic = 100;                                 // lawful good
        Assert.Equal(0, ForkDeity.Distance(w, pc, "Moradin"));
        pc.LawfulChaotic = 50;                                                      // neutral good: one step
        Assert.True(ForkDeity.Near(w, pc, "Moradin"));
        pc.GoodEvil = 50;                                                           // true neutral: a diagonal, two steps
        Assert.Equal(2, ForkDeity.Distance(w, pc, "Moradin"));
        Assert.False(ForkDeity.Near(w, pc, "Moradin"));
        pc.LawfulChaotic = 0;                                                       // chaotic neutral: one step from CN
        Assert.True(ForkDeity.Near(w, pc, "Olidammara"));
        Assert.Equal(-1, ForkDeity.Distance(w, pc, "Weird"));
        Assert.Equal(-1, ForkDeity.Distance(w, pc, "Nobody"));
    }
}
