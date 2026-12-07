using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 149: under the tabletop rules a domain's spells come from fork_dom_pnp where it differs.</summary>
public class DomainSpellOverrideTests
{
    static void Table(World w, string name, string rows)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Domain Level SpellID\r\n" + rows));
        w.Resources.AddFirst(source);
    }

    [DataFact]
    public void TheTabletopDomainSpellsReplaceThe2daOnlyUnderTheTabletopRules()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        var domains = w.Resources.TwoDA("domains");
        // Two domains with a spell at some level, read before the tables go in.
        var have = Enumerable.Range(0, domains.RowCount).Where(d => domains.Get(d, "Label").Length > 0 && domains.GetInt(d, "Level_1", -1) >= 0
            && domains.GetInt(d, "Level_2", -1) >= 0).Take(2).ToList();
        Assert.Equal(2, have.Count);
        int byRow = have[0], byLabel = have[1];
        int was1 = domains.GetInt(byRow, "Level_1", -1), was2 = domains.GetInt(byRow, "Level_2", -1), wasLabel = domains.GetInt(byLabel, "Level_1", -1);
        const int Aid = 1, AnimateDead = 2, Missing = 60000;
        Assert.False(SpellTable.Exists(w, Missing));

        Table(w, ForkDomainSpells.Table30, $"0 {byRow} 1 {AnimateDead}\r\n");
        Table(w, ForkDomainSpells.PnpTable, $"0 {byRow} 1 {Aid}\r\n1 {byRow} 2 ****\r\n2 {domains.Get(byLabel, "Label")} 1 {AnimateDead}\r\n3 {byLabel} 2 {Missing}\r\n");

        Assert.Equal(Aid, ForkDomainSpells.Spell(w, byRow, 1));
        Assert.Equal(-1, ForkDomainSpells.Spell(w, byRow, 2));
        Assert.Equal(AnimateDead, ForkDomainSpells.Spell(w, byLabel, 1));
        // A row whose spell does not exist is not written: the 2DA stands.
        Assert.Equal(domains.GetInt(byLabel, "Level_2", -1), ForkDomainSpells.Spell(w, byLabel, 2));
        Assert.True(ForkDomainSpells.Grants(w, byRow, byLabel, 1, AnimateDead));
        Assert.False(ForkDomainSpells.Grants(w, byRow, -1, 1, was1 == Aid ? -1 : was1));

        w.Module.Locals.Ints[ForkEdition.Variable] = 1;
        Assert.Equal(AnimateDead, ForkDomainSpells.Spell(w, byRow, 1));
        Assert.Equal(-1, ForkDomainSpells.Spell(w, byRow, 2));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(was1, ForkDomainSpells.Spell(w, byRow, 1));
        Assert.Equal(was2, ForkDomainSpells.Spell(w, byRow, 2));
        Assert.Equal(wasLabel, ForkDomainSpells.Spell(w, byLabel, 1));
    }

    /// <summary>F8-78: the domain's description says which spells the tabletop rules give, since its text lists the classic ones.</summary>
    [DataFact]
    public void TheDescriptionNamesTheTabletopDomainSpells()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        var domains = w.Resources.TwoDA("domains");
        int changed = Enumerable.Range(0, domains.RowCount).First(d => domains.Get(d, "Label").Length > 0 && domains.GetInt(d, "Level_1", -1) >= 0);
        int same = Enumerable.Range(0, domains.RowCount).First(d => d != changed && domains.Get(d, "Label").Length > 0);
        const int Aid = 1;
        Table(w, ForkDomainSpells.PnpTable, $"0 {changed} 1 {Aid}\r\n");

        string line = ForkDomainSpells.TabletopLine(w, changed);
        Assert.Contains("1 环 " + OpenWinter.Game.Progression.ProgressionRules.SpellName(w, Aid), line);
        Assert.Equal("", ForkDomainSpells.TabletopLine(w, same));   // nothing differs: the text already says it
        var described = OpenWinter.Game.Progression.ChargenData.Describe(w, "domain", changed);
        Assert.EndsWith(line, (string)described.GetType().GetProperty("text")!.GetValue(described)!);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal("", ForkDomainSpells.TabletopLine(w, changed));
    }
}
