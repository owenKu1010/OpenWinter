using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 108: fork_familiar.2da - other classes' levels in the familiar's level, its racial type, size and look,
/// the master's saves while it is near, and choices kept with the master. Request 212: a caster or manifester level
/// raised for as long as a tagged effect lasts.
/// </summary>
public class ForkFamiliarTests
{
    const int Bard = 1, Sorcerer = 9, Wizard = 10, Psion = 4, Toughness = 40, Aberration = 7, Outsider = 20;
    const int MindSpell = 1, PlainSpell = 2, MagicMissile = 107, MageArmor = 102;

    const string Rows =
        "0 **** 1    **** LEVELS     **** ****    **** **** ****\n" +
        "1 40   **** **** RACE       7    ****    **** **** ****\n" +
        "2 40   **** **** SIZE       1    ****    **** **** ****\n" +
        "3 40   **** **** APPEARANCE 5    ****    **** **** ****\n" +
        "4 **** 10   3    MASTERSAVE 2    0x10000 **** **** ****\n" +
        "5 **** 10   1    PICKS      1    ****    **** 1    ****\n" +
        "6 **** 10   7    PICKS      2    ****    **** 1    ****\n" +
        "7 **** **** **** MASTERSAVE 1    ****    **** 1    30\n" +
        "8 **** **** **** SIZE       1    ****    **** 1    ****\n" +
        "9 **** 10   5    RACE       20   ****    **** 1    ****\n";

