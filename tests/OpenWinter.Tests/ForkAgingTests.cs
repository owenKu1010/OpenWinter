using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Growing old (Player's Handbook p.109): what middle age, old age and venerable age do to a player character.</summary>
public class ForkAgingTests
{
    const int Human = 6, Elf = 1, Barbarian = 0, Fighter = 4, Wizard = 10, Unlisted = 300;

    static byte[] Table(string text) => Encoding.ASCII.GetBytes(text.Replace("|", "\r\n"));

    /// <summary>A human of that age whose age counts, with the book's rows for humans and elves.</summary>
    static Creature Person(ModuleTransitionTests.Fixture f, out World w, int age)
    {
        var (session, _) = f.Join("Elder");
        w = f.Server.World;
        var source = new MemorySource("fork age");
        source.Set(ResKey.Of("fork_age", ResType.TwoDA), Table("2DA V2.0||   Race Adult Dice1 Dice2 Dice3 Middle Old Venerable MaxDice|"
            + "0 6 15 1d4 1d6 2d6 35 53 70 2d20|1 1 110 4d6 6d6 10d6 175 263 350 4d100|"));
        source.Set(ResKey.Of("fork_age_class", ResType.TwoDA), Table("2DA V2.0||   Class Group|0 0 1|1 4 2|2 10 3|"));
        source.Set(ResKey.Of("fork_ageless", ResType.TwoDA), Table("2DA V2.0||   Class Level Mode|0 5 17 5|1 3 15 5|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Race = Human;
        pc.AgePhysical = pc.AgeMental = 0;
        pc.AgeRules = ForkAging.Version;
        pc.Age = age;
        ForkAging.Settle(w, pc);
        return pc;
    }

    static int[] Scores(World w, Creature c) => Enumerable.Range(0, 6).Select(a => CreatureRules.BaseAbility(w, c, a)).ToArray();

    [DataFact]
    public void EachStageAddsToTheLast()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 34);
        var young = Scores(w, pc);
        Assert.Equal(ForkAging.Adult, ForkAging.Stage(w, pc));
        foreach (var (age, stage, loss) in new[] { (35, 1, 1), (52, 1, 1), (53, 2, 3), (70, 3, 6), (200, 3, 6) })
        {
            pc.Age = age;
            Assert.True(ForkAging.Settle(w, pc) || age is 52 or 200);
            Assert.Equal(stage, ForkAging.Stage(w, pc));
            var now = Scores(w, pc);
            foreach (int body in new[] { NwRules.AbilityStr, NwRules.AbilityDex, NwRules.AbilityCon }) Assert.Equal(young[body] - loss, now[body]);
            foreach (int mind in new[] { NwRules.AbilityInt, NwRules.AbilityWis, NwRules.AbilityCha }) Assert.Equal(young[mind] + stage, now[mind]);
        }
        // the stored scores are what they were: only what is worked out from them moves
        Assert.Equal(young[NwRules.AbilityStr], CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr) + 6);
    }

    [DataFact]
    public void AgeNeverTakesAScoreBelowOne()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 20);
        Assert.Equal(1, ForkAging.Adjust(w, Aged(pc, 3), NwRules.AbilityStr, 4));
        Assert.Equal(1, ForkAging.Adjust(w, pc, NwRules.AbilityStr, 6));
        Assert.Equal(2, ForkAging.Adjust(w, pc, NwRules.AbilityStr, 8));
        Assert.Equal(0, ForkAging.Adjust(w, pc, NwRules.AbilityStr, 0));   // one that was lower already stays as it was
        Assert.Equal(3, ForkAging.Adjust(w, pc, NwRules.AbilityInt, 0));

        static Creature Aged(Creature c, int stage) { c.AgePhysical = c.AgeMental = stage; return c; }
    }

    [DataFact]
    public void OnlyUnderTheTabletopRulesWithAgingOn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 34);
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr);
        pc.Age = 70; ForkAging.Settle(w, pc);
        Assert.Equal(str - 6, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        w.PnpOffChoice = 1 << (int)PnpRule.Aging;
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        w.PnpOffChoice = 0;
        Assert.Equal(str - 6, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
    }

    [DataFact]
    public void AnOlderCharactersAgeCountsOnceItIsSet()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 20);
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), wis = CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis);
        pc.AgeRules = 0;
        pc.Age = 99;                                 // a number typed in before age meant anything
        Assert.False(ForkAging.Settle(w, pc));
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        ForkAging.SetAge(w, pc, 60);
        Assert.Equal(ForkAging.Version, pc.AgeRules);
        Assert.Equal(str - 3, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.Equal(wis + 2, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));
        ForkAging.SetAge(w, pc, 40);                 // made younger outright: that age's and no more
        Assert.Equal(str - 1, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.Equal(wis + 1, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));
    }

    [DataFact]
    public void SettlingTakesNothingBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 55);
        Assert.Equal((2, 2), (pc.AgePhysical, pc.AgeMental));
        pc.Age = 30;
        Assert.False(ForkAging.Settle(w, pc));
        Assert.Equal((2, 2), (pc.AgePhysical, pc.AgeMental));
    }

    [DataFact]
    public void ARaceWithoutARowAndAnyoneButAPlayerCharacterDoNotAge()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 20);
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr);
        pc.Race = 3;                                 // no row
        pc.Age = 500;
        Assert.False(ForkAging.Settle(w, pc));
        Assert.Null(ForkAging.StartingRange(w, 3, Fighter));
        pc.Race = Human;
        Assert.True(ForkAging.Settle(w, pc));
        Assert.Equal(str - 6, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));

        var npc = new Creature { Race = Human, Age = 90, AgeRules = ForkAging.Version, AgePhysical = 3, AgeMental = 3 };
        npc.Abilities[NwRules.AbilityStr] = 10;
        Assert.False(ForkAging.Settle(w, npc));
        Assert.Equal(10, ForkAging.Adjust(w, npc, NwRules.AbilityStr, 10));
    }

    [DataFact]
    public void WhatAgeHasComeToGoesAlongToTheNextModule()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Traveller");
        var pc = session.Creature!;
        pc.Age = 60; pc.AgeRules = ForkAging.Version; pc.AgePhysical = 2; pc.AgeMental = 3;
        f.Request("destination"); f.Server.Tick(.01f);
        var after = session.Creature!;
        Assert.NotSame(pc, after);
        Assert.Equal((60, ForkAging.Version, 2, 3), (after.Age, after.AgeRules, after.AgePhysical, after.AgeMental));
    }

    [DataFact]
    public void StartingAgesAreTheRacesAndTheClasss()
    {
        using var f = new ModuleTransitionTests.Fixture();
        Person(f, out var w, 20);
        Assert.Equal((2, 20), ForkAging.Dice("2d20"));
        Assert.Equal((4, 100), ForkAging.Dice("4D100"));
        Assert.Null(ForkAging.Dice("****"));
        Assert.Equal((1, 4), ForkAging.StartingDice(w, Human, Barbarian));
        Assert.Equal((1, 6), ForkAging.StartingDice(w, Human, Unlisted));   // a class nobody listed: the middle column
        Assert.Equal((16, 70), ForkAging.StartingRange(w, Human, Fighter));
        Assert.Equal((17, 70), ForkAging.StartingRange(w, Human, Wizard));
        Assert.Equal((120, 350), ForkAging.StartingRange(w, Elf, Wizard));
        Assert.Equal(2, ForkAging.StageAt(w, Elf, 263));
    }

    [DataFact]
    public void TimelessBodyStopsTheBodysLossButNotTheMindsGain()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 40);              // middle-aged already
        Assert.Equal((1, 1), (pc.AgePhysical, pc.AgeMental));
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 5, Level = 16 });
        Assert.Equal(0, ForkAging.Ageless(w, pc));
        pc.Classes[0].Level = 17;                        // a monk's Timeless Body
        Assert.Equal(ForkAging.NoBodilyLoss | ForkAging.NoMagicalAging, ForkAging.Ageless(w, pc));
        pc.Age = 70;
        Assert.True(ForkAging.Settle(w, pc));
        Assert.Equal((1, 3), (pc.AgePhysical, pc.AgeMental));   // what was taken stays; the mind still gains
    }

    [DataFact]
    public void ARaceOrAFeatInTheTableTakesAwayTheBodysLossForGood()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 80);                  // venerable: a loss of 6 from the body
        var source = new MemorySource("fork ageless rows");
        source.Set(ResKey.Of("fork_ageless", ResType.TwoDA), Table("2DA V2.0||   Class Level Mode Race Feat|0 **** **** 8 **** 3841-3855|1 **** **** 8 1 ****|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), wis = CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis);
        Assert.Equal(0, ForkAging.Ageless(w, pc));
        pc.Feats.Add(3850);                                 // one of the range
        Assert.Equal(ForkAging.NoAgePenalty, ForkAging.Ageless(w, pc));
        Assert.Equal(str + 6, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));   // nothing of the old age's loss, even what was taken
        Assert.Equal(wis, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));        // the mind's gain stays
        pc.Feats.Remove(3850);
        Assert.Equal(0, ForkAging.Ageless(w, pc));
        pc.Race = Elf;                                      // the Race column
        Assert.Equal(ForkAging.NoAgePenalty, ForkAging.Ageless(w, pc));
    }

    [DataFact]
    public void AFeatInTheScaleTableStretchesTheYears()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 60);                  // a human: old age from 53
        var source = new MemorySource("fork age scale");
        source.Set(ResKey.Of("fork_age_scale", ResType.TwoDA), Table("2DA V2.0||   Feat Mult Label|0 3841-3845 5 Chromatic|1 3851;3852 10 Metallic|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(1, ForkAging.Scale(w, pc));
        Assert.Equal(ForkAging.Old, ForkAging.Stage(w, pc));
        pc.Feats.Add(3852);
        Assert.Equal(10, ForkAging.Scale(w, pc));
        Assert.Equal(ForkAging.Adult, ForkAging.Stage(w, pc));              // old age now starts at 530
        pc.Age = 530;
        Assert.Equal(ForkAging.Old, ForkAging.Stage(w, pc));
        pc.Feats.Add(3841);
        Assert.Equal(10, ForkAging.Scale(w, pc));                           // the biggest, not the product
        Assert.Equal((170, 700), ForkAging.StartingRange(w, Human, Wizard, 10)!.Value);
    }

    [DataFact]
    public void ANewCharactersChosenAgeIsKeptWithinTheBooks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        Person(f, out var w, 20);
        Assert.Equal(16, ForkAging.Starting(w, Human, Fighter, 12));      // younger than adulthood and its dice: the least
        Assert.Equal(40, ForkAging.Starting(w, Human, Fighter, 40));      // anything between is the player's
        Assert.Equal(70, ForkAging.Starting(w, Human, Wizard, 95));       // no further than venerable age's first year
        Assert.Equal(500, ForkAging.Starting(w, 3, Fighter, 500));        // a race that doesn't age keeps what was typed
        w.PnpOffChoice = 1 << (int)PnpRule.Aging;
        Assert.Equal(12, ForkAging.Starting(w, Human, Fighter, 12));      // and so does anyone with the rules off
        Assert.Null(ForkAging.ChargenInfo(w, Human));
        w.PnpOffChoice = 0;
        Assert.NotNull(ForkAging.ChargenInfo(w, Human));
        // what the character screen is sent: each race's least age per class group, the most, and the stages
        string sent = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Progression.ChargenData.Static(w));
        Assert.Contains("\"aging\":{\"min\":[16,16,17],\"max\":70,\"stages\":[35,53,70]", sent);   // (scales follow)
        Assert.Contains("\"ageGroup\":3", sent);
    }

    [DataFact]
    public void ANewCharactersYearsAreScaledByTheFeatsItWillHave()
    {
        // Request 476: the clamp and the character screen use the feats the new character gets, not the ones it has yet to be given
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 60);
        var source = new MemorySource("fork age scale 476");
        source.Set(ResKey.Of("fork_age_scale", ResType.TwoDA), Table("2DA V2.0||   Feat Mult Label|0 3841-3845 5 Chromatic|1 3851;3852 10 Metallic|2 3860 1 None|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(1, ForkAging.ScaleOf(w, Array.Empty<int>()));
        Assert.Equal(10, ForkAging.ScaleOf(w, new[] { 3852, 3841 }));                  // the biggest, not the product
        Assert.Equal(5, ForkAging.ScaleOf(w, new[] { 3843 }));                         // a range
        Assert.Equal(1, ForkAging.ScaleOf(w, new[] { 3860 }));                         // Mult 1 changes nothing
        Assert.Equal(70, ForkAging.Starting(w, Human, Wizard, 600));                   // no such feat: clamped to venerable
        Assert.Equal(600, ForkAging.Starting(w, Human, Wizard, 600, ForkAging.ScaleOf(w, new[] { 3852 })));
        Assert.Equal(700, ForkAging.Starting(w, Human, Wizard, 9000, ForkAging.ScaleOf(w, new[] { 3852 })));
        pc.Feats.Add(3852);
        Assert.Equal(ForkAging.Scale(w, pc), ForkAging.ScaleOf(w, new[] { 3852 }));    // the same rule for a made creature

        // the character screen is told each row's feats and Mult (Mult 1 rows left out), with the rules on only
        string sent = System.Text.Json.JsonSerializer.Serialize(ForkAging.ChargenInfo(w, Human));
        Assert.Contains("\"scales\":[{\"feats\":[3841,3842,3843,3844,3845],\"mult\":5},{\"feats\":[3851,3852],\"mult\":10}]", sent);
        w.PnpOffChoice = 1 << (int)PnpRule.Aging;
        Assert.Null(ForkAging.ChargenInfo(w, Human));
        w.PnpOffChoice = 0;

        // a character that exists keeps its stage: no scale feat, no change
        pc.Feats.Remove(3852);
        pc.Age = 60;
        Assert.Equal(ForkAging.Old, ForkAging.Stage(w, pc));
    }

    [DataFact]
    public void ADragonForgedKoboldChosenAt700IsMiddleAgedWithNoBodilyLoss()
    {
        // Request 476 (the player's report): the 120-year clamp kept a metallic dragon-forged kobold an adult, with no stage at all
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 20);
        var source = new MemorySource("kobold forged");
        source.Set(ResKey.Of("fork_age", ResType.TwoDA), Table("2DA V2.0||   Race Adult Dice1 Dice2 Dice3 Middle Old Venerable MaxDice|0 6 15 1d4 1d6 2d6 60 90 120 2d20|"));
        source.Set(ResKey.Of("fork_age_scale", ResType.TwoDA), Table("2DA V2.0||   Feat Mult Label|0 3841-3845 5 Chromatic|1 3851-3855 10 Metallic|"));
        source.Set(ResKey.Of("fork_ageless", ResType.TwoDA), Table("2DA V2.0||   Feat Mode|0 3851-3855 8|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        int plain = ForkAging.Starting(w, Human, Fighter, 700);
        Assert.Equal(120, plain);                                                       // no dragon feat: clamped to venerable
        int scale = ForkAging.ScaleOf(w, new[] { 3852 });
        Assert.Equal(700, ForkAging.Starting(w, Human, Fighter, 700, scale));           // with it the chosen age stands
        var young = Scores(w, pc);
        pc.Feats.Add(3852);
        ForkAging.SetAge(w, pc, 700);
        Assert.Equal(ForkAging.MiddleAge, ForkAging.Stage(w, pc));                         // middle age starts at 600, old at 900
        Assert.Equal(young[NwRules.AbilityStr], CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));   // metallic: nothing taken from the body
        foreach (int mind in new[] { NwRules.AbilityInt, NwRules.AbilityWis, NwRules.AbilityCha })
            Assert.Equal(young[mind] + 1, CreatureRules.BaseAbility(w, pc, mind));      // the mind's +1 stays
    }

    [DataFact]
    public void CharacterCreationKeepsTheAgeTheScaleFeatsAllow()
    {
        // Request 476 (the player's report), through the real character factory: a feat the new character is given scales the years its player may choose
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var n = ProgressionTests.Spec(w, Human, Fighter);
        Assert.NotEmpty(n.Level.Feats);
        int forged = n.Level.Feats[0];                                                   // stands in for the dragon-forging feat
        n.Age = 700;
        void Tables(int scaleFeat)
        {
            var source = new MemorySource("age 476 " + scaleFeat);
            source.Set(ResKey.Of("fork_age", ResType.TwoDA), Table("2DA V2.0||   Race Adult Dice1 Dice2 Dice3 Middle Old Venerable MaxDice|0 6 15 1d4 1d6 2d6 60 90 120 2d20|"));
            source.Set(ResKey.Of("fork_age_scale", ResType.TwoDA), Table($"2DA V2.0||   Feat Mult Label|0 {scaleFeat} 10 Forged|"));
            w.Resources.AddFirst(source);
            w.Resources.ClearCaches();
        }
        Creature Make()
        {
            var r = CharacterFactory.Build(w, n);
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            return w.Creatures.FromTemplate(r.Bic!);
        }
        Tables(99999);                                                                   // a feat it does not have: the plain table's venerable age
        var plain = Make();
        Assert.Equal(120, plain.Age);
        Tables(forged);
        var long_ = Make();
        Assert.Equal(700, long_.Age);                                                    // the chosen age stands
        Assert.Equal(ForkAging.MiddleAge, ForkAging.Stage(w, long_));                    // middle age starts at 600
        n.Age = 9000;
        Assert.Equal(1200, Make().Age);                                                  // and goes no further than the scaled venerable age
    }

    /// <summary>The calendar goes on by so many hours and the age system sees it.</summary>
    static void Pass(World w, long hours)
    {
        var system = w.System<ForkAgeSystem>();
        system.Step(0);                       // notes where the calendar stands
        w.Clock.AddHours((int)hours);
        system.Step(0);
    }

    [DataFact]
    public void AYearOfTheCalendarIsAYearOlder()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 34);
        Pass(w, 24 * 364);
        Assert.Equal(34, pc.Age);                        // not yet a year
        Pass(w, 24);
        Assert.Equal(35, pc.Age);
        Assert.Equal((1, 1), (pc.AgePhysical, pc.AgeMental));   // and with it, middle age
        w.Module.Locals.Floats[ForkAgeSystem.RateVariable] = 2f;
        Pass(w, 24 * 183);                                // twice as fast
        Assert.Equal(36, pc.Age);
        pc.Locals.Floats[ForkAgeRules.FactorVariable] = 2f;   // years twice as long for it
        Pass(w, 24 * 183);
        Assert.Equal(36, pc.Age);
        Pass(w, 24 * 183);
        Assert.Equal(37, pc.Age);
        w.PnpOffChoice = 1 << (int)PnpRule.Aging;         // rules off: time passes, years don't count
        Pass(w, 24 * 3650);
        Assert.Equal(37, pc.Age);
    }

    [DataFact]
    public void OldAgeKillsOnlyWhereTheModuleAsksAndNothingRaisesIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 69);
        Pass(w, 24 * 365 * 5);
        Assert.Equal(74, pc.Age);
        Assert.False(pc.IsDead);                          // death of old age is off unless the module turns it on
        w.Module.Locals.Ints[ForkAgeSystem.DeathVariable] = 1;
        pc.AgeLife = 3;                                    // 3 years past venerable age (70)
        Assert.Equal(ForkAgeRules.Done, ForkAgeRules.Of(w).AgeBy(pc, 1, false));
        Assert.True(pc.IsDead);                           // 75 is 73 or more
        Assert.True(ForkAgeSystem.DiedOfAge(pc));
        Assert.True(ForkAgeRules.Of(w).Info(pc).Expired);
        HitPoints.Resurrect(w, pc);
        Assert.True(pc.IsDead);                           // nothing brings it back
    }

    [DataFact]
    public void ScriptsAgeAndRejuvenateAndAreRefusedWhereSpared()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 40);
        var age = ForkAgeRules.Of(w);
        Assert.IsType<ForkAgeSystem>(age);
        var info = age.Info(pc);
        Assert.Equal((40, 1, 1, 1), (info.Years, info.Category, info.Physical, info.Mental));
        Assert.Equal(ForkAgeRules.Done, age.AgeBy(pc, 20, magical: true));   // 60: old
        Assert.Equal((2, 2), (pc.AgePhysical, pc.AgeMental));
        age.SetAgeless(pc, ForkAgeRules.NoMagicalAgeing, 1f);
        Assert.Equal(ForkAgeRules.Refused, age.AgeBy(pc, 20, magical: true));
        Assert.Equal(60, pc.Age);
        Assert.Equal(ForkAgeRules.Done, age.AgeBy(pc, 20, magical: false));
        Assert.Equal(80, pc.Age);
        Assert.Equal(3, age.Info(pc).Category);
        Assert.Equal(ForkAgeRules.Done, age.AgeBy(pc, -50, magical: true));  // made younger: that age's, and no more
        Assert.Equal((30, 0, 0), (pc.Age, pc.AgePhysical, pc.AgeMental));
    }

    sealed class Asked : IWorldOutput
    {
        public readonly List<string> Prompts = new(), Said = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Said.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null)
        {
            if (kind == "prompt-text") Prompts.Add(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(data)).RootElement.GetProperty("prompt").GetString()!);
        }
    }

    [DataFact]
    public void ACharacterFromBeforeIsAskedItsAgeOnceItSaysAndThenItCounts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Person(f, out var w, 20);
        pc.AgeRules = 0; pc.AgePhysical = pc.AgeMental = 0;      // made before the age rules
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        var asked = new Asked();
        w.Output = asked;
        ForkAging.AskLegacy(w, pc);
        Assert.Single(asked.Prompts);
        Assert.Contains("16–70", asked.Prompts[0]);
        Assert.True(ForkPrompt.Answer(w, pc, ForkPrompt.LastId, false, "", -1, true));   // closed: nothing set
        Assert.Equal(0, pc.AgeRules);
        ForkAging.AskLegacy(w, pc);
        ForkPrompt.Answer(w, pc, ForkPrompt.LastId, false, "60", -1, false);
        Assert.Equal((60, ForkAging.Version, 2, 2), (pc.Age, pc.AgeRules, pc.AgePhysical, pc.AgeMental));
        ForkAging.AskLegacy(w, pc);                               // its age counts now: not asked again
        Assert.Equal(2, asked.Prompts.Count);
    }
}
