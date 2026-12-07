using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Domain slots and spontaneous conversion, by the book and under classic rules.</summary>
public class ClericPreparationTests
{
    const int Cleric = 2, Druid = 3;
    const int Bless = 1, CureLight = 2, InflictLight = 3, NaturesAlly = 4, Summon = 5, Prayer = 6, CallLightning = 7, Burn = 8, Scorch = 9, MassCure = 10, Plain = 11, SummonThree = 12;

    static World Make(bool classic = false)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("cleric preparation");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        // The druid's CanCastSpontaneously is 0, as in the game and PRC.
        Set("classes", """
                MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously
            0   **** **** **** **** **** **** **** ****
            1   **** **** **** **** **** **** **** ****
            2   1 0 1 gain WIS Cleric **** 1
            3   1 0 1 gain WIS Druid **** 0
            """);
        Set("gain", """
                SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3
            0   3 1 1 2
            1   3 1 1 2
            2   3 1 1 2
            3   3 1 1 2
            4   3 1 1 2
            """);
        Set("domains", """
                Label Level_1 Level_2 Level_3
            0   Fire  8       ****    9
            1   Good  ****    ****    ****
            """);
        Set("spells", """
                Label Name Wiz_Sorc Cleric Druid Innate SpontaneouslyCast MetaMagic
            0   **** **** **** **** **** **** 0 0
            1   Bless 1 **** 1 **** 1 0 63
            2   Cure_Light_Wounds 2 **** 1 1 1 1 63
            3   Inflict_Light_Wounds 3 **** 1 **** 1 1 63
            4   SPELL_SUMMON_NATURES_ALLY_1 4 **** **** 1 1 0 63
            5   Summon_Creature_I 5 1 1 1 1 0 63
            6   Prayer 6 **** 3 **** 3 0 63
            7   Call_Lightning 7 **** **** 3 3 0 63
            8   Burning_Hands 8 1 **** **** 1 0 63
            9   Fireball 9 3 **** **** 3 0 63
            10  Mass_Cure_Light_Wounds 10 **** 3 **** 3 1 63
            11  Cause_Fear 11 **** 1 **** 1 0 63
            12  Summon_Creature_III 12 3 3 3 3 0 63
            """);
        rm.Add(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        return w;
    }

    static Creature Caster(int cls, int goodEvil = 100)
    {
        var c = new Creature { GoodEvil = goodEvil };
        c.Abilities[NwRules.AbilityWis] = 13;   // one bonus slot of level 1
        c.Classes.Add(new CreatureClass { Class = cls, Level = 5, Domain1 = cls == Cleric ? 0 : -1, Domain2 = cls == Cleric ? 1 : -1 });
        return c;
    }

    static string? Prepare(World w, Creature c, int level, int slot, int spell) => SpellbookRequests.Memorize(w, c, c.Classes[0].Class, level, slot, spell, 0);
    static SpellSlot? Convert(World w, Creature c, int spell, int meta = 0) => SpellSlots.Find(w, c, spell, meta, c.Classes[0].Class, 0, spontaneous: true);

    [Fact]
    public void OneSlotOfEachLevelIsTheDomainSpells()
    {
        var w = Make();
        var c = Caster(Cleric);
        int slots = CreatureRules.MemorizedSlotCount(w, c, Cleric, 1);
        Assert.Equal(2, slots);                                        // the table already counts it
        Assert.Null(Prepare(w, c, 1, 0, Bless));
        Assert.NotNull(Prepare(w, c, 1, 1, Bless));                     // the last one is the domain's
        Assert.Null(Prepare(w, c, 1, 1, Burn));
        Assert.Contains((0, 1, 1), c.DomainSlots);
        Assert.Equal(slots, CreatureRules.MemorizedSlotCount(w, c, Cleric, 1));
        Assert.NotNull(Prepare(w, c, 1, 0, Burn));                      // one domain spell a level
        Assert.Null(Prepare(w, c, 1, 1, -1));
        Assert.Empty(c.DomainSlots);
        Assert.Null(Prepare(w, c, 1, 1, Burn));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(SpellSlots.Find(w, c, Burn, 0, Cleric, 1, false));
        Assert.Null(SpellSlots.Find(w, c, Burn, 0, Cleric, 0, false));  // only as a domain spell
        Assert.Null(Prepare(w, c, 2, 0, -1));                           // no domain spell at 2: no slot is kept there
    }

