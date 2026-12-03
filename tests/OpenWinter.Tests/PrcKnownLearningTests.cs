using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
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

    /// <summary>Something still owed (a new character's first level): PRC8's window is let through to ask for it.</summary>
    [PrcFact]
    public void AnOwedChoiceLetsPrcsWindowThrough()
    {
        var (f, w, pc, _) = Setup(PrcKnownLearning.Warlock, 1); using var __ = f;
        pc.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = PrcKnownLearning.Warlock;
        Assert.False(ArchvSpellbook.SuppressesNui(w, pc, ArchvSpellbook.PrcLevelUpWindowId));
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
}
