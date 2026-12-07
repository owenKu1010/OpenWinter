using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 605: fork_skillsub Adjust and the trained-only rule, and fork_feat_take10.</summary>
public class ForkSkillSubAdjustTests
{
    const int Search = 14, Hide = 5, Lore = 7, Feat = 39050, Wizard = 10;

    static World Make(string sub, string take10 = "")
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r605");
        source.Set(ResKey.Of(ForkSkillSub.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + sub.Replace("\n", "\r\n")));
        if (take10.Length > 0) source.Set(ResKey.Of(ForkSkillIf.FeatTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + take10.Replace("\n", "\r\n")));
        rm.AddFirst(source);
        return new World(rm);
    }

    static Creature Member(World w)
    {
        var c = new Creature { Race = 6 };
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 8 });
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        c.RulesInitialised = true;
        c.Feats.Add(Feat);
        return c;
    }

    [DataFact]
    public void AdjustChangesWhatARowGivesAndALevelRowNeedsTrainingForTrainedOnlySkills()
    {
        var w = Make($"    Feat Skill UseSkill Mode Class Div Adjust Trained\n0   {Feat} {Search} {Hide} Skill **** **** -5 ****\n1   {Feat} {Lore} **** Level **** 2 **** 1\n");
        var skills = w.System<SkillSystem>();
        var c = Member(w);
        c.Skills[Hide] = 10;                                                  // Hide 10 ranks
        int hide = skills.Bonus(c, Hide), search = skills.Bonus(c, Search);
        Assert.Equal(Math.Max(0, hide - 5 - search), ForkSkillSub.Bonus(w, skills, c, Search));   // Hide's modifier less 5, if better

        // Trained 1: half the level (4) is no training, with one real rank it counts
        Assert.Equal(0, ForkSkillSub.Bonus(w, skills, c, Lore));
        c.Skills[Lore] = 1;
        Assert.Equal(3, ForkSkillSub.Bonus(w, skills, c, Lore));              // 8 / 2 less the rank it has
    }

    [DataFact]
    public void AFeatLetsItsHolderTakeTenOnItsSkill()
    {
        var w = Make("    Feat Skill UseSkill Mode Class Div Adjust Trained\n", $"    Feat Skill\n0   {Feat} {Search}\n1   {Feat} ****\n");
        var skills = w.System<SkillSystem>();
        var c = Member(w);
        Assert.True(skills.TakesTen(c, Search));
        Assert.True(skills.TakesTen(c, Hide));                                // blank Skill: every skill
        c.Feats.Remove(Feat);
        Assert.False(skills.TakesTen(c, Search));
    }
}
