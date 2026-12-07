using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 646: a feat gives other feats more uses a day (fork_featmoreuses).</summary>
public class ForkMoreUsesTests
{
    const int Giver = 5, Again = 6;

    [DataFact]
    public void AFeatGivesItsTargetsMoreUsesADayButNotAnUnlimitedOne()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var plain = new World(rm);
        var feats = plain.Resources.TwoDA("feat");
        int Find(Func<string, bool> uses) => Enumerable.Range(400, feats.RowCount - 400)
            .First(r => feats.Get(r, "LABEL").Length > 0 && !feats.Get(r, "LABEL").Contains("Smite") && uses(feats.Get(r, "USESPERDAY"))
                && feats.Get(r, "SUCCESSOR").Length == 0 && feats.Get(r, "MASTERFEAT").Length == 0);
        int limited = Find(u => u == "1"), free = Find(u => u.Length == 0);
        var source = new MemorySource("more uses");
        source.Set(ResKey.Of(ForkFeatLevels.MoreUsesTable, ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\n\n   Feat Target Uses\n0  {Giver} {limited};{free} 1\n1  {Again} {limited} 1\n"));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        var c = new Creature { Race = 6 };
        c.Feats.Add(limited);
        c.Feats.Add(free);
        Assert.Equal(1, CreatureRules.MaxFeatUses(w, c, limited));
        c.Feats.Add(Giver);
        Assert.Equal(2, CreatureRules.MaxFeatUses(w, c, limited));
        Assert.Equal(-1, CreatureRules.MaxFeatUses(w, c, free));
        c.Feats.Add(Again);
        Assert.Equal(3, CreatureRules.MaxFeatUses(w, c, limited));
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(3, CreatureRules.MaxFeatUses(w, c, limited));
    }
}
