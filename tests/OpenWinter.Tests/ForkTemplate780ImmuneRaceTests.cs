using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 780 (3): immunities and traits.</summary>
public class ForkTemplate780ImmuneRaceTests
{
    [DataFact]
    public void ImmunityAgainstOneRaceSleepSavesDeathAtZeroAndImmunityActs()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("template immunities 780");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n  Label LA Kind Immune SaveMod SpellImmuneAct\n0 Odd 0 2 ability_decrease@24 sleep:4 open:7\n\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Odd").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        var k = EffectConstants.Of(w);

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Odd"));
        Assert.Contains(pc.Effects, e => e.Type == k["EFFECT_TYPE_IMMUNITY"] && e.VersusRace == 24);
        int sleep = Enumerable.Range(0, w.Resources.TwoDA("spells").RowCount).First(r => w.Resources.TwoDA("spells").Get(r, "Label").Contains("Sleep", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(4, ForkTemplates.SchoolSaveMod(w, pc, sleep));

        Assert.False(ForkTemplates.DefencesOpen(w, pc));
        Assert.True(ForkTemplates.ImmuneAct(w, pc, 7));
        Assert.True(ForkTemplates.DefencesOpen(w, pc));
        Assert.False(ForkTemplates.ImmuneAct(w, pc, 8));

        Assert.Equal(-10, HitPoints.DeathThreshold(w, pc));
        pc.Locals.Ints[HitPoints.DiesAtZeroLocal] = 1;
        Assert.Equal(0, HitPoints.DeathThreshold(w, pc));
    }
}