    [Fact]
    public void ClassicRulesLetDomainSpellsTakeAnySlot()
    {
        var w = Make(classic: true);
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 1, 0, Burn));
        Assert.Null(Prepare(w, c, 1, 1, Burn));
        Assert.Null(Prepare(w, c, 1, 0, Bless));
        Assert.Null(Prepare(w, c, 1, 1, Bless));
        Assert.Empty(c.DomainSlots);
    }

    [Fact]
    public void AClericConvertsByAlignmentFromTheSameOrAHigherLevel()
    {
        var w = Make();
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        Assert.Null(Prepare(w, c, 3, 1, Scorch));
        CreatureRules.RestoreSpells(w, c);
        Assert.Null(Convert(w, c, InflictLight));
        Assert.Null(Convert(w, c, Plain));
        Assert.NotNull(Convert(w, c, MassCure));
        var slot = Convert(w, c, CureLight)!;
        Assert.Equal((3, 0, 1), (slot.SlotLevel, slot.SlotIndex, slot.SpellLevel));
        Assert.Null(Convert(w, c, CureLight, NwRules.MetaQuicken));
        Assert.Equal((CureLight, 1, 1), SpellSlots.Conversions(w, c, 0).Single(x => x.Spell == CureLight));
        // Casting it the ordinary way never gives up another spell.
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: false));
        SpellSlots.Spend(w, c, slot);
        Assert.Null(Convert(w, c, CureLight));                          // the domain spell can't go
        Assert.True(c.Classes[0].Memorized[3][1].Ready);

        c.Classes[0].Memorized[3][0] = (Prayer, 0, true);
        c.GoodEvil = 0;
        Assert.NotNull(Convert(w, c, InflictLight));
        Assert.Null(Convert(w, c, CureLight));
        c.GoodEvil = 50;
        Assert.NotNull(Convert(w, c, CureLight));
        w.NeutralClericsInflict = true;
        Assert.NotNull(Convert(w, c, InflictLight));
        Assert.Null(Convert(w, c, CureLight));
    }

    [Fact]
    public void ADruidConvertsIntoSummons()
    {
        var w = Make();
        var c = Caster(Druid);
        Assert.Null(Prepare(w, c, 3, 0, CallLightning));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(Convert(w, c, NaturesAlly));
        Assert.Null(Convert(w, c, Summon));                             // the list has Nature's Ally at that level
        Assert.NotNull(Convert(w, c, SummonThree));                     // and none at this one
        Assert.Null(Convert(w, c, CureLight));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Null(Convert(w, c, NaturesAlly));
    }

    [Fact]
    public void ClassicConversionIsTheDatasAndTheSameLevel()
    {
        var w = Make(classic: true);
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        CreatureRules.RestoreSpells(w, c);
        Assert.Null(Convert(w, c, CureLight));
        Assert.NotNull(Convert(w, c, MassCure));
        Assert.Null(Prepare(w, c, 1, 0, Bless));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(Convert(w, c, CureLight));
        Assert.NotNull(Convert(w, c, InflictLight));
    }

    [Fact]
    public void FifthEditionPreparationSpendsTheLevelAndKeepsThePreparedSpell()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        Assert.Null(Prepare(w, c, 1, 0, Burn));
        CreatureRules.RestoreSpells(w, c);
        int before = CreatureRules.SlotsLeft(w, c, 0, 1);
        SpellSlots.Spend(w, c, Convert(w, c, CureLight)!);
        Assert.Equal(before - 1, CreatureRules.SlotsLeft(w, c, 0, 1));
        Assert.True(c.Classes[0].Memorized[1][0].Ready);
        SpellSlots.Spend(w, c, SpellSlots.Find(w, c, Burn, 0, Cleric, 1, false)!);
        Assert.Equal(before - 2, CreatureRules.SlotsLeft(w, c, 0, 1));
        Assert.True(c.Classes[0].Memorized[1][0].Ready);
    }

    [Fact]
    public void AFeatLetsAPreparedCasterConvertASpecificSpellIntoAnother()
    {
        var w = Make();
        var src = new MemorySource("fork spont");
        src.Set(ResKey.Of("fork_spont", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Feat Class From To Level\n0   900  3     7    2  ****\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL SUCCESSOR\n" + string.Concat(Enumerable.Range(0, 901).Select(i => i + "   f" + i + " ****\n"))));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = Caster(Druid);
        Assert.Null(Prepare(w, c, 1, 0, NaturesAlly));
        Assert.Null(Prepare(w, c, 3, 0, CallLightning));
        CreatureRules.RestoreSpells(w, c);
        Assert.Null(Convert(w, c, CureLight));                          // no feat: the druid has no such conversion
        c.Feats.Add(900);
        var slot = Convert(w, c, CureLight)!;
        Assert.Equal((3, 0, 1), (slot.SlotLevel, slot.SlotIndex, slot.SpellLevel));   // gave up Call Lightning, not Nature's Ally
        Assert.Equal((CureLight, 1, 1), SpellSlots.Conversions(w, c, 0).Single(x => x.Spell == CureLight));
        SpellSlots.Spend(w, c, slot);
        Assert.Null(Convert(w, c, CureLight));                          // nothing but Nature's Ally left to give up
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        c.Classes[0].Memorized[3][0] = (CallLightning, 0, true);
        Assert.Null(Convert(w, c, CureLight));
    }

    static void Feats(World w, string spont)
    {
        var src = new MemorySource("fork spont 768");
        src.Set(ResKey.Of("fork_spont", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + spont));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL SUCCESSOR\n" + string.Concat(Enumerable.Range(0, 901).Select(i => i + "   f" + i + " ****\n"))));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [Fact]
    public void AConversionPaidByASumOfLevelsTakesSeveralSpellsAndGivesThemBack()
    {
        var w = Make();
        Feats(w, "    Feat Class From To Level Total\n0   900  3     **** 6  3     4\n");
        var c = Caster(Druid);
        c.Feats.Add(900);
        Assert.Null(Prepare(w, c, 1, 0, NaturesAlly));
        Assert.Null(Prepare(w, c, 3, 0, CallLightning));
        CreatureRules.RestoreSpells(w, c);
        var slot = Convert(w, c, Prayer)!;                              // 1 + 3
        Assert.NotNull(slot.Also);
        Assert.Single(slot.Also!);
        Assert.Null(Convert(w, c, Prayer, NwRules.MetaQuicken));
        Assert.Equal(1, SpellSlots.Conversions(w, c, 0).Single(x => x.Spell == Prayer).Uses);
        Assert.NotNull(SpellSlots.FindSummedCounter(w, c, Prayer));
        SpellSlots.Spend(w, c, slot);
        Assert.False(c.Classes[0].Memorized[1][0].Ready);
        Assert.False(c.Classes[0].Memorized[3][0].Ready);
        Assert.Null(Convert(w, c, Prayer));
        SpellSlots.Restore(w, c, slot);
        Assert.True(c.Classes[0].Memorized[1][0].Ready);
        Assert.True(c.Classes[0].Memorized[3][0].Ready);
        c.Classes[0].Memorized[3][0] = (CallLightning, 0, false);
        Assert.Null(Convert(w, c, Prayer));                             // 1 level is not 4
    }

    [Fact]
    public void SpontaneousDomainCastingReplacesTheCureConversion()
    {
        var w = Make();
        Feats(w, "    Feat Class From To Level ToDomain\n0   900  2     **** **** ****  1\n");
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(Convert(w, c, CureLight));
        Assert.Null(Convert(w, c, Burn));
        c.Feats.Add(900);
        Assert.Null(Convert(w, c, CureLight));
        var slot = Convert(w, c, Burn)!;                                // a first-level domain spell for a third-level one
        Assert.Equal((3, 1), (slot.SlotLevel, slot.SpellLevel));
        Assert.Contains(SpellSlots.Conversions(w, c, 0), x => x.Spell == Burn);
        Assert.Contains(CureLight, SpellbookRequests.Preparable(w, c, 0, 1, domainSlot: true));
        Assert.Null(Prepare(w, c, 1, 1, CureLight));
    }

    [Fact]
    public void ASuddenMetamagicKeptToASchoolWaitsForOne()
    {
        var w = Make();
        var c = Caster(Cleric);
        c.Locals.Ints[ForkMetaMagic.SuddenLocal] = NwRules.MetaExtend;
        Assert.Equal(NwRules.MetaExtend, ForkMetaMagic.PendingSudden(w, c, Bless, 0));
        c.Locals.Strings[ForkMetaMagic.SuddenSchoolLocal] = "E";
        Assert.Equal(0, ForkMetaMagic.TakeSudden(w, c, Bless, 0));      // no School column here: not an enchantment
        Assert.Equal(NwRules.MetaExtend, c.Locals.Ints[ForkMetaMagic.SuddenLocal]);
        c.Locals.Ints[ForkMetaMagic.NextIgnoreResistLocal] = 10;
        Assert.Equal(10, ForkMetaMagic.TakeIgnoreResist(w, c));
        Assert.Equal(0, ForkMetaMagic.TakeIgnoreResist(w, c));
    }

    [Fact]
    public void TheSheetSaysWhatAClassCasts()
    {
        var w = Make();
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        CreatureRules.RestoreSpells(w, c);
        var e = Assert.Single(ForkSheetCasting.Of(w, c));
        Assert.Equal((Cleric, NwRules.AbilityWis, 11, false), (e.@class, e.ability, e.dcBase, e.spontaneous));
        Assert.Contains(0, e.domains.Select(d => d.id));
        var third = e.slots.Single(s => s.level == 3);
        Assert.Equal((2, 1), (third.max, third.left));
        Assert.Null(e.powerPoints);
        Assert.Equal("", e.school);
        string before = CharacterSheetVersion.Read(w, c);
        c.Classes[0].Memorized[3][0] = (Prayer, 0, false);
        Assert.Equal(0, ForkSheetCasting.Of(w, c)[0].slots.Single(s => s.level == 3).left);
        Assert.NotEqual(before, CharacterSheetVersion.Read(w, c));
    }

    [Fact]
    public void ASubSpellIsCastWithItsMastersSlot()
    {
        var w = Make();
        var src = new MemorySource("sub spells");
        var rows = w.Resources.TwoDA("spells");
        var text = new StringBuilder("2DA V2.0\n\n    " + string.Join(" ", rows.Columns) + " Master SubRadSpell1\n");
        for (int r = 0; r < rows.RowCount; r++)
            text.Append(r).Append("  ").Append(string.Join(" ", rows.Columns.Select(col => rows.Get(r, col) is { Length: > 0 } v ? v : "****")))
                .Append(r == Burn ? " " + Prayer : " ****").Append(r == Prayer ? " " + Burn : " ****").Append('\n');
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(text.ToString()));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = Caster(Cleric);
        Assert.Null(Prepare(w, c, 3, 0, Prayer));
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal((Prayer, -1), (SpellSlots.MasterOf(w, Burn), SpellSlots.MasterOf(w, Prayer)));
        var slot = SpellSlots.Find(w, c, Burn, SpellSlots.MetaAny, Cleric, 0, false, true)!;
        SpellSlots.Spend(w, c, slot);
        Assert.False(c.Classes[0].Memorized[3][0].Ready);
        c.SpellAbilities.Add(new SpellAbility { Spell = Prayer, Ready = true, CasterLevel = 5 });
        var ability = SpellSlots.Find(w, c, Burn, SpellSlots.MetaAny, NwRules.ClassInvalid, 0, false)!;
        Assert.Equal(Prayer, ability.Ability!.Spell);
    }

    [Fact]
    public void ALegacysLostSlotComesOutOfAPrcPreparedBook()
    {
        var w = Make();
        var c = Caster(Cleric);
        c.Locals.Strings["Spellbook1_2_0"] = "7";
        c.Locals.Strings["Spellbook1_2_1"] = "9";
        c.Locals.Strings["Spellbook1_2_2"] = "7";
        c.Locals.Strings["NewSpellbookMem_2_7"] = "2";
        c.Locals.Strings["NewSpellbookMem_2_9"] = "1";
        ForkLegacyCost.TakeFromPrepared(w, c);
        Assert.Equal("2", c.Locals.Strings["NewSpellbookMem_2_7"]);     // nothing lost
        c.Locals.Ints[ForkLegacyCost.SlotLocal + 1] = Cleric + 1;
        ForkLegacyCost.TakeFromPrepared(w, c);
        Assert.Equal(("1", "1"), (c.Locals.Strings["NewSpellbookMem_2_7"], c.Locals.Strings["NewSpellbookMem_2_9"]));
    }

    [Fact]
    public void TargetsPickedForAFeatWaitForTheRaySpell()
    {
        var w = Make();
        var src = new MemorySource("rays");
        src.Set(ResKey.Of("fork_rays", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Spell\n0   " + Scorch + "\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = Caster(Cleric);
        ForkCastTargets.Picked(c, [5u, 6u]);
        Assert.Null(ForkCastTargets.TakePicked(w, c, Burn));            // the feat's own spell leaves them
        Assert.Equal([5u, 6u], ForkCastTargets.TakePicked(w, c, Scorch)!);
        Assert.Null(ForkCastTargets.TakePicked(w, c, Scorch));
        ForkCastTargets.Picked(c, [5u]);
        ForkCastTargets.Picked(c, null);
        Assert.Null(ForkCastTargets.TakePicked(w, c, Scorch));
    }

    [Fact]
    public void ASetOfSpellsOfAnotherListCanBeTheConversionsTarget()
    {
        var w = Make();
        var src = new MemorySource("fork spont set");
        src.Set(ResKey.Of("fork_spont", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Feat Class From To Level ToSchool ToDescriptor ToList\n0   900  3     **** **** **** **** **** Wiz_Sorc\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL SUCCESSOR\n" + string.Concat(Enumerable.Range(0, 901).Select(i => i + "   f" + i + " ****\n"))));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var c = Caster(Druid);
        Assert.Null(Prepare(w, c, 3, 0, CallLightning));
        CreatureRules.RestoreSpells(w, c);
        Assert.Null(Convert(w, c, Burn));
        c.Feats.Add(900);
        Assert.NotNull(Convert(w, c, Burn));                                         // a wizard-list spell, taken at its level there
        Assert.Null(Convert(w, c, CureLight));                                            // not on the wizard list
        Assert.Contains(SpellSlots.Conversions(w, c, 0), x => x.Spell == Burn);
    }
}

