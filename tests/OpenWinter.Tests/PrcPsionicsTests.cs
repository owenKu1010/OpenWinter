using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>PRC8's own psionics in the book, read from the real PRC8 tables (skipped without that hak).</summary>
public class PrcPsionicsTests(ITestOutputHelper log)
{
    static string Hak => TestData.Config == null ? "" : Path.Combine(TestData.Config.UserRoot, "hak", "prc8_2das.hak");

    sealed class PrcFactAttribute : FactAttribute
    {
        public PrcFactAttribute()
        {
            if (!File.Exists(Hak)) Skip = "No prc8_2das.hak";
        }
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        w.Resources.AddFirst(new ErfSource(Hak));
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Race = 6;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = PrcPsionics.Psion, Level = 3 });
        return (f, w, pc);
    }

    /// <summary>Every power is used with a feat the engine accepts for it: the feat casts the spell, or its radial master.</summary>
    [PrcFact]
    public void EveryPowerIsCastByItsFeat()
    {
        var (f, w, _) = Setup(); using var __ = f;
        var feats = w.Resources.TwoDA("feat");
        var spells = w.Resources.TwoDA("spells");
        var wrong = new List<string>();
        foreach (int cls in PrcPsionics.Classes)
        {
            var list = PrcPsionics.Catalog(w, cls);
            Assert.NotEmpty(list);
            log.WriteLine($"class {cls}: {list.Count} powers");
            foreach (var p in list)
            {
                int cast = p.Sub != 0 ? spells.GetInt(p.Spell, "Master", -1) : p.Spell;
                bool listed = p.Sub == 0 || Enumerable.Range(1, 5).Any(i => spells.GetInt(cast, "SubRadSpell" + i, 0) == p.Sub);
                if (feats.GetInt(p.Feat, "SPELLID", -1) != cast || !listed)
                    wrong.Add($"class {cls} spell {p.Spell} feat {p.Feat} sub {p.Sub} casts {feats.GetInt(p.Feat, "SPELLID", -1)}");
            }
        }
        foreach (var line in wrong.Take(40)) log.WriteLine(line);
        var grip = PrcPsionics.Catalog(w, PrcPsionics.FistOfZuoken).Single(p => p.Spell == 15684); // its list names another feat
        Assert.Equal(21926, grip.Feat);
        Assert.True(wrong.Count == 0, $"{wrong.Count} powers: " + string.Join("; ", wrong.Take(8)));
    }

    static Item Skin(World w, Creature pc)
    {
        var skin = new Item { Tag = PrcPsionicLearning.SkinResRef };
        w.Register(skin);
        skin.Possessor = pc.Id;
        pc.Equipment[EquipSlot.CreatureArmour] = skin;
        return skin;
    }

    /// <summary>The powers still owed are learnt into PRC8's own lists and onto the skin, and no further than they go.</summary>
    [PrcFact]
    public void PowersAreLearntIntoPrcsListsAndTheSkin()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var skin = Skin(w, pc);
        var offer = PrcPsionicLearning.Offer(w, pc, pc, PrcPsionics.Psion)!;
        Assert.Equal((7, 0, 0, 2), (offer.Own, offer.Expanded, offer.Epic, offer.MaxLevel)); // a 3rd level psion
        Assert.DoesNotContain(offer.Choices, p => p.Outside);                              // nothing reaches those yet
        Assert.All(offer.Choices, p => Assert.InRange(p.Level, 1, 2));
        log.WriteLine($"{offer.Choices.Count} choices");

        var first = offer.Choices.Take(2).Select(p => p.Spell).ToList();
        Assert.False(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, [first[0], first[0]]));
        Assert.True(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, [first[0]]));
        Assert.True(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, [first[1]]));
        Assert.False(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, [first[0]]));        // known already

        const string list = "PRC_PsionicsPowerList_145";
        Assert.Equal(2, PrcPsionics.Read(w, pc, list + "_TotalKnown"));
        Assert.Equal(3, PrcPsionics.Read(w, pc, list + "_PowersKnownLevelArray_3"));          // size plus one
        Assert.Equal(2, skin.Properties.Count(p => p.Type == NwRules.IpBonusFeat));
        var known = PrcPsionics.Known(w, pc, PrcPsionics.Psion);
        Assert.All(first, spell => Assert.Contains(known, p => p.Spell == spell || p.Sub != 0 && w.Resources.TwoDA("spells").GetInt(p.Sub, "Master", -1) == spell));
        Assert.Equal(5, PrcPsionicLearning.Offer(w, pc, pc, PrcPsionics.Psion)!.Count);

        var rest = PrcPsionicLearning.Offer(w, pc, pc, PrcPsionics.Psion)!.Choices.Select(p => p.Spell).ToList();
        Assert.False(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, rest.Take(6).ToList()));
        Assert.True(PrcPsionicLearning.Learn(w, pc, PrcPsionics.Psion, rest.Take(5).ToList()));
        Assert.Equal(0, PrcPsionicLearning.Offer(w, pc, pc, PrcPsionics.Psion)!.Count);

        // PRC8's own window for this class stays shut.
        pc.Locals.Ints[ArchvSpellbook.NuiLevelUpClassVar] = PrcPsionics.Psion;
        Assert.True(ArchvSpellbook.SuppressesNui(w, pc, ArchvSpellbook.PrcLevelUpWindowId));
    }

    [PrcFact]
    public void ALevelUpPicksThePowersOwed()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Skin(w, pc);
        var empty = new LevelChoice { Class = PrcPsionics.Psion };
        var plan = ProgressionRules.Plan(w, pc, empty);
        var pick = Assert.Single(plan.Spells, p => p.PrcPowers);
        Assert.Equal(9, pick.AnyLevel);                                                      // all a 4th level psion knows
        Assert.Contains(plan.Errors, e => e.Code == "spells");
        var choice = new LevelChoice { Class = PrcPsionics.Psion };
        foreach (var (level, spells) in pick.Choices.OrderBy(k => k.Key))
        {
            int take = Math.Min(spells.Count, 9 - choice.Spells.Values.Sum(l => l.Count));
            if (take > 0) choice.Spells[level] = spells.Take(take).ToList();
        }
        var full = ProgressionRules.Plan(w, pc, choice);
        Assert.DoesNotContain(full.Errors, e => e.Code == "spells");
        LevelApplier.Apply(w, pc, choice, full, 4);
        Assert.Equal(9, PrcPsionics.Read(w, pc, "PRC_PsionicsPowerList_145_TotalKnown"));
        Assert.All(pc.Classes[0].KnownSpells, l => Assert.Empty(l));
    }

    [PrcFact]
    public void TheBookListsTheKnownPowersWithPointsAndKeepsTheSettings()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var all = PrcPsionics.Catalog(w, PrcPsionics.Psion);
        var plain = all.First(p => p.Sub == 0);
        var radial = all.First(p => p.Sub != 0);
        pc.Feats.AddRange([plain.Feat, radial.Feat]);
        var known = PrcPsionics.Known(w, pc, PrcPsionics.Psion);
        Assert.Contains(plain, known);
        Assert.Contains(radial, known);

        int table = w.Resources.TwoDA("cls_psbk_psion").GetInt(2, "PowerPoints", 0);
        Assert.True(table > 0);
        Assert.Equal(table + 3 * 4 / 2, PrcPsionics.MaxPoints(w, pc));

        PrcPsionics.SetOption(w, pc, false, 3, 1, 4);
        PrcPsionics.SetOption(w, pc, false, 3, 5, 99);          // held to six bits
        PrcPsionics.SetOption(w, pc, true, 2, 2, 7);
        Assert.Equal(new[] { 4, 0, 0, 0, 63 }, PrcPsionics.Decode(PrcPsionics.Read(w, pc, PrcPsionics.Variable(false, 3))));
        PrcPsionics.Use(w, pc, -2);
        PrcPsionics.SetWildSurge(w, pc, 1);                      // not a wilder
        PrcPsionics.SimpleDefaults(w, pc);

        var book = JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, pc));
        var cls = book.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("class").GetInt32() == PrcPsionics.Psion);
        var psi = cls.GetProperty("prcPsi");
        Assert.Equal(-2, psi.GetProperty("current").GetInt32());
        Assert.Equal(0, psi.GetProperty("wildSurge").GetInt32());
        Assert.Equal(3, PrcPsionics.Decode(psi.GetProperty("profiles")[2].GetInt32())[0]);
        Assert.Equal(7, PrcPsionics.Decode(psi.GetProperty("quick")[1].GetInt32())[1]);
        var shown = cls.GetProperty("levels").EnumerateArray().SelectMany(l => l.GetProperty("spells").EnumerateArray())
            .Select(s => (s.GetProperty("psiFeat").GetInt32(), s.GetProperty("psiSub").GetInt32())).ToList();
        Assert.Contains((plain.Feat, plain.Sub), shown);
        Assert.Contains((radial.Feat, radial.Sub), shown);

        PrcPsionics.Clear(w, pc, false, 3);
        Assert.Equal(0, PrcPsionics.Read(w, pc, PrcPsionics.Variable(false, 3)));
    }
}
