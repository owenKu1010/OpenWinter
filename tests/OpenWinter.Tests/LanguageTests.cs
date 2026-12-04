using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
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

    [DataFact]
    public void LanguagesPastTheThirtyFirstAreKeptInFurtherLocals()
    {
        // request 351
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Polyglot");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("many");
        var text = new StringBuilder("2DA V2.0\r\n\r\n   Label Name\r\n");
        for (int i = 0; i < 70; i++) text.Append($"{i} Tongue{i} ****\r\n");
        source.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.ASCII.GetBytes(text.ToString()));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();

        pc.Locals.Ints.Remove(ForkLanguages.Local);
        pc.Locals.Ints[ForkLanguages.Local] = 1 << 5;                           // an old save: rows 0-30 as ever
        Assert.True(ForkLanguages.Teach(pc, 31));
        Assert.True(ForkLanguages.Teach(pc, 65));
        Assert.False(ForkLanguages.Teach(pc, 65));
        Assert.False(ForkLanguages.Teach(pc, ForkLanguages.MaxLanguages));
        Assert.Equal(1 << 5, pc.Locals.Ints[ForkLanguages.Local]);
        Assert.Equal(1, pc.Locals.Ints["ZH_LANG1"]);
        Assert.Equal(1 << 3, pc.Locals.Ints["ZH_LANG2"]);
        Assert.Equal(new[] { 5, 31, 65 }, ForkLanguages.KnownRows(w, pc));
        Assert.Equal(1 << 5, ForkLanguages.Known(w, pc));
        Assert.True(ForkLanguages.Understands(w, pc, 65));
        Assert.False(ForkLanguages.Understands(w, pc, 64));
        Assert.True(ForkLanguages.CanSpeak(w, pc, 31));
        Assert.False(ForkLanguages.Missing(w, pc, 31));
        Assert.True(ForkLanguages.Missing(w, pc, 32));
        Assert.False(ForkLanguages.TooFew(w, pc, ForkLanguages.Among("31;65;66"), 2));
        Assert.True(ForkLanguages.TooFew(w, pc, ForkLanguages.Among("31;65;66"), 3));
        Assert.Equal(new[] { 40 }, ForkLanguages.Among("40;"));
        Assert.Equal(new[] { 0, 2 }, ForkLanguages.Among("5"));                  // still a mask without a ';'
        pc.Locals.Ints[ForkLanguages.SpeakingLocal] = 66;
        Assert.Equal(65, ForkSpeech.Language(w, pc));

        var npc = new Creature { RulesInitialised = true };
        w.Register(npc);
        npc.Locals.Strings[ForkLanguages.NpcLocal] = "65;69";
        Assert.Equal(new[] { 65, 69 }, ForkLanguages.KnownRows(w, npc));
        Assert.True(ForkLanguages.CanTalk(w, npc, pc));
        Assert.Equal(65, ForkLanguages.Speaking(w, npc));
        npc.Locals.Strings[ForkLanguages.NpcLocal] = "69";
        Assert.False(ForkLanguages.CanTalk(w, npc, pc));

        var reg = w.System<NwnxRegistry>();
        (int Status, int Value) Ask(string function, int row)
        {
            reg.Stack.Push(NwnxValue.Object(pc.Id));
            reg.Stack.Push(NwnxValue.Int(row));
            Assert.True(reg.Call("OpenWinter", function));
            int Pop() => (int)reg.Stack.Pop()!.Value.Value!;
            return (Pop(), Pop());
        }
        Assert.Equal((1, 0), Ask("LanguageKnown", 69));
        Assert.Equal((1, 1), Ask("LanguageLearn", 69));
        Assert.Equal((1, 0), Ask("LanguageLearn", 69));
        Assert.Equal((1, 1), Ask("LanguageKnown", 69));
        Assert.Equal(2, Ask("LanguageLearn", -1).Status);
        Assert.True(ForkLanguages.CanTalk(w, npc, pc));
    }

    [DataFact]
    public void AFeatCanGiveALanguageWithoutLearningIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Linguist");
        var w = f.Server.World; var pc = session.Creature!;
        const int Orc = 5;
        var source = new MemorySource("feat languages");
        source.Set(ResKey.Of(ForkLanguages.FeatTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n   Feat Language\n0  9507 5\n".Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Locals.Ints.Remove(ForkLanguages.Local);
        Assert.True(ForkLanguages.Missing(w, pc, Orc));
        pc.Feats.Add(9507);
        Assert.False(ForkLanguages.Missing(w, pc, Orc));
        Assert.Contains(Orc, ForkLanguages.KnownRows(w, pc));
        Assert.False(ForkLanguages.TooFew(w, pc, 1 << Orc, 1));
        Assert.False(ForkLanguages.HasLearnt(pc, Orc));                                    // not written into what it learnt
    }
}
