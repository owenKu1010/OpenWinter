using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 731 (5, 6, 7): ability ceilings, named feats stripped, daily uses from a template.</summary>
public class ForkRequest731RaceTests
{
    [DataFact]
    public void ATemplateCapsAScoreStripsAFeatAndGivesUses()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r731");
        source.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n    Label AbilityMax    StripFeats FeatUses\r\n0   husk  Dex:10;Wis:10 408        301:2:4:5;301:3:4:9\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = f.Join("Husk").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        pc.Abilities[NwRules.AbilityDex] = 18;
        pc.Feats.Add(408);
        pc.Feats.Add(301);
        Assert.True(CreatureRules.HasFeat(w, pc, 408, ignoreUses: true));
        ForkTemplates.ApplyStage(w, pc, "husk");
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));
        Assert.False(CreatureRules.HasFeat(w, pc, 408, ignoreUses: true));
        Assert.Equal(2, CreatureRules.MaxFeatUses(w, pc, 301));
        pc.Classes[0].Level = 9;
        Assert.Equal(3, CreatureRules.MaxFeatUses(w, pc, 301));
    }
}
