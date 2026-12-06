using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 378: feats that add to a skill (fork_feat_skill), to a kind of movement (fork_feat_speed) and the Attack column of fork_foe.</summary>
public class ForkFeatSkillTests
{
    const int SkillFeat = 39011, SpeedFeat = 39012, FoeFeat = 39013;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("feat378");
        void Table(string name, string text) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_feat_skill", $"  Feat Skill Amount\n0 {SkillFeat} Search 2\n1 {SkillFeat} 4 5\n");
        Table("fork_feat_speed", $"  Feat Kind Feet\n0 {SpeedFeat} Withdraw 5\n1 {SpeedFeat} Run 10\n");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AFeatAddsToASkillAndToAKindOfMovementUnderTheTabletopRulesOnly()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var skills = w.Resources.TwoDA("skills");
        int search = skills.Find("Label", "Search");
        Assert.True(search >= 0);
        Assert.Equal(0, ForkFeatTables.SkillBonus(w, pc, search));
        pc.Feats.Add(SkillFeat);
        Assert.Equal(2, ForkFeatTables.SkillBonus(w, pc, search));
        Assert.Equal(5, ForkFeatTables.SkillBonus(w, pc, 4));   // a row number works too

        Assert.Equal(0, ForkFeatTables.SpeedBonus(w, pc, "Withdraw"));
        pc.Feats.Add(SpeedFeat);
        Assert.Equal(5, ForkFeatTables.SpeedBonus(w, pc, "withdraw"));
        Assert.Equal(10, ForkFeatTables.SpeedBonus(w, pc, "Run"));
        Assert.Equal(0, ForkFeatTables.SpeedBonus(w, pc, "Charge"));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkFeatTables.SkillBonus(w, pc, search));
        Assert.Equal(0, ForkFeatTables.SpeedBonus(w, pc, "Run"));
    }

    [DataFact]
    public void AFoeRowWithAnAttackColumnAddsToTheAttackRollAgainstThatRaceOnly()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(foe);
        var other = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(other); other.Race = (ushort)(foe.Race == 0 ? 1 : 0);
        var src = new OpenWinter.Game.Persistence.MemorySource("foe378");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_foe", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes($"2DA V2.0\n\n  Feat Group Race Bonus Skills Damage Attack\n0 {FoeFeat} g {foe.Race} 3 **** 1 1\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeAttackBonus(w, pc, foe));
        pc.Feats.Add(FoeFeat);
        Assert.Equal(3, OpenWinter.Game.Combat.ForkClassRules.FoeAttackBonus(w, pc, foe));
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeAttackBonus(w, pc, other));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeAttackBonus(w, pc, foe));
    }
}
