using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>classes.2da ArcCastProg: which of a class's levels advance existing spellcasting (irregular tables).</summary>
public class CastProgressionTests
{
    const int Wizard = 10, Fighter = 4, Cleric = 2;

    /// <summary>Stock data with an ArcCastProg column; the fighter row stands in for a prestige class.</summary>
    static World Make(string prog, string? fighterDivineMod = null, string? fighterArcaneMod = null, (int Row, string Label)? spellcastingFeat = null, string? wizardLabel = null)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var lines = Encoding.Latin1.GetString(rm.Read("classes", ResType.TwoDA)!).Replace("\r", "").TrimEnd('\n').Split('\n').ToList();
        int head = lines.FindIndex(l => l.Contains("PreReqTable"));
        lines[head] += " ArcCastProg";
        for (int i = head + 1; i < lines.Count; i++)
            lines[i] = lines[i].TrimEnd() + (lines[i].TrimStart().StartsWith(Fighter + " ") ? " " + prog : " ****");
        void SetCell(List<string> table, int header, string row, string columnName, string value)
        {
            // Header tokens are the column names; data rows have the row number in front of them.
            int column = table[header].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList().IndexOf(columnName) + 1;
            int line = table.FindIndex(header + 1, l => l.TrimStart().StartsWith(row + " "));
            var cells = table[line].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            cells[column] = value;
            table[line] = string.Join(' ', cells);
        }
        if (fighterDivineMod != null) SetCell(lines, head, Fighter.ToString(), "DivSpellLvlMod", fighterDivineMod);
        if (fighterArcaneMod != null) SetCell(lines, head, Fighter.ToString(), "ArcSpellLvlMod", fighterArcaneMod);
        if (spellcastingFeat != null) SetCell(lines, head, Fighter.ToString(), "FeatsTable", "cls_feat_zzcast");
        if (wizardLabel != null)
        {
            // The Constant must name it otherwise (CLASS_TYPE_WIZARD), as the shaman's does: add the column when the stock table has none.
            if (!lines[head].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("Constant"))
            {
                lines[head] += " Constant";
                for (int i = head + 1; i < lines.Count; i++) if (lines[i].Trim().Length > 0) lines[i] = lines[i].TrimEnd() + " ****";
            }
            SetCell(lines, head, Wizard.ToString(), "Constant", "CLASS_TYPE_WIZARD");
            SetCell(lines, head, Wizard.ToString(), "Label", wizardLabel);
        }
        var source = new OpenWinter.Game.Persistence.MemorySource("cast progression");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines) + "\n"));
        if (spellcastingFeat is { } sf)
        {
            var feats = Encoding.Latin1.GetString(rm.Read("feat", ResType.TwoDA)!).Replace("\r", "").TrimEnd('\n').Split('\n').ToList();
            SetCell(feats, feats.FindIndex(l => l.TrimStart().StartsWith("LABEL")), sf.Row.ToString(), "LABEL", sf.Label);
            source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", feats) + "\n"));
            source.Set(ResKey.Of("cls_feat_zzcast", ResType.TwoDA), Encoding.Latin1.GetBytes($"2DA V2.0\n\n    FeatLabel FeatIndex\n0   Pick {sf.Row}\n"));
        }
        rm.AddFirst(source);
        return new World(rm);
    }

    /// <summary>A prestige class without a spellcasting feat advances only the matching kind, as in the original.</summary>
    [DataFact]
    public void DivineOnlyProgressionLeavesArcaneCasting()
    {
        var w = Make("****", fighterDivineMod: "1");
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = Cleric, Level = 2 });
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 4 });
        Assert.Equal(3, CreatureRules.CasterLevel(w, c, Wizard));
        Assert.Equal(6, CreatureRules.CasterLevel(w, c, Cleric));
    }

    /// <summary>
    /// PRC's way: the prestige class's ..._SPELLCASTING_... feat names the class its levels go to (here the fighter
    /// row stands in for Abjurant Champion, with the wizard picked), and no other class gets them.
    /// </summary>
    [DataTheory]
    [InlineData(3, 1, 5, 1)]
    [InlineData(1, 3, 3, 3)]
    public void SpellcastingFeatDecidesWhichClassAdvances(int wizard, int cleric, int wizardCl, int clericCl)
    {
        const int Feat = 0;
        var w = Make("****", fighterArcaneMod: "1", spellcastingFeat: (Feat, "FEAT_TEST_SPELLCASTING_WIZARD"));
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Cleric, Level = cleric });
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = wizard });
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 2 });
        c.Feats.Add(Feat);
        Assert.Equal(wizardCl, CreatureRules.CasterLevel(w, c, Wizard));
        Assert.Equal(clericCl, CreatureRules.CasterLevel(w, c, Cleric));
    }

    /// <summary>
    /// The feat may name the class by its Label, not its Constant: PRC's Sacred Fist feat for the shaman says ..._SPELLCASTING_OASHAMAN
    /// (Label OAShaman, Constant CLASS_TYPE_SHAMAN). Here the wizard's Label stands in for it (F 12-07: Shaman 3 + Sacred Fist 8 had only 2nd-level slots).
    /// </summary>
    [DataFact]
    public void SpellcastingFeatMayNameTheClassByItsLabel()
    {
        const int Feat = 0;
        var w = Make("****", fighterDivineMod: "1", fighterArcaneMod: "1", spellcastingFeat: (Feat, "FEAT_TEST_SPELLCASTING_OAWIZARD"), wizardLabel: "OAWizard");
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 8 });
        c.Feats.Add(Feat);
        Assert.Equal(11, CreatureRules.CasterLevel(w, c, Wizard));
    }

    [DataTheory]
    [InlineData("0110110110", 1, 3)] // nothing at the first level
    [InlineData("0110110110", 3, 5)]
    [InlineData("0101010101", 4, 5)] // even levels only
    [InlineData("****", 4, 3)]       // no string and no classic column: no advance
    public void AdvancesWizardCasting(string prog, int prestigeLevels, int expected)
    {
        var w = Make(prog);
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = prestigeLevels });
        Assert.Equal(expected, CreatureRules.CasterLevel(w, c, Wizard));
    }
}
