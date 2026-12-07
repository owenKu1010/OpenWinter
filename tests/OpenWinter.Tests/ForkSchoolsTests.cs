using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A school a prestige class prohibits: no new spells of it, but the ones already known stay usable.</summary>
public class ForkSchoolsTests
{
    const int Wizard = 10, Cleric = 2, Evocation = 5, Banning = 0, Barring = 1, Fireball = 58, MageArmor = 102;

    static (World W, Creature C) Make(int feat)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("fork schools");
        source.Set(ResKey.Of("fork_banschool", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\n\n   Feat School NoCast\n0  {Banning} {Evocation} 0\n1  {Barring} {Evocation} 1\n"));
        rm.AddFirst(source);
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 5 });
        if (feat >= 0) c.Feats.Add(feat);
        return (new World(rm), c);
    }

    [DataFact]
    public void AProhibitedSchoolCannotBeLearnedButKnownSpellsStillCast()
    {
        var (w, c) = Make(Banning);
        Assert.False(ForkSchools.MayLearn(w, c, Wizard, Fireball));
        Assert.True(ForkSchools.MayCast(w, c, Wizard, Fireball));
        Assert.True(ForkSchools.MayLearn(w, c, Wizard, MageArmor));        // another school
        Assert.True(ForkSchools.MayLearn(w, c, Cleric, Fireball));         // arcane classes only
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkSchools.MayCast(w, c, Wizard, Fireball));         // classic: it can't be cast either
        Assert.False(ForkSchools.MayLearn(w, c, Wizard, Fireball));
    }

    [DataFact]
    public void AClassThatSaysSoAlsoStopsTheCastingAndNoFeatBansNothing()
    {
        var (w, c) = Make(Barring);
        Assert.False(ForkSchools.MayCast(w, c, Wizard, Fireball));
        var (w2, plain) = Make(-1);
        Assert.True(ForkSchools.MayLearn(w2, plain, Wizard, Fireball));
        Assert.True(ForkSchools.MayCast(w2, plain, Wizard, Fireball));
    }

    [DataFact]
    public void PrcsSchoolWindowStaysShutWhenOursChose()
    {
        var (w, c) = Make(-1);
        c.Classes[0].School = Evocation;
        Assert.True(ForkSchools.SkipsPrcWindow(w, c, "prc_pnp_shcc_s"));
        Assert.False(ForkSchools.SkipsPrcWindow(w, c, "prc_pnp_fam_s"));            // only that window
        var (w2, unchosen) = Make(-1);
        Assert.False(ForkSchools.SkipsPrcWindow(w2, unchosen, "prc_pnp_shcc_s"));   // no school yet: PRC8 asks
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkSchools.SkipsPrcWindow(w, c, "prc_pnp_shcc_s"));           // classic: PRC8's old version
    }

    // ------------------------------------------------------------------ the specialist (3.5 Player's Handbook)

    const int Abjuration = 1, Conjuration = 2, Divination = 3, Enchantment = 4, Illusion = 6;

    static (World W, Creature C, CreatureClass Cc) Specialist(int school, params int[] barred)
    {
        var (w, c) = Make(-1);
        var cc = c.Classes[0];
        cc.School = school;
        cc.Barred.AddRange(barred);
        c.Abilities[NwRules.AbilityInt] = 18;
        return (w, c, cc);
    }

    [DataFact]
    public void ASpecialistGivesUpTwoSchoolsADivinerOneAndNeverDivination()
    {
        var (w, _, _) = Specialist(Evocation);
        Assert.Equal(2, ForkSchools.BarredNeeded(w, Evocation));
        Assert.Equal(1, ForkSchools.BarredNeeded(w, Divination));
        Assert.Equal(0, ForkSchools.BarredNeeded(w, 0));
        Assert.Null(ForkSchools.BarredError(w, Evocation, [Conjuration, Illusion]));
        Assert.NotNull(ForkSchools.BarredError(w, Evocation, [Conjuration]));
        Assert.NotNull(ForkSchools.BarredError(w, Evocation, [Conjuration, Conjuration]));
        Assert.NotNull(ForkSchools.BarredError(w, Evocation, [Conjuration, Evocation]));
        Assert.NotNull(ForkSchools.BarredError(w, Evocation, [Conjuration, Divination]));
        Assert.Null(ForkSchools.BarredError(w, Divination, [Evocation]));
        for (int school = 1; school <= 8; school++) Assert.Null(ForkSchools.BarredError(w, school, ForkSchools.DefaultBarred(w, school)));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkSchools.BarredNeeded(w, Evocation));
    }

    [DataFact]
    public void ABarredSchoolIsNeitherLearnedNorCastByThatClass()
    {
        var (w, c, _) = Specialist(Evocation, Conjuration, Illusion);
        Assert.False(ForkSchools.MayLearn(w, c, Wizard, MageArmor));       // conjuration
        Assert.False(ForkSchools.MayCast(w, c, Wizard, MageArmor));
        Assert.True(ForkSchools.MayCast(w, c, Wizard, Fireball));
        Assert.True(ForkSchools.MayCast(w, c, Cleric, MageArmor));         // another class isn't bound
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(ForkSchools.MayCast(w, c, Wizard, MageArmor));         // classic: only the fixed opposite counts
    }

    [DataFact]
    public void TheSpecialistsExtraSlotTakesOnlyItsSpecialty()
    {
        var (w, c, cc) = Specialist(Evocation, Conjuration, Illusion);
        int slots = CreatureRules.SpellSlots(w, c, Wizard, 3);
        cc.School = 0;
        Assert.Equal(slots - 1, CreatureRules.SpellSlots(w, c, Wizard, 3));
        cc.School = Evocation;
        Assert.Equal(0, CreatureRules.SpellSlots(w, c, Wizard, 4));          // no level of its own, no extra slot there
        int other = Enumerable.Range(0, 800).First(s => OpenWinter.Game.Spells.SpellTable.School(w, s) == Abjuration);
        while (cc.Memorized[3].Count < slots) cc.Memorized[3].Add((-1, 0, false));
        for (int i = 0; i < slots - 1; i++)
        {
            Assert.True(ForkSchools.FitsSpecialistSlots(w, c, 0, 3, i, other));
            cc.Memorized[3][i] = (other, 0, true);
        }
        Assert.False(ForkSchools.FitsSpecialistSlots(w, c, 0, 3, slots - 1, other));   // the last one is the specialty's
        Assert.True(ForkSchools.FitsSpecialistSlots(w, c, 0, 3, slots - 1, Fireball));
        Assert.True(ForkSchools.FitsSpecialistSlots(w, c, 0, 3, 0, other));             // swapping a filled slot is fine
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(slots - 1, CreatureRules.SpellSlots(w, c, Wizard, 3));
    }

    [DataFact]
    public void ScrollsAndWandsOfABarredSchoolStayUnused()
    {
        var (w, c, _) = Specialist(Evocation, Conjuration, Illusion);
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = Enumerable.Range(0, iprp.RowCount).First(r => iprp.GetInt(r, "SpellIndex", -1) == MageArmor);
        Item Holding(int baseItem)
        {
            var item = new Item { BaseItem = baseItem, StackSize = 1, ResRef = "t", Tag = "t" };
            item.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = 15, SubType = row });
            return item;
        }
        Assert.True(ForkSchools.ItemBarred(w, c, Holding(75)));              // a scroll
        Assert.True(ForkSchools.ItemBarred(w, c, Holding(46)));              // a wand
        Assert.False(ForkSchools.ItemBarred(w, c, Holding(49)));             // a potion is neither
        c.Classes.Add(new CreatureClass { Class = 9, Level = 1 });           // a sorcerer's list has mage armor
        Assert.False(ForkSchools.ItemBarred(w, c, Holding(75)));
    }

    [DataFact]
    public void CreatingASpecialistAsksForTheBarredSchoolsAndKeepsThem()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var n = ProgressionTests.Spec(w, 1, Wizard);
        n.Level.School = Evocation;
        n.Level.Barred = [];
        n.Level.Spells.Clear();
        var refused = OpenWinter.Game.Progression.CharacterFactory.Build(w, n);
        Assert.Contains(refused.Errors, e => e.Message.Contains("give up"));
        n.Level.Barred = [Conjuration, Enchantment];
        n.Level = OpenWinter.Game.Progression.PackageBuilder.Complete(w, OpenWinter.Game.Progression.ChargenRequests.Blank(w, n), n.Level);
        var built = OpenWinter.Game.Progression.CharacterFactory.Build(w, n);
        Assert.True(built.Ok, string.Join("; ", built.Errors.Select(e => e.Message)));
        var pc = w.Creatures.FromTemplate(OpenWinter.Aurora.Formats.Gff.Read(OpenWinter.Aurora.Formats.Gff.Write(built.Bic!, "BIC ")));
        var cc = pc.Classes[0];
        Assert.Equal([Conjuration, Enchantment], cc.Barred);                 // saved with the class
        var known = cc.KnownSpells.SelectMany(l => l).Select(s => OpenWinter.Game.Spells.SpellTable.School(w, s)).ToList();
        Assert.NotEmpty(known);
        Assert.DoesNotContain(Conjuration, known);
        Assert.DoesNotContain(Enchantment, known);
    }
}
