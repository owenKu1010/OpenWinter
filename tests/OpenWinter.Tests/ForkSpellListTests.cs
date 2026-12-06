using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 接口 102: spells put on a class's list (fork_spelllist), extra spells known from a filtered list (fork_spellpick),
/// extra slots at chosen levels (fork_extraslot) and the data-only casting columns of classes.2da (ForkDomainList,
/// ForkSpellbookSpont, ForkBookFirst, ForkCasterOthers).
/// </summary>
public class ForkSpellListTests
{
    const int Cleric = 2, Druid = 3, Sorcerer = 9, Wizard = 10, CureLight = 32, MageArmor = 102;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(params (int Class, int Level)[] classes)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Lists");
        var w = f.Server.World;
        var pc = session.Creature!;
        for (int a = 0; a < 6; a++) pc.Abilities[a] = 24;
        pc.Classes.Clear();
        foreach (var (cls, level) in classes) pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, pc);
        pc.SpellSlotsLeft.Clear();
        return (f, w, pc);
    }

    /// <summary>A level history for the levels the creature was made with, so that a level taken now can be taken back.</summary>
    static void Seed(Creature pc)
    {
        var history = pc.Template.GetList("LvlStatList");
        if (!pc.Template.Has("LvlStatList")) pc.Template.SetList("LvlStatList", history);
        foreach (var k in pc.Classes)
            for (int i = 0; i < k.Level; i++) history.Add(new Aurora.Formats.GffStruct().SetByte("LvlStatHitDie", 0).SetRowId("LvlStatClass", k.Class));
    }

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    /// <summary>Sets classes.2da cells, adding the columns that aren't there.</summary>
    internal static void ClassCells(World w, params (int Row, string Column, string Value)[] cells)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n');
        int h = Array.FindIndex(lines, l => l.Contains("PreReqTable"));
        var header = System.Text.RegularExpressions.Regex.Split(lines[h].Trim(), "[ \t]+").ToList();
        foreach (var col in cells.Select(c => c.Column).Distinct()) if (!header.Contains(col)) header.Add(col);
        lines[h] = "   " + string.Join(" ", header);
        List<string> Cells(string line) => System.Text.RegularExpressions.Regex.Matches(line, "\"[^\"]*\"|[^ \t]+").Select(m => m.Value).ToList();
        for (int i = h + 1; i < lines.Length; i++)
        {
            var c = Cells(lines[i]);
            if (c.Count == 0 || !int.TryParse(c[0], out int row)) continue;
            while (c.Count < header.Count + 1) c.Add("****");
            foreach (var (r, col, v) in cells) if (r == row) c[header.IndexOf(col) + 1] = v;
            lines[i] = string.Join(" ", c);
        }
        var source = new MemorySource("class cells");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines)));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    /// <summary>A first-level cleric spell of a school that isn't on the sorcerer/wizard list.</summary>
    static int ClericOnly(World w, string school)
    {
        var s = w.Resources.TwoDA("spells");
        for (int i = 0; i < s.RowCount; i++)
            if (s.Get(i, "Cleric") == "1" && s.Get(i, "Wiz_Sorc").Length == 0 && s.Get(i, "School") == school
                && s.GetInt(i, "UserType", 1) == 1 && SpellTable.Exists(w, i)) return i;
        throw new InvalidOperationException("no such spell");
    }

    [DataFact]
    public void AListRowOpensASpellOnceTheClassHasTheLevels()
    {
        var (f, w, pc) = Setup((Sorcerer, 1)); using var _ = f;
        Table(w, "fork_spelllist", $"   Feat Class MinLevel Spell SpellLevel ToClass\n0  **** {Sorcerer} 2 {CureLight} 1 ARCANE\n");
        Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, Sorcerer, CureLight));
        Assert.DoesNotContain(CureLight, CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1));
        pc.Classes[0].Level = 2;
        Assert.Equal(1, CreatureRules.SpellLevelFor(w, pc, Sorcerer, CureLight));
        Assert.Contains(CureLight, CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1));
        Assert.Single(CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1), s => s == MageArmor);
        Assert.Equal(-1, ForkSpellLists.ListLevel(w, pc, Druid, CureLight));            // ARCANE: not a divine list
        pc.Classes[0].KnownSpells[1].Add(CureLight);
        Assert.NotNull(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Sorcerer, 0, false));
    }

    [DataFact]
    public void AnExtraPickTakesANecromancySpellFromTheClericListAndKeepsIt()
    {
        var (f, w, pc) = Setup((Sorcerer, 3)); using var _ = f;
        int necro = ClericOnly(w, "N");
        Seed(pc);
        Table(w, "fork_spellpick", $"   Class Level Feat Count ToClass School Descriptor Lists MaxLevel\n0  {Sorcerer} 4 **** 1 **** N **** \"OWN Cleric\" ****\n");
        var plan = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer, ExtraSpells = { new() { necro } } });
        var pick = Assert.Single(plan.ExtraSpellPicks);
        Assert.Equal((Sorcerer, 1), (pick.LearnInto, pick.Count));
        Assert.Contains(necro, pick.Choices[1]);
        Assert.DoesNotContain(pick.Choices.Values, l => l.Contains(CureLight));          // conjuration: not this school
        Assert.DoesNotContain(plan.Errors, e => e.Code == "extra-spells");
        Assert.Equal(1, CreatureRules.SpellLevelFor(w, plan.After, Sorcerer, necro));

        var wrong = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer, ExtraSpells = { new() { CureLight } } });
        Assert.Contains(wrong.Errors, e => e.Code == "extra-spells");
        Assert.Contains(ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer }).Errors, e => e.Code == "extra-spells");

        LevelApplier.Apply(w, pc, new LevelChoice { Class = Sorcerer, ExtraSpells = { new() { necro } } }, plan);
        Assert.Contains(necro, pc.Classes[0].KnownSpells[1]);
        Assert.Equal(1, CreatureRules.SpellLevelFor(w, pc, Sorcerer, necro));
        Assert.NotNull(SpellSlots.Find(w, pc, necro, NwRules.MetaNone, Sorcerer, 0, false));
        Assert.Empty(ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer }).ExtraSpellPicks);   // level 5: none

        // Taking the level back gives the extra spell back, and the list forgets it (request 102).
        Assert.True(CreatureRules.RemoveLastLevel(w, pc));
        Assert.DoesNotContain(necro, pc.Classes[0].KnownSpells[1]);
        Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, Sorcerer, necro));
    }

    [DataFact]
    public void AnExtraPickCanBeLimitedToTheHighestLevelOrAMinimum()
    {
        var (f, w, pc) = Setup((Sorcerer, 3)); using var _ = f;
        ClericOnly(w, "N");
        Seed(pc);
        const string head = "   Class Level Feat Count ToClass School Descriptor Lists MaxLevel MinLevel Highest\n";
        Table(w, "fork_spellpick", head + $"0  {Sorcerer} 4 **** 1 **** N **** \"OWN Cleric\" **** 1 ****");
        Assert.Single(ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer }).ExtraSpellPicks);   // a level 1 spell, minimum 1: offered
        Table(w, "fork_spellpick", head + $"0  {Sorcerer} 4 **** 1 **** N **** \"OWN Cleric\" **** **** 1");
        Assert.Equal(new[] { 2 }, Assert.Single(ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer }).ExtraSpellPicks).Choices.Keys);   // only the highest level the learner casts
    }

    [DataFact]
    public void AnAsSchoolPickMakesTheChosenSpellCountAsThatSchoolForTheCharacterOnly()
    {
        var (f, w, pc) = Setup((Sorcerer, 3)); using var _ = f;
        int necro = ClericOnly(w, "N");
        Seed(pc);
        Table(w, "fork_spellpick", "   Class Level Feat Count ToClass School Descriptor Lists MaxLevel AsSchool"+"\n"+$"0  {Sorcerer} 4 **** 1 **** N **** "+"\""+"OWN Cleric"+"\""+" **** T"+"\n");
        var plan = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer, ExtraSpells = { new() { necro } } });
        Assert.DoesNotContain(plan.Errors, e => e.Code == "extra-spells");
        Assert.Equal("T", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, plan.After));
        Assert.Equal("N", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, null));
        Assert.Equal("N", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, pc));                   // the plan's copy only, until it is applied
    }

    [DataFact]
    public void AnAsSchoolPickStaysAfterTheLevelIsTakenAndGoesWhenTheLevelIsTakenBack()
    {
        var (f, w, pc) = Setup((Sorcerer, 3)); using var _ = f;
        int necro = ClericOnly(w, "N");
        Seed(pc);
        Table(w, "fork_spellpick", $"   Class Level Feat Count ToClass School Descriptor Lists MaxLevel AsSchool\n0  {Sorcerer} 4 **** 1 **** N **** \"OWN Cleric\" **** T\n");
        var choice = new LevelChoice { Class = Sorcerer, ExtraSpells = { new() { necro } } };
        LevelApplier.Apply(w, pc, choice, ProgressionRules.Plan(w, pc, choice));
        Assert.Equal("T", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, pc));          // kept on the real character once the level is taken
        Assert.Equal("N", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, null));
        Assert.True(CreatureRules.RemoveLastLevel(w, pc));
        Assert.Equal("N", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, pc));          // the level is gone, so is the school it chose
        Assert.False(pc.Locals.Strings.ContainsKey(OpenWinter.Game.Spells.SpellTable.ChosenSchoolLocal));

        // A spell the class already knew keeps its place in the list, but the school it was given still goes with the level.
        pc.Classes[0].KnownSpells[1].Add(necro);
        LevelApplier.Apply(w, pc, choice, ProgressionRules.Plan(w, pc, choice));
        Assert.Equal("T", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, pc));
        Assert.True(CreatureRules.RemoveLastLevel(w, pc));
        Assert.Contains(necro, pc.Classes[0].KnownSpells[1]);
        Assert.Equal("N", OpenWinter.Game.Spells.SpellTable.SchoolLetter(w, necro, pc));
    }

    /// <summary>
    /// Exalted Arcanist's Sanctified Spells (BoED p.61, J's reading): the exalted list opens a level or two at a time and, from the
    /// 5th level, the whole batch counts as known (the data shape in class_port\j_api_tables.py: one open row per spell and a
    /// Known 1 row at MinLevel 5).
    /// </summary>
    [DataFact]
    public void TheExaltedListOpensByLevelAndCountsAsKnownFromTheFifth()
    {
        var (f, w, pc) = Setup((Sorcerer, 1), (Wizard, 1)); using var _ = f;
        const int Fourth = CureLight;
        Table(w, "fork_spelllist", "   Feat Class MinLevel Spell SpellLevel ToClass Known\n" +
            $"0  **** {Wizard} 2 {Fourth} 4 {Sorcerer} 0\n1  **** {Wizard} 5 {Fourth} 4 {Sorcerer} 1\n");
        Assert.Equal(-1, ForkSpellLists.ListLevel(w, pc, Sorcerer, Fourth));
        pc.Classes[1].Level = 4;
        Assert.Equal(4, ForkSpellLists.ListLevel(w, pc, Sorcerer, Fourth));
        Assert.Equal(0, ForkSpellLists.GrantKnown(w, pc));                                // on the list, not yet known
        pc.Classes[1].Level = 5;
        Assert.Equal(4, ForkSpellLists.ListLevel(w, pc, Sorcerer, Fourth));               // the lowest row's level stays
        Assert.Equal(1, ForkSpellLists.GrantKnown(w, pc));
        Assert.Contains(Fourth, pc.Classes[0].KnownSpells[4]);
        Assert.Equal(0, ForkSpellLists.GrantKnown(w, pc));
    }

    [DataFact]
    public void ExtraSlotsGoToChosenLevelsAndOnlyOneToTheHighest()
    {
        var (f, w, pc) = Setup((Cleric, 4), (Wizard, 5)); using var _ = f;
        pc.Classes[0].Domain1 = 0; pc.Classes[0].Domain2 = 1;
        Seed(pc);
        Table(w, "fork_extraslot", $"   Class Level Count CountArcane MinSpellLevel HighestOnce\n0  {Cleric} **** 2 1 3 1\n");

        var unchosen = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlots = { 3, 1 } });
        Assert.Equal(new[] { Cleric, Wizard }, unchosen.ExtraSlots!.Targets);             // both cast 3rd-level spells
        Assert.Contains(unchosen.Errors, e => e.Code == "extra-slots");                    // two classes: say which
        var top = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlotClass = Cleric, ExtraSlots = { 3, 3 } });
        Assert.Contains(top.Errors, e => e.Code == "extra-slots");
        var arcane = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlotClass = Wizard, ExtraSlots = { 2 } });
        Assert.Equal(1, arcane.ExtraSlots!.Count);                                         // CountArcane
        Assert.DoesNotContain(arcane.Errors, e => e.Code == "extra-slots");

        var ch = new LevelChoice { Class = Cleric, ExtraSlotClass = Cleric, ExtraSlots = { 3, 1 } };
        var plan = ProgressionRules.Plan(w, pc, ch);
        Assert.Equal((Cleric, 2, 3), (plan.ExtraSlots!.Target, plan.ExtraSlots.Count, plan.ExtraSlots.MaxLevel));
        Assert.DoesNotContain(plan.Errors, e => e.Code == "extra-slots");
        LevelApplier.Apply(w, pc, ch, plan);
        Assert.Equal(1, CreatureRules.SpellSlotBreakdown(w, pc, Cleric, 3).Chosen);
        Assert.Equal(1, CreatureRules.SpellSlotBreakdown(w, pc, Cleric, 1).Chosen);
        Assert.Equal(0, CreatureRules.SpellSlotBreakdown(w, pc, Cleric, 2).Chosen);

        // the class is fixed now, and the highest level already has its one
        var next = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlotClass = Wizard, ExtraSlots = { 1, 2 } });
        Assert.True(next.ExtraSlots!.Fixed);
        Assert.Contains(next.Errors, e => e.Code == "extra-slots");
        var again = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlots = { 3, 2 } });
        Assert.Contains(again.Errors, e => e.Code == "extra-slots" && e.Message.Contains("highest"));

        // Taking the level back gives the slots back and frees the class.
        Assert.True(CreatureRules.RemoveLastLevel(w, pc));
        Assert.Equal(0, CreatureRules.SpellSlotBreakdown(w, pc, Cleric, 3).Chosen);
        Assert.Equal(0, CreatureRules.SpellSlotBreakdown(w, pc, Cleric, 1).Chosen);
        Assert.False(ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, ExtraSlots = { 3, 1 } }).ExtraSlots!.Fixed);
    }

    [DataFact]
    public void ADomainListClassPicksOneDomainAndCastsItsSpells()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        ClassCells(w, (Cleric, "ForkDomainList", "1"));
        var domains = w.Resources.TwoDA("domains");
        var spells = w.Resources.TwoDA("spells");
        int domain = -1, spell = -1, level = -1;
        for (int d = 0; d < domains.RowCount && spell < 0; d++)
            for (int l = 1; l <= 9 && spell < 0; l++)
                if (domains.GetInt(d, $"Level_{l}", -1) is int s and >= 0 && spells.Get(s, "Cleric").Length == 0 && SpellTable.Exists(w, s))
                    (domain, spell, level) = (d, s, l);
        Assert.True(spell >= 0);

        var plan = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Cleric, Domain1 = domain });
        Assert.Equal(1, plan.DomainCount);
        Assert.DoesNotContain(plan.Errors, e => e.Code == "domains");
        Assert.Equal(-1, plan.After.Classes[0].Domain2);

        pc.Classes.Add(new CreatureClass { Class = Cleric, Level = 17, Domain1 = domain });
        Assert.Equal(level, CreatureRules.SpellLevelFor(w, pc, Cleric, spell));
        Assert.Contains(spell, CreatureRules.ClassSpellsFor(w, pc, Cleric, level));
        Assert.Contains(spell, SpellbookRequests.Preparable(w, pc, 0, level));
    }

    [DataFact]
    public void OtherCasterLevelsAddHalfAndABookSorcererLearnsLikeAWizard()
    {
        var (f, w, pc) = Setup((Cleric, 3), (Wizard, 4)); using var _ = f;
        ClassCells(w, (Cleric, "ForkCasterOthers", "2"),
            (Sorcerer, "ForkSpellbookSpont", "1"), (Sorcerer, "SpellKnownTable", "****"), (Sorcerer, "ForkBookFirst", "2"));
        Assert.Equal(3 + 4 / 2, SpellSlots.ClassCasterLevel(w, pc, Cleric));
        Assert.Equal(4, SpellSlots.ClassCasterLevel(w, pc, Wizard));
        Assert.Equal(3, CreatureRules.CasterLevel(w, pc, Cleric));                          // slots still go by its own levels

        Assert.True(ProgressionRules.HasSpellbook(w, Sorcerer));
        pc.Classes.Clear();
        var plan = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Sorcerer });
        var pick = Assert.Single(plan.Spells);
        Assert.NotEmpty(pick.Granted[0]);
        Assert.Equal(2, pick.PerLevel[1]);

        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 1 });
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        CreatureRules.EnsureInit(w, pc);
        Assert.NotNull(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Sorcerer, 0, false));
    }

    /// <summary>Request 362: ForkAtWill classes cast their known spells without a slot, and sub-radial children of them.</summary>
    [DataFact]
    public void AnAtWillClassCastsItsKnownSpellsWithoutASlot()
    {
        const int Fighter = 4;
        var (f, w, pc) = Setup((Fighter, 5)); using var _ = f;
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        // Not marked yet: a fighter casts nothing.
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Fighter, 0, false));
        ClassCells(w, (Fighter, "ForkAtWill", "1"));
        var slot = SpellSlots.Find(w, pc, MageArmor, SpellSlots.MetaAny, -1, 0, false);
        Assert.NotNull(slot);
        Assert.True(slot!.AtWill);
        Assert.Equal(Fighter, slot.Class);
        Assert.Equal(1, slot.SpellLevel);
        Assert.True(slot.CasterLevel >= 1);
        SpellSlots.Spend(w, pc, slot);
        SpellSlots.Spend(w, pc, slot);
        Assert.NotNull(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Fighter, 0, false));   // nothing used up, any number of times
        Assert.Empty(pc.SpellSlotsLeft);
        Assert.Null(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Fighter, 0, false));       // not known
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaEmpower, Fighter, 0, false));    // no metamagic

        // A known spell with sub-radial spells casts them.
        var spells = w.Resources.TwoDA("spells");
        int parent = -1, child = -1;
        for (int i = 0; i < spells.RowCount && parent < 0; i++)
            if (spells.GetInt(i, "SubRadSpell1", -1) is int c and > 0 && SpellTable.Exists(w, c) && SpellTable.Exists(w, i)) (parent, child) = (i, c);
        Assert.True(parent >= 0);
        pc.Classes[0].KnownSpells[2].Add(parent);
        Assert.NotNull(SpellSlots.Find(w, pc, child, NwRules.MetaNone, Fighter, 0, false));
    }
}
