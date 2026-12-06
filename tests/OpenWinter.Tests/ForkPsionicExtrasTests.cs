using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The fork's psionics beyond the manifesting classes: power points of a race, a feat or a script; psionic focus;
/// what counts as a psionic creature; a power's choice, second augmentation and swift manifesting; class skills a
/// feat adds.
/// </summary>
public class ForkPsionicExtrasTests
{
    const int Psion = 4, MageArmor = 102, GreyRace = 7, Talent = 5, Spellcraft = 16;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int psionLevel, string powerRow = "nw_s0_magearm 2 **** **** ****", bool racial = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork psionic extras");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n");
        Table("t_book", "  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 3 25\n");
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n");
        Table("fork_powers", $"  Spell Script Augment Augment2 Choices Action\n0 {MageArmor} {powerRow}\n");
        Table("t_energy", "  Label Value\n0 **** 10\n1 **** 20\n");
        Table("fork_psifeats", $"  Feat Points\n0 {Talent} 2\n");
        Table("fork_featskills", $"  Feat Class Skill\n0 {Talent} **** {Spellcraft}\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = psionLevel > 0 ? 18 : 10;
        pc.Race = 6;
        pc.Classes.Clear();
        pc.Classes.Add(psionLevel > 0 ? new CreatureClass { Class = Psion, Level = psionLevel } : new CreatureClass { Class = 8, Level = 3 });
        CreatureRules.EnsureInit(w, pc);
        if (psionLevel > 0) pc.Classes[0].KnownSpells[1].Add(MageArmor);
        if (racial)
        {
            // Only the columns under test: the race is changed after the creature is set up.
            var races = new StringBuilder("  Label ForkPnpPowerPoints ForkPsionic\n");
            for (int i = 0; i < GreyRace; i++) races.Append($"{i} r{i} **** ****\n");
            races.Append($"{GreyRace} grey 3 1\n");
            Table("racialtypes", races.ToString());
            w.Resources.ClearCaches();
            pc.Race = GreyRace;
        }
        pc.Actions.Clear();
        return (f, w, pc);
    }

    [DataFact]
    public void ARaceAFeatAndAScriptGivePowerPointsWithoutAManifestingClass()
    {
        var (f, w, pc) = Setup(0, racial: true); using var _ = f;
        Assert.Equal(3, ForkPsionics.MaxPoints(w, pc));
        Assert.True(ForkPsionics.IsPsionic(w, pc));
        pc.Feats.Add(Talent);
        pc.Locals.Ints[ForkPsionics.LocalBonus] = 1;
        Assert.Equal((6, 6), (ForkPsionics.MaxPoints(w, pc), ForkPsionics.InnatePoints(w, pc)));
        Assert.False(ForkPsionics.Spend(w, pc, 7));                  // too few: none are taken
        Assert.Equal(6, ForkPsionics.PointsLeft(w, pc));
        Assert.True(ForkPsionics.Spend(w, pc, 4));
        Assert.Equal(2, ForkPsionics.PointsLeft(w, pc));
        CreatureRules.RestoreSpells(w, pc);
        Assert.Equal(6, ForkPsionics.PointsLeft(w, pc));
    }

    [DataFact]
    public void AWonderworkerAddsHalfPsionAndItsOwnLevelsAsPowerPointsAndPicksOneBaseClass()
    {
        var (f, w, pc) = Setup(4); using var _ = f;
        int before = ForkPsionics.MaxPoints(w, pc);
        var source = new MemorySource("psibonus");
        source.Set(ResKey.Of("fork_psibonus", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  Class Base Divisor\r\n0 30 4 2\r\n1 30 8 3\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(before, ForkPsionics.MaxPoints(w, pc));                       // no levels of the class yet
        pc.Classes.Add(new CreatureClass { Class = 30, Level = 2 });
        Assert.Equal(before + 3, ForkPsionics.MaxPoints(w, pc));                   // (4 + 2) / 2
        pc.Classes.Add(new CreatureClass { Class = 8, Level = 3 });                // a second base class: the better row counts, not the sum
        Assert.Equal(before + 3, ForkPsionics.MaxPoints(w, pc));
    }

    [DataFact]
    public void WithoutAnyOfThemACreatureIsNotPsionic()
    {
        var (f, w, pc) = Setup(0); using var _ = f;
        Assert.Equal(0, ForkPsionics.MaxPoints(w, pc));
        Assert.False(ForkPsionics.IsPsionic(w, pc));
        Assert.False(PsionicFocus.Meditate(w, pc));                   // nothing to focus
        pc.Locals.Ints[ForkPsionics.LocalPsionic] = 1;
        Assert.True(ForkPsionics.IsPsionic(w, pc));
    }

    [DataFact]
    public void FocusIsGainedOnceExpendedOnceAndEndsWithRest()
    {
        var (f, w, pc) = Setup(3); using var _ = f;
        Assert.False(PsionicFocus.Has(pc));
        Assert.False(PsionicFocus.Expend(w, pc));
        Assert.True(PsionicFocus.Gain(w, pc));
        Assert.False(PsionicFocus.Gain(w, pc));
        Assert.True(PsionicFocus.Has(pc));
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault("PRC_PsionicFocus"));   // the state PRC8's scripts share
        Assert.True(PsionicFocus.Expend(w, pc));
        Assert.False(PsionicFocus.Has(pc));
        PsionicFocus.Gain(w, pc);
        CreatureRules.RestoreSpells(w, pc);
        Assert.False(PsionicFocus.Has(pc));
    }

    [DataFact]
    public void ASecondAugmentationTakesWhatTheFirstLeavesAndAChoiceDefaultsToTheFirst()
    {
        var (f, w, pc) = Setup(5, "nw_s0_magearm 2 1 t_energy ****"); using var _ = f;
        ForkPsionics.SetAugment(pc, 2);
        ForkPsionics.SetAugment2(pc, 99);
        var slot = SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Psion, 0, false)!;
        Assert.Equal((5, 2, 2, 10), (slot.Points, slot.Augment, slot.Augment2, slot.Choice));   // 1 + 2 + 2 = manifester level 5
        Assert.False(ForkPsionics.Choose(w, pc, MageArmor, 30));
        Assert.True(ForkPsionics.Choose(w, pc, MageArmor, 20));
        slot = SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Psion, 0, false)!;
        ForkPsionics.Publish(w, pc, slot);
        Assert.Equal((20, 2), (pc.Locals.Ints.GetValueOrDefault("OW_PSI_CHOICE"), pc.Locals.Ints.GetValueOrDefault("OW_PSI_AUGMENT2_USED")));
    }

    [DataFact]
    public void ASwiftPowerHappensAtOnceAndTakesTheSwiftAction()
    {
        var (f, w, pc) = Setup(5, "nw_s0_magearm 0 **** **** Swift"); using var _ = f;
        int points = ForkPsionics.PointsLeft(w, pc);
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, MageArmor, -1, pc.Id, Location.Invalid));
        Assert.Contains(pc.Effects, e => e.SpellId == MageArmor);    // no conjuring: it is there already
        Assert.Empty(pc.Actions);
        Assert.Equal(points - 1, ForkPsionics.PointsLeft(w, pc));
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault("OW_SwiftActionUsed"));
    }

    [DataFact]
    public void AStandardPowerIsLeftToTheOrdinaryCast()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, MageArmor, -1, pc.Id, Location.Invalid));
        Assert.DoesNotContain(pc.Effects, e => e.SpellId == MageArmor);
    }

    [DataFact]
    public void AFeatAddsClassSkills()
    {
        var (f, w, pc) = Setup(3); using var _ = f;
        Assert.False(ProgressionRules.IsClassSkill(w, pc, Psion, Spellcraft));
        pc.Feats.Add(Talent);
        Assert.True(ProgressionRules.IsClassSkill(w, pc, Psion, Spellcraft));
    }
}
