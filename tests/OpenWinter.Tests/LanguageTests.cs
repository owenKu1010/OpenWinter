using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Languages: tabletop rules ask players for them; the classic switch doesn't.</summary>
public class LanguageTests
{
    [DataFact]
    public void ALanguageIsMissingOnlyUnderTabletopRulesUntilItIsLearnt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Linguist");
        var w = f.Server.World; var pc = session.Creature!;
        const int Draconic = 0, Orc = 5;
        pc.Locals.Ints.Remove(ForkLanguages.Local);
        Assert.True(ForkLanguages.Missing(w, pc, Draconic));
        pc.Locals.Ints[ForkLanguages.Local] = 1 << Draconic;
        Assert.False(ForkLanguages.Missing(w, pc, Draconic));
        Assert.True(ForkLanguages.Missing(w, pc, Orc));
        const int ElfOrOrc = (1 << 1) | (1 << Orc);
        Assert.True(ForkLanguages.TooFew(w, pc, ElfOrOrc, 1));                              // Draconic isn't in the list
        pc.Locals.Ints[ForkLanguages.Local] |= 1 << Orc;
        Assert.False(ForkLanguages.TooFew(w, pc, ElfOrOrc, 1));
        Assert.True(ForkLanguages.TooFew(w, pc, ElfOrOrc, 2));
        pc.Locals.Ints[ForkLanguages.Local] = 1 << Draconic;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkLanguages.Missing(w, pc, Orc));
    }

    const int Elf = 1, Wizard = 10, Fighter = 4, Draconic = 0, Elven = 1, Dwarven = 2;

    /// <summary>Draconic (a bonus language of elves' and wizards'), Elven (elves' own), Dwarven (nobody's here).</summary>
    static World Creation(ModuleTransitionTests.Fixture f)
    {
        var w = f.Server.World;
        var source = new MemorySource("languages");
        source.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0||   Name Bonus Auto Classes|0 1 0 0 {1 << Wizard}|1 1 0 {1 << Elf} 0|2 1 {1 << Elf} 0 0|".Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        return w;
    }

    static NewCharacter Spec(World w, int cls, int intelligence)
    {
        var n = ProgressionTests.Spec(w, Elf, cls);
        n.AbilityRule = 1;
        n.Abilities = new[] { 12, 12, 12, 12, 12, 12 };
        n.Abilities[NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(cls, "PrimaryAbil"))] = 13;
        n.Abilities[NwRules.AbilityInt] = intelligence;
        return n;
    }

    [DataFact]
    public void ANewCharacterChoosesOneForEachPointOfIntelligenceBonus()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Creation(f);
        var wizard = CharacterFactory.Validate(w, Spec(w, Wizard, 14)).Plan.Languages!;
        Assert.Equal(2, wizard.Slots);
        Assert.Equal(new[] { Elven }, wizard.Own);
        Assert.Equal(new[] { Draconic, Dwarven }, wizard.Choices);
        var fighter = CharacterFactory.Validate(w, Spec(w, Fighter, 18)).Plan.Languages!;
        Assert.Equal(new[] { Dwarven }, fighter.Choices);                      // Draconic is the wizard's
        Assert.Equal(1, fighter.Slots);                                        // no more than there are
        Assert.Equal(0, CharacterFactory.Validate(w, Spec(w, Fighter, 8)).Plan.Languages!.Slots);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Null(CharacterFactory.Validate(w, Spec(w, Wizard, 14)).Plan.Languages);
    }

    [DataFact]
    public void OnlyAllowedLanguagesAreTaken()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Creation(f);
        string[] Errors(params int[] chosen)
        {
            var n = Spec(w, Fighter, 12);
            n.Level.Languages.AddRange(chosen);
            var result = CharacterFactory.Validate(w, n);
            Assert.Equal(result.Errors.Count(e => e.Code == "languages"), result.Plan.Errors.Count(e => e.Code == "languages"));
            return result.Errors.Where(e => e.Code == "languages").Select(e => e.Message).ToArray();
        }
        Assert.Empty(Errors());                                                // the rest is chosen later
        Assert.Empty(Errors(Dwarven));
        Assert.Single(Errors(Draconic));
        Assert.Equal(2, Errors(Dwarven, Draconic).Length);
    }

    [DataFact]
    public void TheChoiceIsSavedWithTheCharacterAndRoundTrips()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Creation(f);
        var n = Spec(w, Wizard, 14);
        n.Level = PackageBuilder.Complete(w, w.Creatures.FromTemplate(CharacterFactory.BlankTemplate(w, n)), n.Level);
        n.Level.Languages = new() { Draconic };
        var json = System.Text.Json.JsonSerializer.SerializeToElement(n.ToJson());
        Assert.Equal(new[] { Draconic }, NewCharacter.FromJson(json).Level.Languages);
        var c = w.Creatures.FromTemplate(w.Creatures.FromBlueprint("x0_wyrmling_red")!.Template);
        ForkLanguages.Learn(c, ForkLanguages.ForNew(w, w.Creatures.FromTemplate(CharacterFactory.BlankTemplate(w, n)), Wizard), n.Level.Languages);
        Assert.Equal((1 << Draconic) | (1 << Elven), c.Locals.Ints[ForkLanguages.Local]);
        Assert.Equal(1, c.Locals.Ints[ForkLanguages.FreeLocal]);               // one left for later
        var built = CharacterFactory.Build(w, n);
        if (!built.Ok) return;                                                 // (test data whose packages don't complete)
        var vars = built.Bic!.GetList("VarTable").ToDictionary(v => v.GetString("Name"), v => v.GetInt("Value"));
        Assert.Equal((1 << Draconic) | (1 << Elven), vars[ForkLanguages.Local]);
        Assert.Equal(1, vars[ForkLanguages.InitLocal]);
    }

    [DataFact]
    public void CommonLeadsTheChoicesAndIsMarked()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("languages");
        source.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0||   Label Name Bonus Auto Classes|0 L0 1 0 0 {1 << Wizard}|1 L1 1 0 {1 << Elf} 0|2 Common 1 {1 << Elf} 0 0|".Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var plan = CharacterFactory.Validate(w, Spec(w, Wizard, 14)).Plan;
        plan.Languages = new LanguagePick(1, new() { Elven }, new() { Draconic, Dwarven });   // row 2 is the table's Common
        var choices = System.Text.Json.JsonSerializer.SerializeToElement(ChargenData.Plan(w, plan)).GetProperty("languages").GetProperty("choices");
        Assert.Equal(new[] { Dwarven, Draconic }, choices.EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));
        Assert.Equal(new[] { true, false }, choices.EnumerateArray().Select(c => c.GetProperty("common").GetBoolean()));
        Assert.All(choices.EnumerateArray(), c => Assert.False(c.GetProperty("minor").GetBoolean()));      // no Minor column
    }

    [DataFact]
    public void TheRarerLanguagesAreMarkedForFolding()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("languages");
        source.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0||   Label Name Bonus Auto Classes Minor|0 L0 1 0 0 {1 << Wizard} 0|1 L1 1 0 {1 << Elf} 0 0|2 L2 1 {1 << Elf} 0 0 1|".Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var plan = CharacterFactory.Validate(w, Spec(w, Wizard, 14)).Plan;
        plan.Languages = new LanguagePick(1, new() { Elven }, new() { Draconic, Dwarven });
        var choices = System.Text.Json.JsonSerializer.SerializeToElement(ChargenData.Plan(w, plan)).GetProperty("languages").GetProperty("choices");
        Assert.Equal(new[] { false, true }, choices.EnumerateArray().Select(c => c.GetProperty("minor").GetBoolean()));
    }
}
