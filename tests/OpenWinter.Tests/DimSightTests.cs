using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Sight in poor light (tabletop rules): a quarter of the range, times the low-light multiple.</summary>
public class DimSightTests
{
    [DataFact]
    public void LowLightSeesFartherInPoorLight()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Elf");
        var pc = session.Creature!;
        var area = pc.Area!;
        pc.Feats.Remove(CreatureRules.FeatDarkvision);
        pc.Feats.Remove(CreatureRules.FeatLowLightVision);

        area.Are.SetDWord("Flags", 0u);                       // outdoors
        area.Are.SetByte("DayNightCycle", 0);
        area.Are.SetByte("IsNight", 0);
        Assert.False(ForkDimSight.Dim(w, area));
        Assert.Equal(40f, ForkDimSight.ObserverRange(w, pc, 40f));     // daylight: the usual range

        area.Are.SetByte("IsNight", 1);
        Assert.True(ForkDimSight.Dim(w, area));
        Assert.Equal(10f, ForkDimSight.ObserverRange(w, pc, 40f));     // a quarter
        pc.Feats.Add(CreatureRules.FeatLowLightVision);
        Assert.Equal(CreatureRules.LowLightScale(w, pc) * 10f, ForkDimSight.ObserverRange(w, pc, 40f));
        Assert.Equal(2, CreatureRules.LowLightScale(w, pc));

        w.Module.Locals.Ints[ForkDimSight.PercentLocal] = 50;
        Assert.Equal(40f, ForkDimSight.ObserverRange(w, pc, 40f));     // never past the usual range
        w.Module.Locals.Ints.Remove(ForkDimSight.PercentLocal);

        area.Are.SetDWord("Flags", 1u);                       // interiors keep their own lighting
        Assert.Equal(40f, ForkDimSight.ObserverRange(w, pc, 40f));
        area.Are.SetDWord("Flags", 0u);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(40f, ForkDimSight.ObserverRange(w, pc, 40f));
    }
}
