using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 621: spells a system resolves in C#, ahead of the PRC script.</summary>
public class ForkNativeSpellsTests
{
    const int TestSpell = 7771;

    [DataFact]
    public void ASystemsHandlerTakesTheCastWhileTheSystemIsOn()
    {
        using var s = new ForkManeuversTests.Scene(false);
        int calls = 0;
        ForkNativeSpells.Register(ForkSystems.Templates, n => { calls++; return true; }, TestSpell);
        try
        {
            var info = new SpellCastInfo { SpellId = TestSpell, CasterLevel = 5 };
            s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.Prc;
            Assert.False(ForkNativeSpells.Handle(s.W, s.Pc, info, 0));      // PRC version: the script runs
            Assert.Equal(0, calls);
            s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, info, 0));       // new version: the handler took it
            Assert.Equal(1, calls);
            Assert.False(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = TestSpell + 1 }, 0));   // other spells untouched
        }
        finally { ForkNativeSpells.Unregister(TestSpell); }
    }

    [DataFact]
    public void AHandlerThatReturnsFalseLetsTheScriptRun()
    {
        using var s = new ForkManeuversTests.Scene(false);
        ForkNativeSpells.Register(ForkSystems.Templates, n => false, TestSpell);
        try
        {
            s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            Assert.False(ForkNativeSpells.Handle(s.W, s.Pc, new SpellCastInfo { SpellId = TestSpell }, 0));
        }
        finally { ForkNativeSpells.Unregister(TestSpell); }
    }

    [DataFact]
    public void TheContextGivesTheDcTheTargetAndTheShapes()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.LastSpell = new SpellCastInfo { SpellId = TestSpell, CasterLevel = 9, SaveDC = 17, Target = s.Pc.Id, TargetLocation = new Location(s.Pc.Area.Id, s.Pc.Position, 0) };
        int seen = 0; int dc = 0; int burst = -1; int chain = -1;
        ForkNativeSpells.Register(ForkSystems.Templates, n =>
        {
            seen = n.CasterLevel; dc = n.Dc; burst = n.Burst(5f).Count; chain = n.Chain(3, 10f).Count;
            return true;
        }, TestSpell);
        try
        {
            s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, s.Pc.LastSpell, 0));
            Assert.Equal(9, seen);
            Assert.Equal(17, dc);
            Assert.True(burst >= 1);          // at least the caster stands in the burst
            Assert.True(chain >= 1);
        }
        finally { ForkNativeSpells.Unregister(TestSpell); }
    }
}
