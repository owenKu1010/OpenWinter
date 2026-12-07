using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 776: feat.2da ForkNotSubtype, subtypes that can't take the feat (tabletop rules only).</summary>
public class ForkNotSubtypeFeat776RaceTests
{
    [DataFact]
    public void ABarredSubtypeCannotTakeTheFeat()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var source = new MemorySource("barred subtype feats");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   LABEL FEAT ALLCLASSESCANUSE ForkNotSubtype\n0 EarthSense 1 1 Air;Aquatic\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        var pc = new Creature { RulesInitialised = true };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        bool Ok() => ProgressionRules.FeatPrerequisiteErrors(w, pc, 0, new HashSet<int>()).Count == 0;

        Assert.True(Ok());
        pc.Locals.Strings[ForkRaceGaps.SubtypeLocal] = "Aquatic";
        Assert.False(Ok());
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(Ok());
    }
}
