using OpenWinter.Game;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 365 part 5: the module hears of a full-moon night starting and ending.</summary>
public class ForkMoonEventTests
{
    static World NewWorld()
    {
        var w = new World(TestData.Module);
        w.EnableScripts();
        w.Register(w.Module);
        var src = "void main(){object m=GetModule();SetLocalInt(m,\"runs\",GetLocalInt(m,\"runs\")+1);}";
        var bytes = NssCompiler.Compile(src, "moon_night", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register("moon_night", new NcsProgram("moon_night", bytes!));
        w.Module.Locals.Strings[ForkMoonEvents.ScriptLocal] = "moon_night";
        return w;
    }

    static void At(World w, int day, int hour) { w.Clock.Year = 1372; w.Clock.Month = 1 + day / 28; w.Clock.Day = 1 + day % 28; w.Clock.Hour = hour; }
    static int Runs(World w) => w.Module.Locals.Ints.GetValueOrDefault("runs");

    [DataFact]
    public void TheScriptRunsWhenAFullMoonNightStartsAndWhenItEnds()
    {
        var w = NewWorld();
        var events = new ForkMoonEvents(w);
        void Tick(int day, int hour) { At(w, day, hour); events.Step(1f); }
        Tick(14, 12);                                                                  // a full-moon day, but daytime
        Assert.Equal(0, Runs(w));
        Tick(14, 20);
        Assert.Equal(1, Runs(w));
        Assert.Equal(1, w.Module.Locals.Ints[ForkMoonEvents.StateLocal]);
        Assert.True(ForkMoon.IsFullNight(w));
        Tick(14, 23); Tick(15, 2);                                                     // after midnight it is still that night
        Assert.Equal(1, Runs(w));
        Tick(15, 7);
        Assert.Equal(2, Runs(w));
        Assert.Equal(0, w.Module.Locals.Ints[ForkMoonEvents.StateLocal]);
        Tick(15, 20);                                                                  // the last full-moon day: a night again
        Assert.Equal(3, Runs(w));
        Tick(16, 3); Assert.Equal(3, Runs(w));
        Tick(16, 8); Assert.Equal(4, Runs(w));
        Tick(16, 20); Assert.Equal(4, Runs(w));                                        // no longer a full-moon day
    }

    [DataFact]
    public void TheClassicRulesNeverFireIt()
    {
        var w = NewWorld();
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        var events = new ForkMoonEvents(w);
        At(w, 14, 20); events.Step(1f);
        Assert.Equal(0, Runs(w));
    }
}
