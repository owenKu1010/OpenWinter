using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A player's picks written to a file and read back, also where the module's rows moved.</summary>
public class BuildFileTests
{
    static TwoDA Table(params string[] labels)
    {
        var text = new StringBuilder("2DA V2.0\n\n Label\n");
        for (int i = 0; i < labels.Length; i++) text.Append(i).Append(' ').Append(labels[i]).Append('\n');
        return TwoDA.Parse(Encoding.ASCII.GetBytes(text.ToString()));
    }

    static readonly Dictionary<string, TwoDA> Home = new()
    {
        ["classes"] = Table("Fighter", "Wizard"), ["packages"] = Table("FighterPack", "WizardPack"),
        ["skills"] = Table("Concentration", "Lore"), ["feat"] = Table("Alertness", "Dodge", "Mobility"),
        ["spells"] = Table("MageArmor", "MagicMissile"), ["domains"] = Table("Air", "War"),
        ["spellschools"] = Table("General", "Evocation"), ["racialtypes"] = Table("Elf", "Human"),
    };

    static LevelChoice Sample() => new()
    {
        Class = 1, Package = 1, Ability = 3, Skills = { [0] = 4, [1] = 2 }, Feats = { 2, 0 },
        Spells = { [1] = new() { 1, 0 } }, Domain1 = 1, School = 1, Familiar = 2, FamiliarName = "阿喵",
    };

    static string Write(LevelChoice ch) => BuildFile.Export(t => Home[t], (t, i) => "名称" + i, "测试模组", ch, new[] { 8, 14, 14, 16, 12, 10 }, 85, 15, 1);

    static ImportedBuild Read(string text, Dictionary<string, TwoDA>? tables = null)
    {
        var read = BuildFile.Import(text, t => (tables ?? Home)[t], out var error);
        Assert.Equal("", error);
        return read!;
    }

    [Fact]
    public void ComesBackAsItWasWritten()
    {
        var r = Read(Write(Sample()));
        var c = r.Choice;
        Assert.Equal((1, 1, 3, 1, -1, 1, 2, "阿喵"), (c.Class, c.Package, c.Ability, c.Domain1, c.Domain2, c.School, c.Familiar, c.FamiliarName));
        Assert.Equal(new Dictionary<int, int> { [0] = 4, [1] = 2 }, c.Skills);
        Assert.Equal(new[] { 2, 0 }, c.Feats);
        Assert.Equal(new[] { 1, 0 }, c.Spells[1]);
        Assert.Equal(new[] { 8, 14, 14, 16, 12, 10 }, r.Abilities);
        Assert.Equal((85, 15, 1), (r.LawChaos, r.GoodEvil, r.Race));
        Assert.Empty(r.Missing);
        Assert.Contains("名称1", Write(Sample())); // readable, not escaped
    }

    [Fact]
    public void FollowsRowsThatMovedAndReportsWhatIsGone()
    {
        var other = new Dictionary<string, TwoDA>(Home)
        {
            ["classes"] = Table("Fighter", "Rogue", "wizard"),
            ["feat"] = Table("Mobility", "Dodge"),                // Alertness is gone
        };
        var r = Read(Write(Sample()), other);
        Assert.Equal(2, r.Choice.Class);
        Assert.Equal(new[] { 0 }, r.Choice.Feats);
        Assert.Contains("feat: 名称0", r.Missing);
    }

    [Theory]
    [InlineData("not json", "not valid JSON")]
    [InlineData("{}", "not an OpenWinter build")]
    [InlineData("{\"format\":\"openwinter-build\",\"version\":99}", "another version")]
    [InlineData("{\"format\":\"openwinter-build\",\"version\":1}", "names no class")]
    [InlineData("{\"format\":\"openwinter-build\",\"version\":1,\"class\":{\"id\":9,\"label\":\"Bard\"}}", "doesn't have")]
    public void RefusesWhatItCannotUse(string text, string why)
    {
        Assert.Null(BuildFile.Import(text, t => Home[t], out var error));
        Assert.Contains(why, error);
    }

    [Fact]
    public void BoundsNumbersFromSomeoneElsesFile()
    {
        var r = Read("{\"format\":\"openwinter-build\",\"version\":1,\"class\":{\"id\":0,\"label\":\"Fighter\"},\"abilityRaised\":40," +
                     "\"familiar\":99999,\"familiarName\":\"" + new string('a', 500) + "\",\"abilities\":[1,2,3]," +
                     "\"skills\":[{\"id\":0,\"label\":\"Concentration\",\"ranks\":2000000000},{\"id\":1,\"label\":\"Lore\",\"ranks\":-5}]}");
        Assert.Equal((-1, 255, 32), (r.Choice.Ability, r.Choice.Familiar, r.Choice.FamiliarName.Length));
        Assert.Equal(new Dictionary<int, int> { [0] = 127 }, r.Choice.Skills);
        Assert.Null(r.Abilities);
        Assert.Null(BuildFile.Import(new string(' ', BuildFile.MaxLength + 1), t => Home[t], out var error));
        Assert.Contains("too large", error);
    }

    [Fact]
    public void AClassPlanGivesTheLevelAfterTheOnesTheCharacterHasTaken()
    {
        var plan = new ClassPlanFile { Name = "p", ExistingName = "Testa", ExistingLevel = 3 };
        plan.Levels.Add(new LevelChoice { Class = 1, Feats = { 2 } });
        plan.Levels.Add(new LevelChoice { Class = 0, Feats = { 1 } });
        var text = plan.ToJson().ToJsonString();

        // a character of level 3 takes the plan's first level, one of level 4 its second
        var first = BuildFile.Import(text, t => Home[t], out var error, 3)!;
        Assert.Equal((1, 1), (first.Choice.Class, first.PlanLevel));
        Assert.Equal(new[] { 2 }, first.Choice.Feats);
        Assert.Equal(0, BuildFile.Import(text, t => Home[t], out error, 4)!.Choice.Class);
        Assert.Null(BuildFile.Import(text, t => Home[t], out error, 5));       // past its end
        Assert.Contains("no level", error);
        Assert.Null(BuildFile.Import(text, t => Home[t], out error, 2));       // already behind the character
        Assert.Contains("already behind", error);
        // without a level count (a place that only reads build files) a plan is not one
        Assert.Null(BuildFile.Import(text, t => Home[t], out error));
        Assert.Contains("not an OpenWinter build", error);

        // a plan for a new character is level 1 first, with its scores, alignment and race
        var fresh = new ClassPlanFile { NewStart = new NewCharacter { Race = 1, LawChaos = 20, GoodEvil = 80, Abilities = [8, 14, 14, 16, 12, 10] } };
        fresh.Levels.Add(new LevelChoice { Class = 1 });
        var made = BuildFile.Import(fresh.ToJson().ToJsonString(), t => Home[t], out error, 0)!;
        Assert.Equal((1, 1, 20, 80), (made.Race, made.Choice.Class, made.LawChaos, made.GoodEvil));
        Assert.Equal(new[] { 8, 14, 14, 16, 12, 10 }, made.Abilities);
    }
}
