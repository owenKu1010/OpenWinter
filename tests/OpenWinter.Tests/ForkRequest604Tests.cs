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

/// <summary>Request 604, second batch: specialist variants, sun-and-moon slots, transmutable memory.</summary>
public class ForkRequest604Tests
{
    const int Human = 6, Wizard = 10;

    static (World, Creature, CreatureClass) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("request 604");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Wizard} {ForkSchools.SpecialistSlotName} **** CASTING **** 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level SpecialistSlots ExtraOpposed TopSlots SunMoon TransmuteMemory\n" +
            $"0   Focused **** **** {Wizard} ALT **** **** **** **** **** 0 2 1 0 0 0\n" +
            $"1   Plain **** **** {Wizard} ALT {ForkSchools.SpecialistSlotName} **** **** **** **** 0 0 0 1 1 1\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Wizard));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        var cc = c.Classes.First(k => k.Class == Wizard);
        cc.Level = 6;
        cc.School = 5;      // evocation
        c.Abilities[NwRules.AbilityInt] = 18;
        return (w, c, cc);
    }

    [DataFact]
    public void VariantsChangeTheSpecialistsSlotsAndOpposedSchools()
    {
        var (w, c, cc) = Make();
        int slots1 = CreatureRules.SpellSlots(w, c, Wizard, 1), top = CreatureRules.SpellSlots(w, c, Wizard, 3);
        Assert.Equal(1, ForkSchools.SpecialistSlots(w, c, Wizard));
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Focused";
        Assert.Equal(3, ForkSchools.SpecialistSlots(w, c, Wizard));
        Assert.Equal(slots1 + 2, CreatureRules.SpellSlots(w, c, Wizard, 1));
        Assert.Equal(3, ForkSchools.BarredNeeded(w, cc.School, c, Wizard));
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Plain";
        Assert.Equal(0, ForkSchools.SpecialistSlots(w, c, Wizard));
        Assert.Equal(slots1 - 1, CreatureRules.SpellSlots(w, c, Wizard, 1));
        Assert.Equal(top, CreatureRules.SpellSlots(w, c, Wizard, 3));            // one specialist slot off, one top slot on
    }

    static List<int> Book(World w, Creature c, CreatureClass cc, int level, int count)
    {
        var spells = CreatureRules.ClassSpellsFor(w, c, Wizard, level).Take(count).ToList();
        cc.KnownSpells[level].Clear();
        cc.KnownSpells[level].AddRange(spells);
        return spells;
    }

    [DataFact]
    public void ASunAndMoonSlotHoldsTheSpellOfTheHour()
    {
        var (w, c, cc) = Make();
        var two = Book(w, c, cc, 1, 2);
        Assert.False(ForkSunMoon.Set(w, c, Wizard, 1, 0, two[0], two[1]));       // not without the variant
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Plain";
        cc.Memorized[1].Clear();
        cc.Memorized[1].Add((two[0], 0, true));
        w.Clock.SetTime(12, 0, 0, 0);
        Assert.True(ForkSunMoon.Set(w, c, Wizard, 1, 0, two[0], two[1]));
        w.Clock.SetTime(23, 0, 0, 0);
        ForkSunMoon.Tick(w, c);
        Assert.Equal((two[1], 0, true), cc.Memorized[1][0]);
        cc.Memorized[1][0] = (two[1], 0, false);                                // cast: the slot is spent for both
        w.Clock.SetTime(12, 0, 0, 0);
        ForkSunMoon.Tick(w, c);
        Assert.Equal((two[0], 0, false), cc.Memorized[1][0]);
    }

    [DataFact]
    public void TransmutableMemorySwapsUpToHalfTheClassLevel()
    {
        var (w, c, cc) = Make();
        var one = Book(w, c, cc, 1, 2);
        var two = Book(w, c, cc, 2, 1);
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Plain";
        cc.Memorized[1].Clear();
        cc.Memorized[1].Add((one[0], 0, true));
        cc.Memorized[1].Add((one[0], 0, true));
        Assert.Equal(3, ForkTransmuteMemory.Budget(w, c));
        Assert.False(ForkTransmuteMemory.Apply(w, c, [(1, 0)], [(2, two[0])]));  // level 2 for level 1
        int full = CreatureRules.SpellSlots(w, c, Wizard, 2), before = cc.Memorized[2].Count;
        Assert.True(ForkTransmuteMemory.Apply(w, c, [(1, 0), (1, 1)], [(2, two[0])]));
        Assert.False(cc.Memorized[1][0].Ready);
        Assert.Equal(Math.Max(full, before) + 1, cc.Memorized[2].Count);
        Assert.Equal((two[0], 0, true), cc.Memorized[2][^1]);
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal(Math.Max(full, before), cc.Memorized[2].Count);
        Assert.True(cc.Memorized[1][0].Ready);
    }
}
