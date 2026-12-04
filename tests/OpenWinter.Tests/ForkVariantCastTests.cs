using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 380 E12 and E56: a variant's CastAbility replaces the casting ability, its BonusAbility adds bonus slots from a second one.</summary>
public class ForkVariantCastTests
{
    const int Human = 6, Wizard = 10;

    static (World, Creature) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variant cast");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Wizard} PLAIN **** FEAT 100 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max Domain CastAbility BonusAbility\n" +
            $"0   Charmer **** **** {Wizard} ALT PLAIN **** **** **** **** 0 **** 0 **** CHA ****\n" +
            $"1   Extra **** **** {Wizard} ALT PLAIN **** **** **** **** 0 **** 0 **** **** CHA\n" +
            $"2   Plain **** **** {Wizard} ALT PLAIN **** **** **** **** 0 **** 0 **** **** ****\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Wizard));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Classes.First(k => k.Class == Wizard).Level = 5;
        c.Abilities[NwRules.AbilityInt] = 12;
        c.Abilities[NwRules.AbilityCha] = 18;
        return (w, c);
    }

    [DataFact]
    public void AVariantCastsWithAnotherAbilityAndGetsBonusSlotsFromASecondOne()
    {
        var (w, c) = Make();
        Assert.Equal(NwRules.AbilityInt, PrcCastingAbility.DC(w, c, Wizard));
        int plain = CreatureRules.SpellSlots(w, c, Wizard, 1), plain2 = CreatureRules.SpellSlots(w, c, Wizard, 2);
        c.Locals.Strings[ForkVariants.Local + Wizard] = "Plain";
        Assert.Equal(-1, ForkVariantEffects.CastAbility(w, c, Wizard));
        Assert.Equal(plain, CreatureRules.SpellSlots(w, c, Wizard, 1));

        c.Locals.Strings[ForkVariants.Local + Wizard] = "Charmer";
        Assert.Equal(NwRules.AbilityCha, ForkVariantEffects.CastAbility(w, c, Wizard));
        Assert.Equal(NwRules.AbilityCha, PrcCastingAbility.DC(w, c, Wizard));
        Assert.Equal(NwRules.AbilityCha, PrcCastingAbility.Slots(w, c, Wizard));
        // Charisma 18 (+4) gives a bonus slot at spell level 2, which Intelligence 12 (+1) does not
        Assert.Equal(plain, CreatureRules.SpellSlots(w, c, Wizard, 1));
        Assert.Equal(plain2 + 1, CreatureRules.SpellSlots(w, c, Wizard, 2));
        c.Abilities[NwRules.AbilityCha] = 6;                                            // too weak to cast at all
        Assert.Equal(0, CreatureRules.SpellSlots(w, c, Wizard, 1));
        c.Abilities[NwRules.AbilityCha] = 18;

        c.Locals.Strings[ForkVariants.Local + Wizard] = "Extra";
        Assert.Equal(-1, ForkVariantEffects.CastAbility(w, c, Wizard));
        Assert.Equal(NwRules.AbilityCha, ForkVariantEffects.BonusAbility(w, c, Wizard));
        Assert.Equal(plain + 1, CreatureRules.SpellSlots(w, c, Wizard, 1));              // (4 - 1) / 4 + 1 more from Charisma
        Assert.Equal(plain2 + 1, CreatureRules.SpellSlots(w, c, Wizard, 2));

        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Wizard] = "Extra";
        Assert.Equal(-1, ForkVariantEffects.BonusAbility(cw, cc, Wizard));              // the classic rules: nothing
    }
}
