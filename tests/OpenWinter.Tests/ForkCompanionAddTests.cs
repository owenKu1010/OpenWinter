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

/// <summary>Request 507: animal companion rows that only a taken variant offers (fork_variant CompanionAdd, fork_companion NeedVariant), on top of the usual ones.</summary>
public class ForkCompanionAddTests
{
    const int Human = 6, Druid = 3;

    static (World, Creature) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("companion add");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Druid} COMPANION **** FEAT {NwRules.FeatAnimalCompanion} 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System CompanionList CompanionAdd\n" +
            $"0   Hound **** **** {Druid} ALT COMPANION **** **** **** **** **** ****\n" +
            $"1   Adds **** **** {Druid} ALT COMPANION **** **** **** **** **** 3\n" +
            $"2   Limited **** **** {Druid} ALT COMPANION **** **** **** **** 1 2\n");
        Set(ForkCompanionTables.Table,
            "    STRREF NAME DESCRIPTION BASERESREF LevelAdj NeedVariant\n" +
            "0   **** Badger **** nw_ac_badger 0 ****\n" +
            "1   **** Wolf **** nw_ac_wolf 0 ****\n" +
            "2   **** ElfHound **** nw_ac_wolf 0 Hound\n" +
            "3   **** Other **** nw_ac_badger 0 ****\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Druid));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    static LevelPlan Plan(World w, Creature c, int companion) =>
        ProgressionRules.Plan(w, c, new LevelChoice { Class = Druid, Companion = companion }, player: false, checkVariables: false);

    const string OnlyWithVariant = "That animal companion comes only with a class variant.";

    [DataFact]
    public void ARowThatNeedsAVariantIsOfferedOnlyToWhoTookIt()
    {
        var (w, c) = Make();
        Assert.Empty(ForkVariantEffects.CompanionsAdded(w, c));
        var plain = Plan(w, c, 2);
        Assert.True(plain.PickCompanion);
        Assert.Contains(plain.Errors, e => e.Message == OnlyWithVariant);
        Assert.Contains(2, plain.CompanionHidden);
        Assert.DoesNotContain(Plan(w, c, 0).Errors, e => e.Message == OnlyWithVariant);

        c.Locals.Strings[ForkVariants.Local + Druid] = "Hound";
        Assert.Equal([2], ForkVariantEffects.CompanionsAdded(w, c).ToArray());
        var hound = Plan(w, c, 2);
        Assert.DoesNotContain(hound.Errors, e => e.Message == OnlyWithVariant);
        Assert.DoesNotContain(2, hound.CompanionHidden);
        Assert.DoesNotContain(Plan(w, c, 0).Errors, e => e.Message == OnlyWithVariant);       // the usual ones stay
    }

    [DataFact]
    public void AVariantsCompanionAddNamesRowsOnlyItsTakersMayHave()
    {
        var (w, c) = Make();
        Assert.Contains(3, ForkVariantEffects.VariantOnlyCompanions(w));
        Assert.Contains(3, Plan(w, c, 0).CompanionHidden);
        c.Locals.Strings[ForkVariants.Local + Druid] = "Adds";
        Assert.Equal([3], ForkVariantEffects.CompanionsAdded(w, c).ToArray());
        var plan = Plan(w, c, 3);
        Assert.DoesNotContain(plan.Errors, e => e.Message == OnlyWithVariant);
        Assert.DoesNotContain(3, plan.CompanionHidden);
        Assert.Contains(2, plan.CompanionHidden);                                              // another variant's row stays hidden
        Assert.True(plan.CompanionOffered(3));
        Assert.False(plan.CompanionOffered(2));
    }

    [DataFact]
    public void AddedRowsComeOnTopOfAListedLimit()
    {
        var (w, c) = Make();
        c.Locals.Strings[ForkVariants.Local + Druid] = "Limited";                             // CompanionList 1, CompanionAdd 2
        var plan = Plan(w, c, 0);
        Assert.Contains(plan.Errors, e => e.Message == "Its variant limits the animal companion to a few kinds.");
        Assert.Equal([1, 2], plan.CompanionList.OrderBy(k => k).ToArray());
        Assert.DoesNotContain(Plan(w, c, 2).Errors, e => e.Message == "Its variant limits the animal companion to a few kinds.");
        Assert.DoesNotContain(Plan(w, c, 1).Errors, e => e.Message == "Its variant limits the animal companion to a few kinds.");
    }
}
