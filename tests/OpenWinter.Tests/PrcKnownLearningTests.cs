using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>
/// PRC8's invocations, utterances and mysteries learnt in OpenWinter's level-up window (PrcKnownLearning). The rules are checked
/// without data; learning uses the real PRC8 tables (skipped without that hak).
/// </summary>
public class PrcKnownLearningTests(ITestOutputHelper log)
{
    static string Hak => TestData.Config == null ? "" : Path.Combine(TestData.Config.UserRoot, "hak", "prc8_2das.hak");

    sealed class PrcFactAttribute : FactAttribute
    {
        public PrcFactAttribute()
        {
            if (!File.Exists(Hak)) Skip = "No prc8_2das.hak";
        }
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc, Item Skin) Setup(int cls, int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Known");
        var w = f.Server.World;
        w.Resources.AddFirst(new ErfSource(Hak));
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Race = 6;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        var skin = new Item { Tag = PrcPsionicLearning.SkinResRef };
        w.Register(skin);
        skin.Possessor = pc.Id;
        pc.Equipment[EquipSlot.CreatureArmour] = skin;
        return (f, w, pc, skin);
    }

    static PrcKnownOffer Invocations(int own, int extra, int epic, int most, int[] slots, params (int Spell, int Grade)[] choices) =>
        new(PrcKnownSystem.Invocation, PrcKnownLearning.Warlock, own, extra, epic, most, new Dictionary<int, int>(), slots,
            choices.Select((c, i) => new PrcKnownChoice(i + 1, c.Spell, c.Grade, 0)).ToList());

    /// <summary>A slot takes its grade or a lower one; Extra Invocation's only below the highest grade; Epic's any.</summary>
    [Fact]
    public void InvocationsFitTheirGrades()
    {
        // A 6th level warlock with nothing known: three least slots and one lesser.
        var offer = Invocations(4, 0, 0, 2, [0, 3, 1, 0, 0, 0], (1, 1), (2, 1), (3, 1), (4, 1), (10, 2), (11, 2));
        Assert.NotNull(PrcKnownLearning.Fit(offer, [10, 1, 2, 3]));
        Assert.NotNull(PrcKnownLearning.Fit(offer, [1, 2, 3, 4]));          // the lesser slot holds a least one
        Assert.Null(PrcKnownLearning.Fit(offer, [10, 11]));                 // one lesser slot only
        Assert.Null(PrcKnownLearning.Fit(offer, [1, 1]));                   // twice
        Assert.Null(PrcKnownLearning.Fit(offer, [99]));                     // not offered

        // Extra Invocation: below the highest grade (least, at most lesser 2), into PRC8's list 255.
        var extra = Invocations(1, 1, 0, 2, [0, 0, 1, 0, 0, 0], (1, 1), (10, 2), (11, 2));
        var fit = PrcKnownLearning.Fit(extra, [10, 1])!;
        Assert.Contains(fit, x => x.Choice.Spell == 10 && x.List == PrcKnownLearning.Warlock);
        Assert.Contains(fit, x => x.Choice.Spell == 1 && x.List == PrcKnownLearning.ExtraList);
        Assert.Null(PrcKnownLearning.Fit(extra, [10, 11]));                 // the second lesser has nowhere to go

        var epic = Invocations(0, 0, 1, 2, [0, 0, 0, 0, 0, 0], (10, 2));
        Assert.Equal(PrcKnownLearning.EpicList, PrcKnownLearning.Fit(epic, [10])!.Single().List);
    }

    /// <summary>GetMaxMysteryLevelLearnable: the tier's first level, the next once two of it are known; initiate from 7, master from 13.</summary>
    [Fact]
    public void MysteryLevelsOpenTwoAtATime()
    {
        const int sc = PrcKnownLearning.Shadowcaster, ss = PrcKnownLearning.Shadowsmith;
        Assert.Equal(1, PrcKnownLearning.MaxMysteryLevel(sc, 3, [1], 1));
        Assert.Equal(2, PrcKnownLearning.MaxMysteryLevel(sc, 3, [1, 1], 2));
        Assert.Equal(3, PrcKnownLearning.MaxMysteryLevel(sc, 5, [1, 1, 2, 2], 3));
        Assert.Equal(3, PrcKnownLearning.MaxMysteryLevel(sc, 6, [1, 1, 2, 2], 4));   // before 7th: still the apprentice tier
        Assert.Equal(4, PrcKnownLearning.MaxMysteryLevel(sc, 7, [], 4));
        Assert.Equal(5, PrcKnownLearning.MaxMysteryLevel(sc, 9, [4, 4], 5));
        Assert.Equal(7, PrcKnownLearning.MaxMysteryLevel(sc, 13, [], 7));
        Assert.Equal(1, PrcKnownLearning.MaxMysteryLevel(ss, 13, [], 7));            // a shadowsmith never leaves the apprentice tier
    }

