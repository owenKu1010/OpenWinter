using System.Text;
using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// classes.2da EpicLevel -1 marks a base class even when it has a prerequisite table: PRC gives every base class
/// one, holding only a script switch (VAR), and they must stay open at first level.
/// </summary>
public class PrestigeClassTests
{
    const int Fighter = 4, Shadowdancer = 27;

    /// <summary>This fork's rows (256 on) go by EpicLevel alone; a table-less row below stays a base class.</summary>
    [DataTheory]
    [InlineData(256, "10", true)]
    [InlineData(256, "-1", false)]
    [InlineData(256, "****", false)]
    [InlineData(255, "10", false)]
    public void ATablelessClassPastTheOriginalsRows(int row, string epicLevel, bool prestige)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("fork class rows");
        var rows = Enumerable.Range(0, 257).Select(i => $"{i} Class{i} 1 **** {(i == row ? epicLevel : "****")}");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n Label Name PreReqTable EpicLevel\n" + string.Join("\n", rows) + "\n"));
        rm.AddFirst(source);
        Assert.Equal(prestige, ProgressionRules.IsPrestige(new World(rm), row));
    }

    /// <summary>Stock data with the fighter row given a PRC-style table and the given EpicLevel.</summary>
    static World Make(string epicLevel)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var lines = Encoding.Latin1.GetString(rm.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n');
        var header = Regex.Split(lines.First(l => l.Contains("PreReqTable")).Trim(), "[ 	]+").ToList();
        for (int i = 0; i < lines.Length; i++)
        {
            var cells = Regex.Matches(lines[i], "\"[^\"]*\"|[^ 	]+").Select(m => m.Value).ToList();
            if (cells.Count != header.Count + 1 || cells[0] != Fighter.ToString()) continue;
            cells[header.IndexOf("PreReqTable") + 1] = "prc_fighter";
            cells[header.IndexOf("EpicLevel") + 1] = epicLevel;
            lines[i] = string.Join(" ", cells);
        }
        var source = new MemorySource("prc base class");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines)));
        source.Set(ResKey.Of("prc_fighter", ResType.TwoDA),
            Encoding.ASCII.GetBytes("2DA V2.0\n\n LABEL ReqType ReqParam1 ReqParam2\n0 ScriptVar VAR PRC_AllowFighter 0\n"));
        rm.AddFirst(source);
        return new World(rm);
    }

    static List<string> FirstLevelErrors(World w, Creature c) =>
        ProgressionRules.ClassErrors(w, c, Fighter, player: true).Select(e => e.Message).ToList();

    [DataFact]
    public void ABaseClassWithAScriptSwitchOpensAtFirstLevel()
    {
        var w = Make("-1");
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        Assert.False(ProgressionRules.IsPrestige(w, Fighter));
        Assert.True(ProgressionRules.IsPrestige(w, Shadowdancer));
        Assert.DoesNotContain(FirstLevelErrors(w, c), m => m.Contains("prestige") || m.Contains("PRC_AllowFighter"));
        // The switch still works: a script that sets it bars the class.
        c.Locals.Ints["PRC_AllowFighter"] = 1;
        Assert.Contains(FirstLevelErrors(w, c), m => m.Contains("PRC_AllowFighter"));
    }

    [DataTheory]
    [InlineData("10")]
    [InlineData("****")] // without the column's value, a prerequisite table still means prestige
    public void OtherClassesWithATableStayPrestige(string epicLevel) =>
        Assert.True(ProgressionRules.IsPrestige(Make(epicLevel), Fighter));

    /// <summary>
    /// FEAT and FEATOR rows count a player's creature skin (PRC8's class feats); a worn item, an NPC's skin and a
    /// server enforcing legal characters don't.
    /// </summary>
    [DataFact]
    public void FeatRowsCountThePlayersSkin()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var source = new MemorySource("prestige feat rows");
        source.Set(ResKey.Of(w.Resources.TwoDA("classes").Get(Shadowdancer, "PreReqTable").ToLowerInvariant(), ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n LABEL ReqType ReqParam1 ReqParam2\n0 Focus FEAT 100 ****\n1 Dodge FEATOR 10 ****\n2 Other FEATOR 8885 ****\n"));
        source.Set(ResKey.Of("iprp_feats", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n Name Label Cost FeatIndex\n0 1 Focus 1 100\n1 1 Dodge 1 10\n"));
        rm.AddFirst(source);
        var c = new Creature { Race = 6, RulesInitialised = true };
        var player = new PlayerSession { Connection = null!, PlayerName = "pc" };
        c.Player = player;
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 8 });
        var skin = new Item();
        skin.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = NwRules.IpBonusFeat, SubType = 0 });
        skin.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = NwRules.IpBonusFeat, SubType = 1 });
        int Missing() => ProgressionRules.PrerequisiteErrors(w, c, Shadowdancer).Count;
        Assert.Equal(2, Missing());
        c.Equipment[EquipSlot.CreatureArmour] = skin;
        Assert.Equal(0, Missing());
        c.Player = null;
        Assert.Equal(2, Missing());
        c.Player = player;
        var progression = w.System<ProgressionSystem>();
        progression.EnforceLegalCharacters = true;
        Assert.Equal(2, Missing());
        progression.EnforceLegalCharacters = false;
        c.Equipment.Remove(EquipSlot.CreatureArmour);
        c.Equipment[EquipSlot.Chest] = skin;
        Assert.Equal(2, Missing());
    }

    /// <summary>A feat on the player's skin meets another feat's requirement and isn't offered again at a level-up.</summary>
    [DataFact]
    public void ASkinFeatMeetsFeatRequirementsAndIsntOfferedAgain()
    {
        const int Dodge = 10, Mobility = 26;
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("skin feats");
        source.Set(ResKey.Of("iprp_feats", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Name Label Cost FeatIndex\n0 1 Dodge 1 10\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        var c = new Creature { Race = 6, RulesInitialised = true };
        c.Player = new PlayerSession { Connection = null!, PlayerName = "pc" };
        for (int a = 0; a < 6; a++) c.Abilities[a] = 14;
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        LevelPlan Next() => ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: true);
        var before = Next();
        Assert.Contains(Dodge, before.BonusFeatChoices);
        Assert.DoesNotContain(Mobility, before.BonusFeatChoices);
        var skin = new Item();
        skin.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = NwRules.IpBonusFeat, SubType = 0 });
        c.Equipment[EquipSlot.CreatureArmour] = skin;
        var after = Next();
        Assert.DoesNotContain(Dodge, after.BonusFeatChoices);
        Assert.Contains(Mobility, after.BonusFeatChoices);
    }

    /// <summary>An ability bonus written on the skin (a template's) counts for skill points and for feat requirements.</summary>
    [DataFact]
    public void ASkinAbilityBonusCountsForSkillPointsAndFeatRequirements()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var c = new Creature { Race = 6, RulesInitialised = true };
        c.Player = new PlayerSession { Connection = null!, PlayerName = "pc" };
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        int Points() => ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: true).SkillPointsGained;
        int plain = Points();
        var skin = new Item();
        skin.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = NwRules.IpAbilityBonus, SubType = NwRules.AbilityInt, CostTableValue = 4 });
        c.Equipment[EquipSlot.CreatureArmour] = skin;
        Assert.Equal(plain + 2, Points());       // Intelligence 14 is +2
    }
}