    static (World W, Area Area) Make(bool classic = false, string rows = Rows)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("fork familiar");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_familiar", "  Feat Class MinLevel Kind Value Param Script Group Range Who\n" + string.Concat(rows.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 10 ? l + " ****\n" : l + "\n")));
        Table("prc_spells", "  Descriptor\n0 ****\n1 0x10000\n2 0x400\n");
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n");
        Table("t_book", "  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 3 25\n");
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n");
        Table("fork_powers", $"  Spell Script        Augment\n0 {MageArmor}   nw_s0_magearm 2\n");
        rm.AddFirst(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        w.Register(w.Module);
        var area = new Area { ResRef = "familiar_test", Tag = "familiar_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        return (w, area);
    }

    static Creature Master(World w, Area area, params (int Class, int Level)[] classes)
    {
        var c = new Creature { Tag = "master", Race = 6, CurrentHitPoints = 20, MaxHitPoints = 20, FamiliarType = 0 };
        Array.Fill(c.Abilities, 16);
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        return c;
    }

    [DataFact]
    public void AnotherClassCountsForTheFamiliarsLevelOnlyByTheTable()
    {
        var (w, area) = Make();
        var master = Master(w, area, (Wizard, 3), (Bard, 4), (Sorcerer, 2));
        Assert.Equal(5, CreatureRules.AssociateLevel(master, NwRules.AssociateFamiliar));   // the original's count stays
        Assert.Equal(9, ForkFamiliar.Level(w, master));
        var (classic, classicArea) = Make(classic: true);
        Assert.Equal(5, ForkFamiliar.Level(classic, Master(classic, classicArea, (Wizard, 3), (Bard, 4), (Sorcerer, 2))));
        var (none, noneArea) = Make(rows: "");
        Assert.Equal(3, ForkFamiliar.Level(none, Master(none, noneArea, (Wizard, 3), (Bard, 4))));
    }

    [DataFact]
    public void AFeatChangesTheSummonedFamiliarsTypeSizeAndLook()
    {
        var (w, area) = Make();
        var plain = Master(w, area, (Wizard, 1));
        var usual = CreatureRules.SummonAssociate(w, plain, NwRules.AssociateFamiliar)!;
        Assert.NotNull(usual);
        var master = Master(w, area, (Wizard, 1));
        master.Feats.Add(Toughness);
        var familiar = CreatureRules.SummonAssociate(w, master, NwRules.AssociateFamiliar)!;
        Assert.Equal(Aberration, familiar.Race);
        Assert.Equal(usual.Size + 1, familiar.Size);
        Assert.Equal(5, familiar.AppearanceType);
        Assert.NotEqual(Aberration, usual.Race);

        var (classic, classicArea) = Make(classic: true);
        var old = Master(classic, classicArea, (Wizard, 1));
        old.Feats.Add(Toughness);
        var same = CreatureRules.SummonAssociate(classic, old, NwRules.AssociateFamiliar)!;
        Assert.Equal((usual.Race, usual.Size, usual.AppearanceType), (same.Race, same.Size, same.AppearanceType));
    }

    [DataFact]
    public void TheMasterSavesBetterAgainstTheNamedSpellsWhileTheFamiliarIsNear()
    {
        var (w, area) = Make();
        var master = Master(w, area, (Wizard, 3));
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, master, MindSpell));          // no familiar yet
        var familiar = CreatureRules.SummonAssociate(w, master, NwRules.AssociateFamiliar)!;
        familiar.Position = master.Position + new Vector3(1.5f, 0, 0);                 // 5 feet
        Assert.Equal(2, ForkFamiliar.MasterSaveBonus(w, master, MindSpell));
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, master, PlainSpell));
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, master, -1));
        Assert.Equal(2, ForkFamiliar.MasterSaveBonus(w, master, -1, mindSave: true));      // request 456: any mind-affecting effect, not only a spell
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, master, MindSpell, mindSave: true)); // a spell's mind save is counted once, by the roll
        int near = CreatureRules.SpellSaveBonus(w, master, MindSpell, null);
        familiar.Position = master.Position + new Vector3(3f, 0, 0);
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, master, MindSpell));
        Assert.Equal(near - 2, CreatureRules.SpellSaveBonus(w, master, MindSpell, null));
        var low = Master(w, area, (Wizard, 2));                                        // the row asks for 3 levels
        CreatureRules.SummonAssociate(w, low, NwRules.AssociateFamiliar);
        Assert.Equal(0, ForkFamiliar.MasterSaveBonus(w, low, MindSpell));
    }

    [DataFact]
    public void AChoiceCountsOnceThePickIsMadeAndOnlyAsManyAsTheGroupGives()
    {
        var (w, area) = Make();
        var master = Master(w, area, (Wizard, 3));
        Assert.Equal(new[] { 7, 8 }, ForkFamiliar.Options(w, master));               // row 9 asks for 5 levels
        Assert.Equal(1, ForkFamiliar.Allowed(w, master, 1));
        Assert.DoesNotContain(8, ForkFamiliar.Rows(w, master));
        Assert.Equal(ForkFamiliar.NotOffered, ForkFamiliar.Pick(w, master, 9, true));
        Assert.Equal(ForkFamiliar.NotOffered, ForkFamiliar.Pick(w, master, 2, true));  // not a choice
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 8, true));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 8, true));        // again: nothing changes
        Assert.Equal(ForkFamiliar.GroupFull, ForkFamiliar.Pick(w, master, 7, true));
        Assert.Equal("8", master.Locals.Strings[ForkFamiliar.PicksLocal]);
        Assert.Contains(8, ForkFamiliar.Rows(w, master));

        var plain = CreatureRules.SummonAssociate(w, Master(w, area, (Wizard, 3)), NwRules.AssociateFamiliar)!;
        var familiar = CreatureRules.SummonAssociate(w, master, NwRules.AssociateFamiliar)!;
        Assert.Equal(plain.Size + 1, familiar.Size);

        // Summoning again takes a new choice.
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 8, false));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 7, true));
        familiar = CreatureRules.SummonAssociate(w, master, NwRules.AssociateFamiliar)!;
        Assert.Equal(plain.Size, familiar.Size);
        familiar.Position = master.Position + new Vector3(8f, 0, 0);                   // within 30 feet
        Assert.Equal(1, ForkFamiliar.MasterSaveBonus(w, master, PlainSpell));

        // More levels, more picks; a pick the master no longer meets stops counting.
        master.Classes[0].Level = 7;
        Assert.Equal(2, ForkFamiliar.Allowed(w, master, 1));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 9, true));
        Assert.Equal(ForkFamiliar.GroupFull, ForkFamiliar.Pick(w, master, 8, true));
        Assert.Equal(Outsider, CreatureRules.SummonAssociate(w, master, NwRules.AssociateFamiliar)!.Race);
        master.Classes[0].Level = 3;
        Assert.Equal(new[] { 7 }, ForkFamiliar.Rows(w, master).Where(r => r >= 7));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 7, false));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 9, false));
        Assert.False(master.Locals.Strings.ContainsKey(ForkFamiliar.PicksLocal));

        var (classic, classicArea) = Make(classic: true);
        var old = Master(classic, classicArea, (Wizard, 3));
        Assert.Equal(ForkFamiliar.Classic, ForkFamiliar.Pick(classic, old, 8, true));
        Assert.Empty(ForkFamiliar.Options(classic, old));
    }

    static Effect Tagged(string tag) => new() { Tag = tag };

    [DataFact]
    public void ATaggedEffectRaisesTheLevelASpellIsCastAt()
    {
        var (w, area) = Make();
        var c = Master(w, area, (Sorcerer, 5));
        CreatureRules.EnsureInit(w, c);
        c.Classes[0].KnownSpells[1].Add(MagicMissile);
        CreatureRules.RestoreSpells(w, c);
        int slots = CreatureRules.MemorizedSlotCount(w, c, Sorcerer, 1);
        Assert.Equal(5, SpellSlots.Find(w, c, MagicMissile, NwRules.MetaNone, Sorcerer, 0, false)!.CasterLevel);
        c.Effects.Add(Tagged("OW_CL_BONUS:1"));
        Assert.Equal(6, SpellSlots.Find(w, c, MagicMissile, NwRules.MetaNone, Sorcerer, 0, false)!.CasterLevel);
        Assert.Equal(6, SpellSlots.CheatCasterLevel(w, c, MagicMissile));
        Assert.Equal(5, SpellSlots.ClassCasterLevel(w, c, Sorcerer));                  // what the class gives stays
        Assert.Equal(slots, CreatureRules.MemorizedSlotCount(w, c, Sorcerer, 1));
        c.Effects.Add(Tagged("OW_CL_BONUS:1"));                                        // the same twice: the highest
        c.Effects.Add(Tagged("OW_CL_BONUS:3"));
        c.Effects.Add(Tagged("OW_CL_BONUS:-1"));                                       // penalties all count
        c.Effects.Add(Tagged("OW_CL_BONUS:-1"));
        c.Effects.Add(Tagged("OW_CL_BONUS:x"));
        c.Effects.Add(Tagged("OW_CL_BONUSES:9"));
        Assert.Equal(1, ForkLevelBoost.Caster(c));
        Assert.Equal(0, ForkLevelBoost.Manifester(c));
        Assert.Equal(6, SpellSlots.Find(w, c, MagicMissile, NwRules.MetaNone, Sorcerer, 0, false)!.CasterLevel);
        c.Effects.Clear();
        c.Effects.Add(Tagged("OW_CL_BONUS:-9"));
        Assert.Equal(1, SpellSlots.Find(w, c, MagicMissile, NwRules.MetaNone, Sorcerer, 0, false)!.CasterLevel);
    }

    [DataFact]
    public void ATaggedEffectRaisesTheManifesterLevelOfAPower()
    {
        var (w, area) = Make();
        var c = Master(w, area, (Psion, 3));
        CreatureRules.EnsureInit(w, c);
        c.Classes[0].KnownSpells[1].Add(MageArmor);
        int points = ForkPsionics.PointsLeft(w, c), top = ForkPsionics.MaxPowerLevel(w, c, Psion);
        ForkPsionics.SetAugment(c, 99);
        var slot = ForkPsionics.FindPower(w, c, 0, MageArmor)!;
        Assert.Equal((3, 3), (slot.CasterLevel, slot.Points));                         // 1 + one step of 2
        c.Effects.Add(Tagged("OW_PSI_ML_BONUS:2"));
        c.Effects.Add(Tagged("OW_CL_BONUS:4"));                                        // the other kind doesn't count
        slot = ForkPsionics.FindPower(w, c, 0, MageArmor)!;
        Assert.Equal((5, 5), (slot.CasterLevel, slot.Points));                         // two steps now fit
        Assert.Equal(3, ForkPsionics.ManifesterLevel(w, c, Psion));
        Assert.Equal((points, top), (ForkPsionics.PointsLeft(w, c), ForkPsionics.MaxPowerLevel(w, c, Psion)));
    }

    /// <summary>Request 380: a Who column sends rows to the animal companion instead of the familiar; picks (Group) work the same.</summary>
    [DataFact]
    public void WhoSendsARowToTheAnimalCompanionAndItsGroupPicksStillWork()
    {
        const string companionRows =
            "0 **** **** **** PICKS      1    ****    **** 1    ****      ****\n" +
            "1 **** **** **** SIZE       1    ****    **** 1    ****      COMPANION\n" +
            "2 **** **** **** SIZE       2    ****    **** **** ****      BOTH\n" +
            "3 **** **** **** SIZE       4    ****    **** **** ****      ****\n";
        var (w, area) = Make(rows: companionRows);
        var master = Master(w, area, (Wizard, 3));
        Assert.Equal([2, 3], ForkFamiliar.Rows(w, master));
        Assert.Equal([2], ForkFamiliar.Rows(w, master, companion: true));
        Assert.Equal([1], ForkFamiliar.Options(w, master));
        Assert.Equal(ForkFamiliar.Done, ForkFamiliar.Pick(w, master, 1, true));
        Assert.Equal([1, 2], ForkFamiliar.Rows(w, master, companion: true));
        Assert.Equal([2, 3], ForkFamiliar.Rows(w, master));
    }
}
