using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Dragonkith: scales (natural armour), energy resistance by class level, and Mighty Attack's dice.</summary>
public class DragonkithTests
{
    const int Class = 300, Fire = 256;

    static byte[] Table(string text) => Encoding.ASCII.GetBytes(text.Replace("|", "\r\n"));

    [DataFact]
    public void ScalesAddTheBestOfTheSeriesAndResistanceFollowsTheClassLevel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("fork dragonkith");
        source.Set(ResKey.Of("fork_natac", ResType.TwoDA), Table("2DA V2.0||   Feat Bonus|0  27055 1|1  27056 2|"));
        source.Set(ResKey.Of("fork_resist", ResType.TwoDA), Table("2DA V2.0||   Feat Class Type MinLevel Amount|0 27059 300 256 3 5|1 27059 300 256 7 10|2 27059 300 256 9 15|"));
        w.Resources.AddFirst(source);
        Assert.Equal(0, ForkClassRules.ScaleArmor(w, pc));
        pc.Feats.Add(27055); pc.Feats.Add(27056);
        Assert.Equal(2, ForkClassRules.ScaleArmor(w, pc));                 // the series replaces itself
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Class, Level = 8 });
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Fire));      // no element chosen yet
        pc.Feats.Add(27059);
        Assert.Equal(10, ForkClassRules.FeatResistance(w, pc, Fire));
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, 32));        // cold is not fire
        pc.Classes[0].Level = 2;
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Fire));      // not yet level 3
        pc.Classes[0].Level = 9;
        Assert.Equal(15, ForkClassRules.FeatResistance(w, pc, Fire));
    }

    [DataFact]
    public void AMightyAttackIsSpentByTheFirstSwingWhetherItHitsOrNot()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var pc = session.Creature!;
        Assert.Equal(0, ForkClassRules.TakeMighty(pc));
        pc.Locals.Ints[ForkClassRules.MightyLocal] = 2;
        Assert.Equal(2, ForkClassRules.TakeMighty(pc));
        Assert.Equal(0, ForkClassRules.TakeMighty(pc));
    }

    [DataFact]
    public void AFoeCanBeNamedByAppearanceInsteadOfRace()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Slayer");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("fork foe by looks");
        source.Set(ResKey.Of("fork_foe", ResType.TwoDA), Table("2DA V2.0||   Feat Group Race Bonus Skills Damage RangedFeet Appearance|0 27070 slayer 7 2 Spot 1 30 413,414|"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(27070);
        int spot = 0;
        var skills = w.Resources.TwoDA("skills");
        for (int i = 0; i < skills.RowCount; i++) if (skills.Get(i, "Label") == "Spot") spot = i;
        var flayer = w.Creatures.FromBlueprint("nw_goblina")!; flayer.AppearanceType = 413; flayer.Race = 7;
        var beholder = w.Creatures.FromBlueprint("nw_goblina")!; beholder.AppearanceType = 417; beholder.Race = 7;   // an aberration, but not a mind flayer
        Assert.Equal(2, ForkClassRules.FoeSkillBonus(w, pc, flayer, spot));
        Assert.Equal(0, ForkClassRules.FoeSkillBonus(w, pc, beholder, spot));
    }
}
