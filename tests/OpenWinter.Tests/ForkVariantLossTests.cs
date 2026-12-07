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

/// <summary>Request 453: a variant takes spell slots and spells known off from a class level on (SlotLoss, KnownLoss).</summary>
public class ForkVariantLossTests
{
    const int Human = 6, Sorcerer = 9;

    static (World, Creature) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variant loss");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Sorcerer} PLAIN **** FEAT 100 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level SlotLoss KnownLoss\n" +
            $"0   Costly **** **** {Sorcerer} ALT PLAIN **** **** **** **** 0 2:1@4;3:1@9 1:1@6;2:2@4\n" +
            $"1   Stalwart **** **** {Sorcerer} ALT PLAIN **** **** **** **** 0 **** H:1\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Sorcerer));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Classes.First(k => k.Class == Sorcerer).Level = 5;
        c.Abilities[NwRules.AbilityCha] = 18;
        return (w, c);
    }

    [DataFact]
    public void TheHighestSpellLevelTakesOneKnownSpellOffAndTheOneBelowGetsItBack()
    {
        var (w, c) = Make();
        int top5 = ProgressionRules.MaxSpellLevel(w, Sorcerer, 5), top6 = ProgressionRules.MaxSpellLevel(w, Sorcerer, 6);
        Assert.True(top6 > top5);
        int Known(int classLevel, int level) => ProgressionRules.KnownCount(w, Sorcerer, classLevel, level, c);
        int a5 = Known(5, top5), b5 = Known(5, top5 - 1), a6 = Known(6, top6), b6 = Known(6, top5);
        Assert.True(a5 >= 1 && a6 >= 1);
        c.Locals.Strings[ForkVariants.Local + Sorcerer] = "Stalwart";
        Assert.Equal(a5 - 1, Known(5, top5));
        Assert.Equal(b5, Known(5, top5 - 1));
        Assert.Equal(a6 - 1, Known(6, top6));
        Assert.Equal(b6, Known(6, top5));   // the old top comes back
    }

    [DataFact]
    public void AVariantTakesSlotsAndKnownSpellsOffFromItsClassLevelOn()
    {
        var (w, c) = Make();
        int slots2 = CreatureRules.SpellSlots(w, c, Sorcerer, 2), slots1 = CreatureRules.SpellSlots(w, c, Sorcerer, 1);
        int known2 = ProgressionRules.KnownCount(w, Sorcerer, 5, 2, c), known1 = ProgressionRules.KnownCount(w, Sorcerer, 5, 1, c);
        Assert.True(slots2 > 0 && known2 > 1);
        c.Locals.Strings[ForkVariants.Local + Sorcerer] = "Costly";
        Assert.Equal(slots2 - 1, CreatureRules.SpellSlots(w, c, Sorcerer, 2));
        Assert.Equal(slots1, CreatureRules.SpellSlots(w, c, Sorcerer, 1));
        Assert.Equal(known2 - 2, ProgressionRules.KnownCount(w, Sorcerer, 5, 2, c));
        Assert.Equal(known1, ProgressionRules.KnownCount(w, Sorcerer, 5, 1, c));            // the level 1 loss starts at class level 6
        Assert.Equal(known1 - 1, ProgressionRules.KnownCount(w, Sorcerer, 6, 1, c) - ProgressionRules.KnownCount(w, Sorcerer, 6, 1) + known1);
        Assert.Equal(ProgressionRules.KnownCount(w, Sorcerer, 3, 2), ProgressionRules.KnownCount(w, Sorcerer, 3, 2, c));   // before level 4 nothing is lost

        var (cw, cc) = Make(classic: true);
        int classic = CreatureRules.SpellSlots(cw, cc, Sorcerer, 2);
        cc.Locals.Strings[ForkVariants.Local + Sorcerer] = "Costly";
        Assert.Equal(classic, CreatureRules.SpellSlots(cw, cc, Sorcerer, 2));              // the classic rules: nothing
    }
}
