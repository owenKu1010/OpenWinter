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

/// <summary>Request 378 (3, 5, 6): what a taken variant adds to the companion's level and to trap sense, and its leave-the-area flag.</summary>
public class ForkVariantRiderTests
{
    const int Human = 6, Fighter = 4;

    static (World, Creature) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variant riders");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Fighter} PLAIN **** FEAT 100 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max Domain TrapSense Companion LeaveOnSave\n" +
            $"0   Rider **** **** {Fighter} ALT PLAIN **** **** **** **** 0 **** 0 **** 2 4:2+1;3:1 1\n" +
            $"1   Plain **** **** {Fighter} ALT PLAIN **** **** **** **** 0 **** 0 **** **** **** ****\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return (w, c);
    }

    [DataFact]
    public void AVariantAddsToTheCompanionsLevelTrapSenseAndLeavesTheAreaOnASave()
    {
        var (w, c) = Make();
        c.Classes.First(k => k.Class == Fighter).Level = 6;
        Assert.Equal(0, ForkVariantEffects.CompanionLevels(w, c));
        Assert.Equal(0, ForkVariantEffects.TrapSense(w, c));
        Assert.False(ForkVariantEffects.LeavesOnSave(w, c));
        c.Locals.Strings[ForkVariants.Local + Fighter] = "Plain";                       // a variant without the columns does nothing
        Assert.Equal(0, ForkVariantEffects.TrapSense(w, c));

        c.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(6 / 2 + 1, ForkVariantEffects.CompanionLevels(w, c));              // 4:2+1; no druid levels for 3:1
        Assert.Equal(2, ForkVariantEffects.TrapSense(w, c));
        Assert.Equal(2, ForkClassCounts.TrapSense(w, c));                               // on top of the classes' own (a fighter has none)
        Assert.True(ForkVariantEffects.LeavesOnSave(w, c));
        int master = CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion);
        c.Locals.Strings.Remove(ForkVariants.Local + Fighter);
        Assert.Equal(master - 4, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));

        var (cw, cc) = Make(classic: true);
        cc.Locals.Strings[ForkVariants.Local + Fighter] = "Rider";
        Assert.Equal(0, ForkVariantEffects.CompanionLevels(cw, cc));                    // the classic rules: nothing
        Assert.Equal(0, ForkVariantEffects.TrapSense(cw, cc));
        Assert.False(ForkVariantEffects.LeavesOnSave(cw, cc));
    }
}
