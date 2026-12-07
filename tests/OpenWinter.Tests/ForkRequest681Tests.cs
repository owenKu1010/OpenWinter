using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 681: feats the module's scripts are not to see under tabletop rules.</summary>
public class ForkRequest681Tests
{
    [DataFact]
    public void AHiddenFeatShowsOnlyToTheScriptsNamedAndOnlyUnderTabletopRules()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("forkscriptfeats");
        src.Set(ResKey.Of("fork_feat_save", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\n   Feat SaveType Bonus Pnp HideScript Except\n0 5266 7 2 1 1 bdd_heat;prc_npc_spawn\n1 5318 12 2 1 1 ****\n2 100 7 2 1 **** ****\n"));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.Register(w.Module);
        Assert.True(ForkScriptFeats.HiddenFrom(w, 5266, "nw_s0_fireball"));
        Assert.False(ForkScriptFeats.HiddenFrom(w, 5266, "BDD_Heat"));
        Assert.False(ForkScriptFeats.HiddenFrom(w, 5266, "prc_npc_spawn"));
        Assert.True(ForkScriptFeats.HiddenFrom(w, 5318, "bdd_heat"));
        Assert.False(ForkScriptFeats.HiddenFrom(w, 100, "nw_s0_fireball"));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkScriptFeats.HiddenFrom(w, 5266, "nw_s0_fireball"));
    }
}
