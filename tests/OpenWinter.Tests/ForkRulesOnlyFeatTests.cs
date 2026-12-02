using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 232: feat.2da OW_RulesOnly, a feat picked under one rule set only.</summary>
public class ForkRulesOnlyFeatTests
{
    [DataFact]
    public void AFeatForOneRuleSetIsLockedUnderTheOther()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var source = new MemorySource("rules only feats");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   LABEL FEAT ALLCLASSESCANUSE OW_RulesOnly\n0 Both 1 1 ****\n1 PnpOnly 2 1 PNP\n2 ClassicOnly 3 1 classic\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        var pc = new Creature { RulesInitialised = true };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        bool Ok(int feat) => ProgressionRules.FeatPrerequisiteErrors(w, pc, feat, new HashSet<int>()).Count == 0;

        Assert.True(ProgressionRules.RulesAllow(w, 0) && ProgressionRules.RulesAllow(w, 1) && !ProgressionRules.RulesAllow(w, 2));
        Assert.True(Ok(0) && Ok(1) && !Ok(2));
        Assert.EndsWith("only under the classic rules.", ProgressionRules.FeatPrerequisiteErrors(w, pc, 2, new HashSet<int>())[0].Message);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(ProgressionRules.RulesAllow(w, 0) && !ProgressionRules.RulesAllow(w, 1) && ProgressionRules.RulesAllow(w, 2));
        Assert.True(Ok(0) && !Ok(1) && Ok(2));
        Assert.EndsWith("only under the PnP rules.", ProgressionRules.FeatPrerequisiteErrors(w, pc, 1, new HashSet<int>())[0].Message);
    }
}
