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

    [DataFact]
    public void TheModulesSpellHookRunsBeforeTheHandlerAndCanStopTheCast()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.W.EnableScripts();
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(
            "void main(){ SetLocalInt(OBJECT_SELF,\"HOOKED\",1); if (GetLocalInt(OBJECT_SELF,\"BLOCK\")) SetLocalInt(GetModule(),\"OW_SPELLHOOK_STOP\",1); }",
            "hk_test", s.W.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        s.W.Scripts.Register("hk_test", new OpenWinter.Game.Scripting.NcsProgram("hk_test", code!));
        int calls = 0;
        ForkNativeSpells.Register(ForkSystems.Templates, n => { calls++; return true; }, TestSpell);
        try
        {
            s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            s.W.Module.Locals.Strings["X2_S_UD_SPELLSCRIPT"] = "hk_test";
            var info = new SpellCastInfo { SpellId = TestSpell, CasterLevel = 5 };
            Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, info, 0));
            Assert.Equal(1, calls);
            Assert.Equal(1, s.Pc.Locals.Ints["HOOKED"]);
            s.Pc.Locals.Ints["BLOCK"] = 1;
            Assert.True(ForkNativeSpells.Handle(s.W, s.Pc, info, 0));   // taken, but the handler never ran
            Assert.Equal(1, calls);
            Assert.False(ForkNativeSpells.PreCast(s.W, s.Pc, info));
        }
        finally { ForkNativeSpells.Unregister(TestSpell); }
    }
}
