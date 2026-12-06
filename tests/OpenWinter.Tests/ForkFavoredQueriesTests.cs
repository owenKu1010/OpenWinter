using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 77: the favoured enemy bonus and a skill's total against one opponent, as scripts ask them.</summary>
public class ForkFavoredQueriesTests
{
    const int Ranger = 7, Goblinoid = 12, Undead = 24;

    [DataFact]
    public void TheBonusAndTheRankCountOnlyAgainstTheFavouredEnemy()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Ranger");
        var pc = session.Creature!;
        var w = f.Server.World;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Ranger, Level = 5 });
        int feat = CombatK.FavoredEnemies.First(x => x.Race == Goblinoid).Feat;
        pc.Feats.Add(feat);
        pc.Locals.Strings[ForkFavoredEnemy.StepsLocal] = $"{feat}";
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!; goblin.Race = Goblinoid;
        var skeleton = w.Creatures.FromBlueprint("nw_goblina")!; skeleton.Race = Undead;
        int spot = w.Resources.TwoDA("skills").Find("Label", "Spot");
        int plain = CreatureRules.SkillRank(w, pc, spot);

        Assert.Equal(4, ForkFavoredQueries.Bonus(w, pc, goblin));
        Assert.Equal(0, ForkFavoredQueries.Bonus(w, pc, skeleton));
        Assert.Equal(0, ForkFavoredQueries.Bonus(w, pc, null));
        Assert.Equal(plain + 4, ForkFavoredQueries.SkillRank(w, pc, spot, goblin));
        Assert.Equal(plain, ForkFavoredQueries.SkillRank(w, pc, spot, skeleton));
        Assert.Equal(plain, ForkFavoredQueries.SkillRank(w, pc, spot, null));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(2, ForkFavoredQueries.Bonus(w, pc, goblin));                  // 1 + 5 / 5
        Assert.Equal(0, ForkFavoredQueries.Bonus(w, pc, skeleton));
        Assert.Equal(CreatureRules.SkillRank(w, pc, spot), ForkFavoredQueries.SkillRank(w, pc, spot, goblin));
    }
}
