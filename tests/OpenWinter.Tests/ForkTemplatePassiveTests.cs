using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 649: the passive columns of fork_template (saves, typed armour class, initiative, grapple, tremorsense, subtypes, immunities, attack and save progressions).</summary>
public class ForkTemplatePassiveTests
{
    [DataFact]
    public void ThePassiveColumnsGoOnWithTheTemplateAndOffWithIt()
    {
        var (f, w, pc) = ForkTemplateMoreTests.Setup(
            "  Label Kind SaveMod AC Init Grapple Tremor Subtype Immune BabProg GoodSaves\n" +
            "0 Stone 2 poison:4;illusion:3 insight:2;deflection:CHA+5 1 4 30 Earth;Water enchantment;web 3/4 none\n");
        using var _ = f;
        var classes = w.Resources.TwoDA("classes");
        int monster = Enumerable.Range(11, classes.RowCount - 11).First(r => classes.Get(r, "PlayerClass") == "0" && classes.Get(r, "AttackBonusTable").Length > 0);
        pc.Classes.Add(new CreatureClass { Class = monster, Level = 8 });
        var spells = w.Resources.TwoDA("spells");
        int charm = Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "School") == "E");
        int illusion = Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "School") == "I");
        int bab = CreatureRules.BaseAttackBonus(w, pc), will = CreatureRules.BaseSave(w, pc, 3);
        int ac = ForkBonuses.ToArmorClass(w, pc), init = ForkBonuses.ToInitiative(w, pc), grapple = pc.Locals.Ints.GetValueOrDefault(CombatSystem.BonusLocal);
        int oldBab = CreatureRules.ClassTable(w, monster, "AttackBonusTable").GetInt(7, "BAB");
        int oldWill = CreatureRules.ClassTable(w, monster, "SavingThrowTable").GetInt(7, "WillSave");

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Stone"));
        ForkTemplates.Sync(w, pc);
        int cha = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha);
        Assert.Equal(ac + 2 + Math.Max(0, cha + 5), ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(init + 1, ForkBonuses.ToInitiative(w, pc));
        Assert.Equal(grapple + 4, pc.Locals.Ints[CombatSystem.BonusLocal]);
        Assert.Equal(30, pc.Locals.Ints[ForkBurrow.TremorLocal]);
        Assert.True(ForkRaceGaps.HasSubtype(w, pc, "Earth"));
        Assert.True(ForkTemplates.ImmuneToSpell(w, pc, charm));
        Assert.False(ForkTemplates.ImmuneToSpell(w, pc, illusion));
        Assert.Equal(3, ForkTemplates.SchoolSaveMod(w, pc, illusion));
        Assert.Contains(pc.Effects, e => e.Tag == "OW_TEMPLATE_STONE" && e.Ints[1] == 4);
        Assert.Equal(bab - oldBab + 6, CreatureRules.BaseAttackBonus(w, pc));
        Assert.Equal(will - oldWill + 8 / 3, CreatureRules.BaseSave(w, pc, 3));

        ForkTemplates.Remove(w, pc, "Stone");
        Assert.Equal(ac, ForkBonuses.ToArmorClass(w, pc));
        Assert.Equal(init, ForkBonuses.ToInitiative(w, pc));
        Assert.Equal(grapple, pc.Locals.Ints.GetValueOrDefault(CombatSystem.BonusLocal));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkBurrow.TremorLocal));
        Assert.False(ForkRaceGaps.HasSubtype(w, pc, "Earth"));
        Assert.Equal(bab, CreatureRules.BaseAttackBonus(w, pc));
    }
}