    [Fact]
    public void ClassesAreSortedIntoTheirSystems()
    {
        Assert.Equal(PrcKnownSystem.Invocation, PrcKnownLearning.SystemOf(PrcKnownLearning.DragonShaman));
        Assert.Equal(PrcKnownSystem.Utterance, PrcKnownLearning.SystemOf(PrcKnownLearning.Truenamer));
        Assert.Equal(PrcKnownSystem.Mystery, PrcKnownLearning.SystemOf(PrcKnownLearning.Shadowsmith));
        Assert.Null(PrcKnownLearning.SystemOf(10));
    }

    /// <summary>A 6th level warlock owes four invocations, least or lesser; they go into PRC8's list and onto the skin.</summary>
    [PrcFact]
    public void WarlockInvocationsAreLearntIntoPrcsLists()
    {
        var (f, w, pc, skin) = Setup(PrcKnownLearning.Warlock, 6); using var __ = f;
        var offer = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!;
        Assert.Equal((4, 0, 0, 2), (offer.Own, offer.Extra, offer.Epic, offer.MaxLevel));
        Assert.Equal([0, 3, 1, 0, 0, 0], offer.GradeSlots);
        Assert.All(offer.Choices, c => Assert.InRange(c.Level, 1, 2));
        log.WriteLine($"{offer.Choices.Count} choices");

        var lesser = offer.Choices.Where(c => c.Level == 2).Select(c => c.Spell).Take(2).ToList();
        var least = offer.Choices.Where(c => c.Level == 1).Select(c => c.Spell).Take(3).ToList();
        Assert.False(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, lesser));      // one lesser slot
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, [lesser[0], least[0]]));
        Assert.Equal(2, PrcPsionics.Read(w, pc, "PRC_InvocationList_112_TotalKnown"));
        Assert.Equal(3, PrcPsionics.Read(w, pc, "PRC_InvocationList_112_InvocationsKnownLevelArray_6"));  // size plus one
        Assert.Equal(2, skin.Properties.Count(p => p.Type == NwRules.IpBonusFeat));
        // Native: in the class's own known spells, by grade, and so in the book, used at will.
        Assert.Contains(lesser[0], pc.Classes[0].KnownSpells[2]);
        Assert.Contains(least[0], pc.Classes[0].KnownSpells[1]);
        var book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains("\"knownKind\":\"invocation\"", book);
        Assert.Contains($"\"spell\":{least[0]},", book);
        Assert.Contains("\"atWill\":true", book);

        var after = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!;
        Assert.Equal(2, after.Own);
        Assert.DoesNotContain(after.Choices, c => c.Spell == least[0]);                       // known now
        Assert.DoesNotContain(after.Choices, c => c.Level == 2);                              // the lesser slot is used
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, least.Skip(1).ToList()));
        Assert.Equal(0, PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!.Count);

        // Nothing left: PRC8's own level-up window stays shut.
        pc.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = PrcKnownLearning.Warlock;
        Assert.True(ArchvSpellbook.SuppressesNui(w, pc, ArchvSpellbook.PrcLevelUpWindowId));
    }

    /// <summary>Something still owed (a new character's first level): learnt in the book, PRC8's window stays shut.</summary>
    [PrcFact]
    public void AnOwedChoiceIsLearntInTheBook()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Warlock, 1); using var __ = f;
        pc.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = PrcKnownLearning.Warlock;
        Assert.True(ArchvSpellbook.SuppressesNui(w, pc, ArchvSpellbook.PrcLevelUpWindowId));
        var book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains("\"knownLearn\":{\"count\":1,", book);
        int spell = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!.Choices[0].Spell;
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, [spell]));
        book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains("\"knownLearn\":null", book);
    }

    /// <summary>PRC8's spells.2da names Inertial Surge as Defensive Edge: the class file's name is used, so the two differ.</summary>
    [PrcFact]
    public void AChoiceIsNamedAsItsClassFileNamesIt()
    {
        var (f, w, _, _) = Setup(PrcKnownLearning.Truenamer, 1); using var __ = f;
        Assert.Equal(16828497, PrcKnownLearning.NameRef(w, 3228));
        Assert.Equal(-1, PrcKnownLearning.NameRef(w, 3225));
        Assert.NotEqual(ProgressionRules.SpellName(w, 3225), ProgressionRules.SpellName(w, 3228));
    }

    /// <summary>A level lost takes back what it taught: out of the known spells, and PRC8's mystery counts (PRC8 leaves those).</summary>
    [PrcFact]
    public void ALostLevelTakesBackItsMysteries()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Shadowcaster, 4); using var __ = f;
        var two = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Shadowcaster)!.Choices.Take(2).Select(c => c.Spell).ToList();
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Shadowcaster, two));
        Assert.Equal(2, PrcPsionics.Read(w, pc, "PRC_MysteryList_136_TotalKnown"));
        PrcKnownLearning.LevelLost(w, pc, PrcKnownLearning.Shadowcaster, pc.TotalLevel, two);
        Assert.Equal(0, PrcPsionics.Read(w, pc, "PRC_MysteryList_136_TotalKnown"));
        Assert.DoesNotContain(pc.Classes[0].KnownSpells.SelectMany(l => l), two.Contains);
        Assert.Equal(4, PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Shadowcaster)!.Own);   // to learn again
    }

    /// <summary>Owed at the first level: the level-up's own step (SpellRelearn) offers it, recommends and learns it.</summary>
    [PrcFact]
    public void AnOwedChoiceIsLearntOnTheLevelUpStep()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Warlock, 1); using var __ = f;
        Assert.Equal(PrcKnownLearning.Warlock, OpenWinter.Game.Progression.SpellRelearn.OwedClass(w, pc));
        var none = OpenWinter.Game.Progression.SpellRelearn.Plan(w, pc, PrcKnownLearning.Warlock, []);
        Assert.Contains(none.Errors, e => e.Code == "spells");                                   // one still to choose
        var picks = OpenWinter.Game.Progression.SpellRelearn.Recommended(w, pc, PrcKnownLearning.Warlock);
        Assert.Single(picks.Values.SelectMany(l => l));
        Assert.True(OpenWinter.Game.Progression.SpellRelearn.Plan(w, pc, PrcKnownLearning.Warlock, picks).Ok);
        Assert.Empty(OpenWinter.Game.Progression.SpellRelearn.Learn(w, pc, PrcKnownLearning.Warlock, picks));
        Assert.Equal(1, PrcPsionics.Read(w, pc, "PRC_InvocationList_112_TotalKnown"));
        Assert.Equal(-1, OpenWinter.Game.Progression.SpellRelearn.OwedClass(w, pc));
    }

    /// <summary>A path's three mysteries known: a bonus feat is owed (PRC8 offered it only from its old conversation).</summary>
    [PrcFact]
    public void ACompletedPathOwesABonusFeat()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Shadowcaster, 4); using var __ = f;
        Assert.Equal(0, PrcKnownLearning.PathBonusesOwed(w, pc));
        PrcPsionics.Write(w, pc, "PRC_PathTotal__5", 3);
        PrcPsionics.Write(w, pc, "PRC_PathTotal__6", 2);
        Assert.Equal(1, PrcKnownLearning.PathBonusesOwed(w, pc));
        Assert.Contains("\"pathBonus\":1", System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc)));
        PrcPsionics.Write(w, pc, "PathBonus1", 23673);
        Assert.Equal(0, PrcKnownLearning.PathBonusesOwed(w, pc));
    }

    /// <summary>A 4th level truenamer: four of the Evolving Mind (up to level 2) and one of the Crafted Tool (level 1).</summary>
    [PrcFact]
    public void TruenamerUtterancesAreCountedPerLexicon()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Truenamer, 4); using var __ = f;
        var offer = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Truenamer)!;
        Assert.Equal(4, offer.PerGroup[1]);
        Assert.Equal(1, offer.PerGroup[2]);
        Assert.Equal(0, offer.PerGroup[3]);
        Assert.All(offer.Choices.Where(c => c.Group == 1), c => Assert.InRange(c.Level, 1, 2));
        Assert.All(offer.Choices.Where(c => c.Group == 2), c => Assert.Equal(1, c.Level));
        Assert.DoesNotContain(offer.Choices, c => c.Group == 3);

        var tools = offer.Choices.Where(c => c.Group == 2).Select(c => c.Spell).Take(2).ToList();
        Assert.Null(PrcKnownLearning.Fit(offer, tools));                                     // one of the Crafted Tool
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Truenamer, [tools[0]]));
        Assert.Equal(1, PrcPsionics.Read(w, pc, "PRC_UtteranceList_2282_TotalKnown"));
        Assert.Equal(0, PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Truenamer)!.PerGroup[2]);
    }

    /// <summary>A 4th level shadowcaster: first-level mysteries only, until two of them are known.</summary>
    [PrcFact]
    public void ShadowcasterMysteriesOpenByLevel()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Shadowcaster, 4); using var __ = f;
        var offer = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Shadowcaster)!;
        Assert.Equal(4, offer.Own);
        Assert.All(offer.Choices, c => Assert.Equal(1, c.Level));
        var two = offer.Choices.Take(2).ToList();
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Shadowcaster, two.Select(c => c.Spell).ToList()));
        Assert.Equal(2, PrcPsionics.Read(w, pc, "PRC_MysteryList_136_TotalKnown"));
        var after = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Shadowcaster)!;
        Assert.Contains(after.Choices, c => c.Level == 2);                                    // two first-level known
        Assert.Equal(2, after.Own);
    }

    /// <summary>An older save knows its invocations by PRC8's feat only: loading puts them in the class's known spells.</summary>
    [PrcFact]
    public void FeatOnlyInvocationsAreMergedIntoKnownSpells()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Warlock, 2); using var __ = f;
        var choice = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!.Choices[0];
        var file = w.Resources.TwoDA("cls_inv" + w.Resources.TwoDA("classes").Get(PrcKnownLearning.Warlock, "FeatsTable").ToLowerInvariant()[8..]);
        pc.Feats.Add(file.GetInt(choice.Row, "FeatID", -1));
        Assert.DoesNotContain(choice.Spell, pc.Classes[0].KnownSpells[choice.Level]);
        PrcKnownLearning.MergeKnown(w, pc);
        Assert.Contains(choice.Spell, pc.Classes[0].KnownSpells[choice.Level]);
        Assert.Contains(PrcKnownLearning.Known(w, pc, PrcKnownLearning.Warlock), k => k.Spell == choice.Spell);
    }

    /// <summary>
    /// ForkAtWill on the class (接口需求 362): the invocation is learnt without PRC8's feat, the book casts it as a known spell,
    /// and the engine finds it a slot-free cast any number of times.
    /// </summary>
    [PrcFact]
    public void AnAtWillWarlockCastsItsInvocationsWithoutFeats()
    {
        var (f, w, pc, skin) = Setup(PrcKnownLearning.Warlock, 2); using var __ = f;
        ForkSpellListTests.ClassCells(w, (PrcKnownLearning.Warlock, "ForkAtWill", "1"));
        Assert.True(PrcKnownLearning.AtWill(w, PrcKnownLearning.Warlock));
        var spell = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!.Choices.First(c => c.Level == 1).Spell;
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, [spell]));
        Assert.DoesNotContain(skin.Properties, p => p.Type == NwRules.IpBonusFeat);
        Assert.Contains(spell, pc.Classes[0].KnownSpells[1]);
        var book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains($"\"spell\":{spell},\"meta\":0,\"ready\":1,\"total\":1,\"psiFeat\":0", book);
        for (int i = 0; i < 3; i++)
        {
            var slot = OpenWinter.Game.Spells.SpellSlots.Find(w, pc, spell, NwRules.MetaNone, PrcKnownLearning.Warlock, 0, false);
            Assert.NotNull(slot);
            Assert.True(slot!.AtWill);
            OpenWinter.Game.Spells.SpellSlots.Spend(w, pc, slot);
        }
        // Still owed nothing at level 2 beyond what PRC8 counts: the known spell counts as learnt.
        Assert.DoesNotContain(PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!.Choices, c => c.Spell == spell);
    }

    /// <summary>
    /// The blast card: the warlock's eldritch blast with the shapes and essences known (by their real spells), the essence set
    /// in each socket, Lord of All Essences' second socket; and the truenamer's switches with what is on.
    /// </summary>
    [PrcFact]
    public void TheBookShowsTheBlastAndTheSwitches()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Warlock, 6); using var __ = f;
        var file = w.Resources.TwoDA("cls_inv" + w.Resources.TwoDA("classes").Get(PrcKnownLearning.Warlock, "FeatsTable").ToLowerInvariant()[8..]);
        int Wrapper(int real)
        {
            for (int row = 0; row < file.RowCount; row++)
                if (file.GetInt(row, "RealSpellID", -1) == real)
                {
                    pc.Classes[0].KnownSpells[file.GetInt(row, "Level", 1)].Add(file.GetInt(row, "SpellID", -1));
                    return file.GetInt(row, "SpellID", -1);
                }
            throw new Xunit.Sdk.XunitException($"no row for {real}");
        }
        int frightful = Wrapper(18060), spear = Wrapper(18058);
        pc.Feats.Add(PrcKnownControls.BlastFeat);
        pc.Feats.Add(PrcKnownControls.LordFeat);
        pc.Locals.Ints[PrcKnownControls.Essence1] = 18060;
        pc.Locals.Ints[PrcKnownControls.SecondLocal] = 1;
        var json = System.Text.Json.JsonSerializer.Serialize(PrcKnownControls.State(w, pc, PrcKnownLearning.Warlock));
        log.WriteLine(json);
        Assert.Contains($"{{\"spell\":{PrcKnownControls.BlastSpell},\"feat\":{PrcKnownControls.BlastFeat}", json);
        Assert.Contains($"\"spell\":18058,\"feat\":", json);
        Assert.Contains($"\"cast\":{spear}", json);
        Assert.Contains($"{{\"spell\":{frightful},\"real\":18060,\"feat\":", json);
        Assert.Contains("\"slot\":1", json);
        Assert.Contains("\"second\":true", json);
        Assert.Contains($"\"lordFeat\":{PrcKnownControls.LordFeat}", json);
        Assert.Equal(3, PrcKnownControls.BlastDice(w, pc, 6));
        Assert.Equal(9, PrcKnownControls.BlastDice(w, pc, 20));
        var book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains("\"knownControls\":{", book);

        // A truenamer's switches: the feats owned, lit while PRC8's variable is set.
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Truenamer, Level = 3 });
        pc.Feats.Add(2172);
        pc.Feats.Add(2176);
        pc.Locals.Ints["PRC_TrueMeta_Empower"] = 1;
        json = System.Text.Json.JsonSerializer.Serialize(PrcKnownControls.State(w, pc, PrcKnownLearning.Truenamer));
        log.WriteLine(json);
        Assert.Contains("\"feat\":2172,\"spell\":0,", json);
        Assert.Matches("\"feat\":2172[^}]*\"on\":true", json);
        Assert.Matches("\"feat\":2176[^}]*\"on\":false", json);
        Assert.Contains("\"blast\":null", json);
    }

    /// <summary>
    /// From the level that opens lesser invocations, a level that teaches a new one may also trade a known one for another of the
    /// same grade or lower (PRC8's [Replace]): the class's known spells and PRC8's arrays name the new one.
    /// </summary>
    [PrcFact]
    public void AnInvokerExchangesAnInvocationForOneOfTheSameGradeOrLower()
    {
        var (f, w, pc, skin) = Setup(PrcKnownLearning.Warlock, 6); using var __ = f;
        var offer = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!;
        var least = offer.Choices.Where(c => c.Level == 1).Select(c => c.Spell).Take(2).ToList();
        var lesser = offer.Choices.First(c => c.Level == 2).Spell;
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Warlock, [lesser, least[0]]));
        var after = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Warlock)!;
        var exchange = PrcKnownLearning.Exchange(w, pc, after)!.Value;
        Assert.Contains((least[0], 1), exchange.Known);
        Assert.Contains(least[1], exchange.Choices[1]);
        Assert.DoesNotContain(exchange.Choices[1], s => offer.Choices.Any(c => c.Spell == s && c.Level == 2));   // not a higher grade
        Assert.Contains(least[1], exchange.Choices[2]);                                                          // a lower grade for a lesser one
        Assert.DoesNotContain(least[0], exchange.Choices[1]);                                                    // not one known

        Assert.Equal(-1, PrcKnownLearning.Replace(w, pc, PrcKnownLearning.Warlock, least[0], offer.Choices.First(c => c.Level == 2 && c.Spell != lesser).Spell));
        Assert.Equal(1, PrcKnownLearning.Replace(w, pc, PrcKnownLearning.Warlock, least[0], least[1]));
        Assert.DoesNotContain(least[0], pc.Classes[0].KnownSpells[1]);
        Assert.Contains(least[1], pc.Classes[0].KnownSpells[1]);
        string array = "PRC_InvocationList_112_InvocationsKnownLevelArray_6";
        var entries = Enumerable.Range(0, PrcPsionics.Read(w, pc, array) - 1).Select(i => PrcPsionics.ReadText(w, pc, array + "_" + i)).ToList();
        Assert.Contains(least[1].ToString(), entries);
        Assert.DoesNotContain(least[0].ToString(), entries);
        Assert.Equal(2, skin.Properties.Count(p => p.Type == NwRules.IpBonusFeat));                              // the old feat gone, the new one given
    }

    /// <summary>
    /// A dragon shaman's page: its breath (a radial breath as its choices), its auras lit while PRC8's aura object for them is
    /// in force, Touch of Vitality; and a truenamer's radial abilities (Say My Name) as class abilities.
    /// </summary>
    [PrcFact]
    public void TheBookShowsTheDragonsGiftsAndTheClassAbilities()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.DragonShaman, 4); using var __ = f;
        pc.Feats.AddRange([PrcKnownControls.ShamanBreath, 3953, 3954, 3961]);
        var aura = new Item { Tag = "VFX_DRACONIC_AURA_1" };
        w.Register(aura);
        aura.Locals.Ints["SpellID"] = 3765;                     // PowerAura, feat 3953
        pc.Locals.Objects["DraconicAura1"] = aura.Id;
        var json = System.Text.Json.JsonSerializer.Serialize(PrcKnownControls.State(w, pc, PrcKnownLearning.DragonShaman));
        log.WriteLine(json);
        Assert.Contains($"\"feat\":{PrcKnownControls.ShamanBreath}", json);
        Assert.Matches("\"feat\":3953[^}]*\"on\":true", json);
        Assert.Matches("\"feat\":3954[^}]*\"on\":false", json);
        Assert.Contains("\"touch\":[{", json);
        Assert.Contains("\"doubleAura\":false", json);

        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Truenamer, Level = 12 });
        pc.Feats.Add(2181);
        json = System.Text.Json.JsonSerializer.Serialize(PrcKnownControls.State(w, pc, PrcKnownLearning.Truenamer));
        log.WriteLine(json);
        Assert.Contains("\"abilities\":[{\"spell\":3417,\"feat\":2181,\"sub\":0}]", json);
        Assert.Contains("\"dragon\":null", json);

        // A shadowcaster's fundamental (shd_fund_*, a feat with uses) is one of its class abilities.
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Shadowcaster, Level = 2 });
        pc.Feats.Add(23665);
        json = System.Text.Json.JsonSerializer.Serialize(PrcKnownControls.State(w, pc, PrcKnownLearning.Shadowcaster));
        log.WriteLine(json);
        Assert.Contains("\"feat\":23665", json);
    }

    /// <summary>An utterance still in effect is held by the Law of Sequence: the book shows it not ready, marked.</summary>
    [PrcFact]
    public void AnUtteranceInEffectIsHeldByTheLawOfSequence()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Truenamer, 1); using var __ = f;
        var spell = PrcKnownLearning.Offer(w, pc, pc, PrcKnownLearning.Truenamer)!.Choices.First().Spell;
        Assert.True(PrcKnownLearning.Learn(w, pc, PrcKnownLearning.Truenamer, [spell]));
        Assert.False(PrcKnownControls.InSequence(w, pc, PrcKnownLearning.Truenamer, spell));
        // As PRC8 marks it (true_inc_truespk GetNormalUtterSpellId): the Master of the real spell cast, the reversed form's
        // real spell (cls_true_utter RealSpellID of the row's radial) giving the normal one's.
        var spells = w.Resources.TwoDA("spells");
        int reversed = spells.GetInt(spell, "SubRadSpell2", -1);
        Assert.True(reversed > 0);
        int real = PrcKnownLearning.RealSpell(w, PrcKnownLearning.Truenamer, reversed);
        Assert.NotEqual(reversed, real);
        pc.Locals.Ints[PrcKnownControls.SequenceLocal + spells.GetInt(real, "Master", -1)] = 1;
        Assert.True(PrcKnownControls.InSequence(w, pc, PrcKnownLearning.Truenamer, spell));
        var book = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc));
        Assert.Contains("\"ready\":0,", book);
        Assert.Contains("\"sequence\":true", book);
    }
}
