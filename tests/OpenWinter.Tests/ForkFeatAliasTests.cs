using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Requests 778 (feat.2da ForkCountsAs), 774 item 5 (ForkReqPower) and 774 item 4 / 777 item 5 (how often a feat was
/// taken). The cells are made up, on stock feats.
/// </summary>
public class ForkFeatAliasTests
{
    const int Dodge = 10, Toughness = 40, Shadowdancer = 27;

    /// <summary>The stock feat table with more columns, filled in the row named; <paramref name="multiple"/> sets its GAINMULTIPLE.</summary>
    static void Feats(World w, int filled, (string Column, string Cell)[] cells, bool multiple = false)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read("feat", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = -1;
        string[] names = [];
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0 || lines[i].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
            if (header < 0)
            {
                header = i;
                names = lines[i].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                lines[i] = lines[i].TrimEnd() + " " + string.Join(" ", cells.Select(c => c.Column));
                continue;
            }
            var parts = lines[i].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
            bool mine = int.Parse(parts[0]) == filled;
            if (mine && multiple) parts[1 + Array.FindIndex(names, n => n.Equals("GAINMULTIPLE", StringComparison.OrdinalIgnoreCase))] = "1";
            parts.AddRange(cells.Select(c => mine ? c.Cell : "****"));
            lines[i] = string.Join(" ", parts);
        }
        var s = new MemorySource("fork feat alias");
        s.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
    }

    static ModuleTransitionTests.Fixture Joined(out World w, out Creature pc)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Host");
        w = f.Server.World;
        pc = session.Creature!;
        pc.Feats.Remove(Dodge);
        pc.Feats.Remove(Toughness);
        return f;
    }

    [DataFact]
    public void AFeatCountsAsAnotherForPrerequisitesOnly()
    {
        using var f = Joined(out var w, out var pc);
        Feats(w, Toughness, [(ForkFeatAlias.Column, $"{Dodge}")]);
        var featTable = w.Resources.TwoDA("feat");
        int needsDodge = Enumerable.Range(0, featTable.RowCount).First(r => featTable.GetInt(r, "PREREQFEAT1", -1) == Dodge);
        string dodge = ProgressionRules.FeatName(w, Dodge);
        bool Asks(List<RuleError> errors) => errors.Any(e => e.Message.Contains(dodge));

        Assert.True(Asks(ProgressionRules.FeatPrerequisiteErrors(w, pc, needsDodge, new List<int>())));
        Assert.True(Asks(ProgressionRules.PrerequisiteErrors(w, pc, Shadowdancer)));
        pc.Feats.Add(Toughness);
        Assert.False(Asks(ProgressionRules.FeatPrerequisiteErrors(w, pc, needsDodge, new List<int> { Toughness })));
        Assert.False(Asks(ProgressionRules.PrerequisiteErrors(w, pc, Shadowdancer)));
        Assert.Equal([Toughness], ForkFeatAlias.Sources(w, Dodge));             // what GetHasFeat asks
        Assert.False(CreatureRules.HasFeat(w, pc, Dodge, ignoreUses: true));    // the engine's own rules don't see it
        Assert.DoesNotContain(Dodge, pc.Feats);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(Asks(ProgressionRules.FeatPrerequisiteErrors(w, pc, needsDodge, new List<int> { Toughness })));
        Assert.True(Asks(ProgressionRules.PrerequisiteErrors(w, pc, Shadowdancer)));
        Assert.Empty(ForkFeatAlias.Sources(w, Dodge));
    }

    [DataFact]
    public void AFeatMayNeedAPowerKnownOrLearntAtTheSameLevel()
    {
        using var f = Joined(out var w, out var pc);
        const int Power = 5;
        Feats(w, Toughness, [("ForkReqPower", $"{Power}")]);
        bool Asks(ICollection<int>? learning = null) => ProgressionRules.FeatPrerequisiteErrors(w, pc, Toughness, new List<int>(), null, learning)
            .Any(e => e.Message.Contains("requires the power"));

        Assert.True(Asks());
        Assert.False(Asks([Power]));
        pc.Classes[0].KnownSpells[1].Add(Power);
        Assert.False(Asks());
        pc.Classes[0].KnownSpells[1].Remove(Power);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(Asks());                                                   // PnP only
    }

    [DataFact]
    public void ARepeatedFeatIsCountedByTheLevelsThatTookIt()
    {
        using var f = Joined(out var w, out var pc);
        Assert.Equal(0, CreatureRules.FeatCount(w, pc, Toughness));
        pc.Feats.Add(Toughness);
        Assert.Equal(1, CreatureRules.FeatCount(w, pc, Toughness));

        GffStruct Level()
        {
            var feat = new GffStruct();
            feat.SetWord("Feat", Toughness);
            var level = new GffStruct();
            level.SetList("FeatList", [feat]);
            return level;
        }
        pc.Template.SetList("LvlStatList", [Level(), Level(), Level()]);
        Assert.Equal(1, CreatureRules.FeatCount(w, pc, Toughness));             // not a repeatable feat
        Feats(w, Toughness, [("ForkUnused", "****")], multiple: true);
        Assert.Equal(3, CreatureRules.FeatCount(w, pc, Toughness));
        pc.Feats.Remove(Toughness);
        Assert.Equal(0, CreatureRules.FeatCount(w, pc, Toughness));
    }
}
