using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a race changes under tabletop rules: class skills, more uses, effects versus a subtype.</summary>
public class ForkRaceGapsTests
{
    const int Race = 101, Hide = 5, Wizard = 10, FireAppearance = 60, EarthAppearance = 56, RedDragon = 49;

    static World Make(bool classic, string? uses = null)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("race gaps");
        void Set(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + text));
        var rows = string.Concat(Enumerable.Range(0, Race + 1).Select(r => $"{r} R{r} {(r == Race ? "5" : "****")}\r\n"));
        Set("racialtypes", "Label ForkClassSkills\r\n" + rows);
        Set("fork_race_uses", uses ?? $"Race Feat PerHD\r\n0 {Race} 901 5\r\n");
        Set("fork_subtype", $"Subtype Appearance\r\n0 Fire {RedDragon}\r\n");
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    [DataTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ARaceHasClassSkillsWhateverTheClass(bool classic, bool expected)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.False(ProgressionRules.IsClassSkill(w, Wizard, Hide));
        Assert.Equal(expected, ProgressionRules.IsClassSkill(w, c, Wizard, Hide));
        Assert.False(ProgressionRules.IsClassSkill(w, new Creature { Race = 6 }, Wizard, Hide));
    }

    [DataTheory]
    [InlineData(false, 4)]
    [InlineData(true, 3)]
    public void ALimitedFeatGetsAUseMorePerFiveHitDice(bool classic, int expected)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        c.Classes.Add(new CreatureClass { Class = 4, Level = 9 });
        Assert.Equal(expected, ForkRaceGaps.DailyUses(w, c, 901, 3));
        Assert.Equal(3, ForkRaceGaps.DailyUses(w, c, 900, 3));
    }

    [DataTheory]
    [InlineData(false, 1, 2, 3)]
    [InlineData(true, 3, 3, 3)]
    public void ARaceCanHaveItsOwnUsesADay(bool classic, int only, int withHitDice, int other)
    {
        var w = Make(classic, $"Race Feat PerHD Uses\r\n0 {Race} 901 **** 1\r\n1 {Race} 902 5 1\r\n2 {Race} 903 **** ****\r\n");
        var c = new Creature { Race = Race };
        c.Classes.Add(new CreatureClass { Class = 4, Level = 9 });
        Assert.Equal(only, ForkRaceGaps.DailyUses(w, c, 901, 3));
        Assert.Equal(withHitDice, ForkRaceGaps.DailyUses(w, c, 902, 3));
        Assert.Equal(other, ForkRaceGaps.DailyUses(w, c, 903, 3));
        Assert.Equal(3, ForkRaceGaps.DailyUses(w, new Creature { Race = 6 }, 901, 3));
    }

    [DataTheory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public void TheUsesLeftFollowTheRacesOwnNumber(bool classic, int expected)
    {
        var w = Make(classic);
        var feats = w.Resources.TwoDA("feat");
        int feat = Enumerable.Range(0, feats.RowCount).First(f => feats.GetInt(f, "USESPERDAY", 0) == 3 && feats.Get(f, "SUCCESSOR").Length == 0);
        w = Make(classic, $"Race Feat PerHD Uses\r\n0 {Race} {feat} **** 1\r\n");
        var c = new Creature { Race = Race };
        c.Feats.Add((ushort)feat);
        Assert.Equal(expected, CreatureRules.MaxFeatUses(w, c, feat));
        Assert.Equal(expected, CreatureRules.RemainingFeatUses(w, c, feat));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATaggedEffectCountsAgainstTheSubtype(bool classic)
    {
        var w = Make(classic);
        Creature Foe(int race, int appearance, int size) => new()
            { Race = (ushort)race, AppearanceType = appearance, Size = size, FitsSubtype = (self, tag) => ForkRaceGaps.Fits(w, self, tag) };
        Creature fire = Foe(16, FireAppearance, 4), earth = Foe(16, EarthAppearance, 4), small = Foe(16, EarthAppearance, 2), dragon = Foe(11, RedDragon, 5);
        var fireTag = new Effect { VersusRace = 16, Tag = "ZH_RACE:Fire" };
        var earthTag = new Effect { VersusRace = 16, Tag = "ZH_RACE:Earth:4" };
        // Classic: every elemental; tabletop: the subtype, whatever the race, and large ones only.
        Assert.True(EffectQueries.AppliesVersus(fireTag, fire));
        Assert.Equal(classic, EffectQueries.AppliesVersus(fireTag, earth));
        Assert.Equal(!classic, EffectQueries.AppliesVersus(fireTag, dragon));
        Assert.True(EffectQueries.AppliesVersus(earthTag, earth));
        Assert.Equal(classic, EffectQueries.AppliesVersus(earthTag, small));
        Assert.Equal(classic, EffectQueries.AppliesVersus(earthTag, fire));
        // An ordinary effect versus a race is untouched.
        Assert.True(EffectQueries.AppliesVersus(new Effect { VersusRace = 16, Tag = "ZH_RACE" }, earth));
        Assert.False(EffectQueries.AppliesVersus(fireTag, null));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEffectVersusExtraplanarCreaturesCountsAgainstThoseAwayFromHome(bool classic)
    {
        // 接口 210: OW_VersusExtraplanarEffect is versus outsiders, tagged ZH_RACE:Extraplanar.
        var w = Make(classic);
        var area = new Area { ResRef = "abyss", Tag = "abyss", Width = 1, Height = 1 };
        area.Walkmesh.Add(new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(10, 10, 0), new(0, 10, 0), 4, true);
        area.Locals.Strings[ForkPlaneRules.AreaVariable] = "abyss";
        w.Areas.Add(area);
        Creature Put(int race, string? home)
        {
            var c = new Creature { Race = (ushort)race, FitsSubtype = (self, tag) => ForkRaceGaps.Fits(w, self, tag) };
            if (home != null) c.Locals.Strings[ForkPlaneRules.HomeVariable] = home;
            w.Register(c);
            w.AddToArea(c, area, new Vector3(5, 5, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        Creature demon = Put(20, "abyss"), visitor = Put(6, null), angel = Put(20, "celestia");
        var e = new Effect { VersusRace = 20, Tag = ForkRaceGaps.ExtraplanarTag };
        // Classic: outsiders, as PRC8; tabletop: whoever is away from home, whatever the race.
        Assert.Equal(classic, EffectQueries.AppliesVersus(e, demon));
        Assert.Equal(!classic, EffectQueries.AppliesVersus(e, visitor));
        Assert.True(EffectQueries.AppliesVersus(e, angel));
        Assert.False(EffectQueries.AppliesVersus(e, null));
    }
}
