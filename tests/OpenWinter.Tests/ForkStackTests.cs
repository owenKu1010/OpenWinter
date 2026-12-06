using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 奥术大祭司（《荒野族裔》p.108-109）用的 fork_stack.2da / fork_asf.2da：职业等级叠到动物伙伴、荒野变形，
/// 动物伙伴兼魔宠，非金属轻中甲不计奥术失败，德鲁伊的护甲限制（PnP 才有），以及先决 DIVSPELL。
/// </summary>
public class ForkStackTests
{
    const int Druid = 3, Ranger = 7, Wizard = 10, Hierophant = 60;
    const int WildShape = 305, WildShape2 = 335, WildShape3 = 336, Companion = 199, IgnoreAsf = 500, Plain = 501, Scry = 502, Shared = 503, Everyone = 504;

    static World Make(bool classic = false, bool tables = true, string? rows = null)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("fork stack");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set("classes", """
    Name Label SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil FeatsTable
0   -1 0 **** **** **** **** **** ****
3   -1 Druid 1 0 1 cls_spgn **** cls_feat_druid
4   -1 Fighter 0 0 **** **** **** cls_feat_fight
7   -1 Ranger 1 0 1 cls_spgn **** ****
8   -1 Rogue 0 0 **** **** **** cls_feat_rog
10  -1 Wizard 1 1 1 cls_spgn **** cls_feat_wiz
60  -1 Hierophant 0 0 **** **** **** cls_feat_hiero
""");
        Set("cls_spgn", "    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3\n0   3 1 **** ****\n1   3 2 **** ****\n2   3 2 1 ****\n3   3 3 2 ****\n4   3 3 2 1\n");
        Set("cls_feat_druid", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Comp {Companion} 3 1\n1   WS {WildShape} 3 5\n2   WS2 {WildShape2} 3 6\n3   WS3 {WildShape3} 3 7\n4   Shared {Shared} 0 1\n5   Everyone {Everyone} 0 1\n");
        Set("cls_feat_fight", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Everyone {Everyone} 0 1\n");
        Set("cls_feat_rog", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Everyone {Everyone} 0 1\n");
        Set("cls_feat_wiz", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Shared {Shared} 0 1\n");
        Set("cls_feat_hiero", $"    FeatLabel FeatIndex List GrantedOnLevel\n0   Asf {IgnoreAsf} 3 1\n");
        var feat = new StringBuilder("    LABEL SPELLID\n");
        feat.Append($"{Companion} AnimalCompanion 317\n{WildShape} WildShape 401\n{WildShape2} WildShape2 401\n{WildShape3} WildShape3 401\n{IgnoreAsf} IgnoreAsf ****\n{Plain} Plain ****\n{Scry} ScryFamiliar 401\n{Shared} Maneuver 401\n{Everyone} HorseMenu 401\n{PrcDruidShifting.FeatTrueForm} TrueForm 401\n");
        Set("feat", feat.ToString());
        Set("parts_chest", "    ACBONUS\n0   0\n1   1\n2   2\n3   3\n4   4\n5   5\n" + string.Concat(Enumerable.Range(6, 39).Select(i => $"{i}   {(i is 22 or 29 or 43 or 44 ? 3 : 0)}\n")));
        Set("armor", "    ARCANEFAILURE%\n0   0\n1   5\n2   10\n3   20\n4   20\n5   30\n");
        if (tables)
        {
            Set(ForkStack.Table, rows != null ? "    Class What Base Match\n" + rows : $"""
    Class What Base Match
0   {Hierophant} COMPANION **** ****
1   {Hierophant} COMPFAMILIAR **** ****
2   {Hierophant} FEATS {Druid} Shape
3   {Hierophant} DRUIDARMOR **** ****
4   {Hierophant} COMPFEAT 13 {Scry}
""");
            Set(ForkStack.FailureTable, $"    Feat MaxAC Metal\n0   {IgnoreAsf} 5 0\n");
        }
        Set("spells", "    Label HostileSetting ImpactScript Range\n0   Bless 0 **** T\n1   Hold 1 **** T\n2   Ray 1 **** S\n");
        SparseRows.Densify(src);
        rm.Add(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Make(World w, params (int Class, int Level)[] classes)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 16;
        c.Abilities[NwRules.AbilityWis] = 16;
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, c);
        w.Register(c);
        return c;
    }

    static void Wear(Creature c, int torso, int metal = 0)
    {
        var item = new Item { BaseItem = 16, Template = new GffStruct(0).SetByte("ArmorPart_Torso", (byte)torso) };
        if (metal != 0) item.Locals.Ints[ForkWeatherSystem.MetalLocal] = metal;
        c.Equipment[EquipSlot.Chest] = item;
    }

    [Fact]
    public void HierophantLevelsAddToTheCompanionButNotTheFamiliar()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        Assert.Equal(7, CreatureRules.AssociateLevel(w, c, NwRules.AssociateCompanion));
        Assert.Equal(3, CreatureRules.AssociateLevel(w, c, NwRules.AssociateFamiliar));
        Assert.Equal(4, CreatureRules.AssociateLevel(w, Make(w, (Ranger, 4), (Wizard, 3), (Hierophant, 2)), NwRules.AssociateCompanion));
    }

    /// <summary>PHB p.35: the powers stay away for 24 hours after the metal armour comes off (tabletop rules only).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNaturePowersComeBack24HoursAfterTheArmourComesOff(bool classic)
    {
        var w = Make(classic);
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        Wear(c, 5);
        var armour = c.Equipment[EquipSlot.Chest];
        c.Equipment.Remove(EquipSlot.Chest);
        ForkStack.Unequipped(w, c, armour, EquipSlot.Chest);
        Assert.Equal(!classic, ForkStack.ArmourForbidden(w, c));
        Assert.Equal(classic ? 0 : 24, ForkStack.LingerHours(w, c));
        Assert.Equal(classic, ForkStack.BlockedMessage(w, c) == ForkStack.ArmourMessage);   // taken off: the message says hours, not "in metal armor"
        w.Clock.AddHours(23);
        Assert.Equal(!classic, ForkStack.ArmourForbidden(w, c));
        w.Clock.AddHours(1);
        Assert.False(ForkStack.ArmourForbidden(w, c));
        Wear(c, 3, -1);                                                   // hide armour coming off leaves nothing behind
        var hide = c.Equipment[EquipSlot.Chest];
        c.Equipment.Remove(EquipSlot.Chest);
        ForkStack.Unequipped(w, c, hide, EquipSlot.Chest);
        Assert.False(ForkStack.ArmourForbidden(w, c));
    }

    /// <summary>PHB p.35: padded, leather and hide armour carry no studs; studded leather (the same bonus as hide) and chain shirts do.</summary>
    [Theory]
    [InlineData(1, false)]    // padded
    [InlineData(2, false)]    // leather
    [InlineData(43, false)]   // hide armour
    [InlineData(44, false)]
    [InlineData(22, true)]    // studded leather
    [InlineData(29, true)]
    [InlineData(4, true)]     // chain shirt
    public void ArmourIsMetalByItsModelNotByItsBonusAlone(int torso, bool metal)
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        Wear(c, torso);
        Assert.Equal(metal, ForkStack.ArmourForbidden(w, c));
        Wear(c, torso, metal ? -1 : 1);   // the item's own word wins either way
        Assert.Equal(!metal, ForkStack.ArmourForbidden(w, c));
    }

    /// <summary>The options' switch for the druid's armour vows: off, metal armour and the 24 hours after hold nothing back.</summary>
    [Fact]
    public void TheDruidArmourSwitchLeavesTheVowsOut()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        Wear(c, 5);
        Assert.True(ForkStack.ArmourForbidden(w, c));
        var (off, off2) = World.PnpWith(w.PnpOff, w.PnpOff2, PnpRule.DruidArmour, leftOut: true);
        w.PnpOffChoice = off;
        w.PnpOff2Choice = off2;
        Assert.False(ForkStack.ArmourForbidden(w, c));
        Assert.False(ForkStack.ArmourStopsSpells(w, c, Druid));
    }

    /// <summary>The druid's own row: only druid spells and druid feats, and the hierophant row is not needed for it.</summary>
    [Fact]
    public void ADruidAloneIsHeldToMetalArmourByItsOwnRow()
    {
        var w = Make(rows: $"0   {Druid} DRUIDARMOR {Druid} ****\n");
        var druid = Make(w, (Druid, 5));
        Wear(druid, 5);
        Assert.True(ForkStack.ArmourStopsSpells(w, druid, Druid));
        Assert.True(ForkStack.ArmourForbids(w, druid, WildShape));
        Assert.False(ForkStack.ArmourForbids(w, druid, Companion));       // calling the companion is extraordinary
        var wizard = Make(w, (Wizard, 5));
        Wear(wizard, 5);
        Assert.False(ForkStack.ArmourForbidden(w, wizard));
    }

    /// <summary>PHB p.48: a ranger's companion is that of a druid of half his level, stacking with druid levels; classic rules keep the greater.</summary>
    [Theory]
    [InlineData(false, 0, 7, 3)]
    [InlineData(false, 4, 5, 6)]
    [InlineData(true, 0, 7, 7)]
    [InlineData(true, 4, 5, 5)]
    public void ARangerCountsHalfHisLevelsUnderTabletopRules(bool classic, int druid, int ranger, int expected)
    {
        var w = Make(classic, tables: false);
        var c = druid > 0 ? Make(w, (Druid, druid), (Ranger, ranger)) : Make(w, (Ranger, ranger));
        Assert.Equal(expected, CreatureRules.AssociateLevel(w, c, NwRules.AssociateCompanion));
    }

    [Fact]
    public void WithoutTheTablesNothingChanges()
    {
        var w = Make(tables: false);
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        Assert.Equal(3, CreatureRules.AssociateLevel(w, c, NwRules.AssociateCompanion));
        Assert.Empty(ForkStack.DueFeats(w, c, Hierophant));
        Assert.Equal(0, ForkStack.FamiliarPowerLevel(w, c));
        Wear(c, 5);
        Assert.False(ForkStack.ArmourForbidden(w, c));
        Assert.Equal(30, CreatureRules.ArcaneSpellFailure(w, c));
    }

    [Fact]
    public void WildShapeComesAtDruidPlusHierophantLevel()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 3));           // counts as a 6th-level druid
        Assert.Equal([WildShape, WildShape2], ForkStack.DueFeats(w, c, Hierophant));
        c.Feats.Add(WildShape);
        Assert.Equal([WildShape2], ForkStack.DueFeats(w, c, Hierophant));
        Assert.Equal([WildShape2], ForkStack.DueFeats(w, c, Druid));          // a druid level taken later counts the same
        Assert.Empty(ForkStack.DueFeats(w, c, Wizard));
        Assert.DoesNotContain(Companion, ForkStack.DueFeats(w, c, Hierophant));
    }

    [Fact]
    public void NoDruidLevelsNoWildShape()
    {
        var w = Make();
        var c = Make(w, (Ranger, 4), (Wizard, 3), (Hierophant, 10));
        Assert.Equal([Scry], ForkStack.DueFeats(w, c, Hierophant));          // master level 13: only scry on familiar
    }

    [Fact]
    public void LevelUpGrantsTheStackedFeats()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 1));
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Hierophant }, player: false, checkVariables: false);
        Assert.Contains(WildShape, plan.GrantedFeats);                      // druid 3 + hierophant 2
        Assert.DoesNotContain(WildShape2, plan.GrantedFeats);
    }

    [Fact]
    public void TheWildShapeScriptReadsTheSumAsDruidLevels()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Hierophant, 4));
        Assert.Equal(0, ForkStack.ScriptLevels(c, Druid));
        using (ForkStack.ScriptScope(w, c, WildShape))
        {
            Assert.Equal(4, ForkStack.ScriptLevels(c, Druid));
            Assert.Equal(0, ForkStack.ScriptLevels(c, Wizard));
            Assert.Equal(0, ForkStack.ScriptLevels(Make(w, (Druid, 3)), Druid));
        }
        Assert.Equal(0, ForkStack.ScriptLevels(c, Druid));
        Assert.Null(ForkStack.ScriptScope(w, c, Plain));
        Assert.Null(ForkStack.ScriptScope(w, c, -1));
    }

    [Theory]
    [InlineData(2, 0, 0)]        // leather: ignored
    [InlineData(43, 0, 0)]       // hide: ignored
    [InlineData(22, 0, 20)]      // studded leather has metal studs
    [InlineData(4, 0, 20)]       // chain shirt and heavier count as metal
    [InlineData(2, 1, 10)]       // an item marked as metal
    [InlineData(4, -1, 0)]       // a medium armour marked as not metal (dragonhide)
    public void NonMetalLightAndMediumArmourHasNoArcaneFailure(int torso, int metal, int expected)
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 1));
        c.Feats.Add(IgnoreAsf);
        Wear(c, torso, metal);
        Assert.Equal(expected, CreatureRules.ArcaneSpellFailure(w, c));
        c.Feats.Remove(IgnoreAsf);
        Assert.NotEqual(0, CreatureRules.ArcaneSpellFailure(w, c));
    }

    [Fact]
    public void MetalArmourTakesTheNaturePowersAwayUnderTabletopRulesOnly()
    {
        var w = Make();
        var c = Make(w, (Druid, 5), (Wizard, 3), (Hierophant, 1));
        c.Feats.Add(WildShape);
        Wear(c, 43);
        Assert.False(ForkStack.ArmourForbidden(w, c));
        Assert.False(ForkStack.ArmourForbids(w, c, WildShape));
        Wear(c, 5);
        Assert.True(ForkStack.ArmourForbidden(w, c));
        Assert.True(ForkStack.ArmourForbids(w, c, WildShape));
        Assert.False(ForkStack.ArmourForbids(w, c, Plain));
        Assert.Equal(0, CreatureRules.MaxFeatUses(w, c, WildShape));
        Assert.False(ForkStack.ArmourForbidden(w, Make(w, (Druid, 5))));     // a plain druid has no row: left alone

        var classic = Make(classic: true);
        var d = Make(classic, (Druid, 5), (Wizard, 3), (Hierophant, 1));
        Wear(d, 5);
        Assert.False(ForkStack.ArmourForbidden(classic, d));
    }

    [Fact]
    public void SmallAndLargeShieldsAreSteelAndTheTowerShieldIsWood()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Hierophant, 1));
        var shield = new Item { BaseItem = 14, Template = new GffStruct(0) };
        c.Equipment[EquipSlot.LeftHand] = shield;
        Assert.True(ForkStack.ArmourForbidden(w, c));                       // small shield = light steel shield
        shield.Locals.Ints[ForkWeatherSystem.MetalLocal] = -1;              // a blueprint marked wooden
        Assert.False(ForkStack.ArmourForbidden(w, c));
        c.Equipment[EquipSlot.LeftHand] = new Item { BaseItem = 56, Template = new GffStruct(0) };
        Assert.True(ForkStack.ArmourForbidden(w, c));                       // large shield = heavy steel shield
        var tower = new Item { BaseItem = 57, Template = new GffStruct(0) };
        c.Equipment[EquipSlot.LeftHand] = tower;
        Assert.False(ForkStack.ArmourForbidden(w, c));                      // the tower shield is wooden
        tower.Locals.Ints[ForkWeatherSystem.MetalLocal] = 1;                // a steel tower shield (Races of Stone)
        Assert.True(ForkStack.ArmourForbidden(w, c));
    }

    [Fact]
    public void ScryOnFamiliarComesAtMasterLevel13()
    {
        var w = Make();
        Assert.DoesNotContain(Scry, ForkStack.DueFeats(w, Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 9)), Hierophant));
        var master = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 10));    // arcane 3 + hierophant 10 = 13
        Assert.Contains(Scry, ForkStack.DueFeats(w, master, Hierophant));
        Assert.Contains(Scry, ForkStack.DueFeats(w, Make(w, (Druid, 3), (Wizard, 7), (Hierophant, 6)), Wizard));
        Assert.DoesNotContain(Scry, ForkStack.DueFeats(w, Make(w, (Wizard, 17)), Wizard));
        master.Feats.Add(Scry);
        Assert.DoesNotContain(Scry, ForkStack.DueFeats(w, master, Hierophant));
        Assert.False(ForkStack.ArmourForbids(w, master, Scry));
        Wear(master, 5);
        Assert.True(ForkStack.ArmourForbids(w, master, Scry));              // a spell-like ability
    }

    [Fact]
    public void TheCompanionGainsAFamiliarsPowers()
    {
        var w = Make();
        var master = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));     // arcane 3 + hierophant 4 = 7
        Assert.Equal(7, ForkStack.FamiliarPowerLevel(w, master));
        var beast = Make(w);
        beast.Abilities[NwRules.AbilityInt] = 2;
        beast.Master = master.Id;
        beast.AssociateType = NwRules.AssociateCompanion;
        beast.Race = 8;                                                     // an animal
        ForkStack.Empower(w, master, beast);
        Assert.Equal(9, beast.Abilities[NwRules.AbilityInt]);               // PHB p.53: master level 7-8
        Assert.Contains(212, beast.Feats);
        Assert.Equal(19, beast.Race);
        Assert.Equal(0, CreatureRules.SpellResistance(w, beast));           // from master level 11
        // empathic link, speak with master, speak with animals of its kind (request 176)
        Assert.Equal(1, master.Locals.Ints["OW_EMPATHIC_LINK"]);
        Assert.Equal(1, beast.Locals.Ints["OW_SPEAK_MASTER"]);
        Assert.Equal(1000 + beast.AppearanceType, beast.Locals.Ints["OW_SPEAK_KIND"]);

        // at master level 4 the companion can't speak yet (master level 5 and 7); a higher level brings both
        var young = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 1));
        var cub = Make(w, (Druid, 4));
        cub.Abilities[NwRules.AbilityInt] = 2;
        cub.Master = young.Id;
        cub.AssociateType = NwRules.AssociateCompanion;
        ForkStack.Empower(w, young, cub);
        Assert.Equal(1, young.Locals.Ints["OW_EMPATHIC_LINK"]);
        Assert.False(cub.Locals.Ints.ContainsKey("OW_SPEAK_MASTER"));
        Assert.False(cub.Locals.Ints.ContainsKey("OW_SPEAK_KIND"));
        young.Classes.First(x => x.Class == Hierophant).Level = 2;           // 5
        ForkStack.Empower(w, young, cub);
        Assert.Equal(1, cub.Locals.Ints["OW_SPEAK_MASTER"]);
        Assert.False(cub.Locals.Ints.ContainsKey("OW_SPEAK_KIND"));
        // Intelligence 8 to 10 (master level 5 to 9) is one more skill point a hit die, shared by Listen and Spot
        int ranks = cub.Skills[6] + cub.Skills[17];
        young.Classes.First(x => x.Class == Hierophant).Level = 6;           // 9
        ForkStack.Empower(w, young, cub);
        Assert.Equal(10, cub.Abilities[NwRules.AbilityInt]);
        Assert.Equal(ranks + 4, cub.Skills[6] + cub.Skills[17]);
        ForkStack.Empower(w, young, cub);                                    // not twice
        Assert.Equal(ranks + 4, cub.Skills[6] + cub.Skills[17]);

        master.Classes.First(x => x.Class == Hierophant).Level = 8;
        Assert.Equal(16, CreatureRules.SpellResistance(w, beast));
        Assert.Equal(0, ForkStack.FamiliarPowerLevel(w, Make(w, (Druid, 3), (Wizard, 3))));
    }

    /// <summary>A group report: in wild shape every feat showed 0 uses, rest gave nothing back and the shape couldn't be
    /// left. The vows take only the vowed classes' own powers: a feat another class also lists stays, and so does the
    /// way back to one's own form.</summary>
    [Fact]
    public void MetalTakesOnlyTheVowedClassesOwnPowers()
    {
        var w = Make(rows: $"0   {Druid} DRUIDARMOR {Druid} ****\n1   {Hierophant} DRUIDARMOR **** ****\n");
        var c = Make(w, (Wizard, 3), (Druid, 4), (Hierophant, 2));
        c.Feats.Add(Shared);
        Wear(c, 5);
        Assert.True(ForkStack.ArmourForbids(w, c, WildShape));
        Assert.False(ForkStack.ArmourForbids(w, c, Shared));                // the wizard's table has it too
        Assert.NotEqual(0, CreatureRules.MaxFeatUses(w, c, Shared));
        Assert.False(ForkStack.ArmourForbids(w, c, PrcDruidShifting.FeatTrueForm));
        var druid = Make(w, (Druid, 5));
        Wear(druid, 5);
        Assert.True(ForkStack.ArmourForbids(w, druid, Shared));             // a plain druid's: the druid's own
    }

    /// <summary>Group report (F8-71): a plain druid in metal had every feat at 0 uses. PRC's general feats are in every
    /// class's table, the fighter's and the rogue's too: they aren't nature powers and stay.</summary>
    [Fact]
    public void APlainDruidKeepsTheFeatsEveryClassHas()
    {
        var w = Make(rows: $"0   {Druid} DRUIDARMOR {Druid} ****\n");
        var druid = Make(w, (Druid, 5));
        druid.Feats.Add(Everyone);
        Wear(druid, 5);
        Assert.True(ForkStack.ArmourForbids(w, druid, WildShape));
        Assert.False(ForkStack.ArmourForbids(w, druid, Everyone));
        Assert.NotEqual(0, CreatureRules.MaxFeatUses(w, druid, Everyone));
    }

    [Fact]
    public void AnArmourMarkTheClockCanNeverReachIsDropped()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        c.Locals.Ints[ForkStack.ArmourUntilLocal] = (int)w.Clock.TotalHours + 1000;   // the clock went back since
        Assert.False(ForkStack.ArmourForbidden(w, c));
        Assert.False(c.Locals.Ints.ContainsKey(ForkStack.ArmourUntilLocal));
        c.Locals.Ints[ForkStack.ArmourUntilLocal] = (int)w.Clock.TotalHours + 10;
        Assert.True(ForkStack.ArmourForbidden(w, c));
    }

    [Fact]
    public void AnElementalCompanionKeepsItsType()
    {
        const int Elemental = 16;
        var w = Make();
        var (master, beast) = Pair(w, 1);
        beast.Race = Elemental;
        ForkStack.Empower(w, master, beast);
        Assert.Equal(Elemental, beast.Race);
        Assert.Contains(212, beast.Feats);                                  // the familiar's powers still come
    }

    [Fact]
    public void TheFamiliarIsGivenUpUnderTabletopRulesOnly()
    {
        var w = Make();
        Assert.True(ForkStack.NoFamiliar(w, Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 1))));
        Assert.False(ForkStack.NoFamiliar(w, Make(w, (Druid, 3), (Wizard, 3))));
        var classic = Make(classic: true);
        Assert.False(ForkStack.NoFamiliar(classic, Make(classic, (Druid, 3), (Wizard, 3), (Hierophant, 1))));
    }

    [Fact]
    public void SharedSpellsEndFiveFeetApartUnderTabletopRulesOnly()
    {
        var w = Make();
        var master = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 1));
        var beast = Make(w);
        beast.Master = master.Id;
        beast.AssociateType = NwRules.AssociateCompanion;
        Assert.Equal(ForkCompanion.Touch, ForkStack.SharedReach(w, beast));
        Assert.Null(ForkStack.SharedReach(w, master));

        var classic = Make(classic: true);
        var m2 = Make(classic, (Druid, 3), (Wizard, 3), (Hierophant, 1));
        var b2 = Make(classic);
        b2.Master = m2.Id;
        b2.AssociateType = NwRules.AssociateCompanion;
        Assert.Equal(float.MaxValue, ForkStack.SharedReach(classic, b2));
    }

    [Fact]
    public void DivineSpellLevelIsCountedApartFromArcane()
    {
        var w = Make();
        var c = Make(w, (Druid, 3), (Wizard, 5));
        Assert.Equal(3, ProgressionRules.HighestSpellLevel(w, c, arcaneOnly: true));
        Assert.Equal(2, ProgressionRules.HighestSpellLevel(w, c, arcaneOnly: false, divineOnly: true));
        Assert.Equal(-1, ProgressionRules.HighestSpellLevel(w, Make(w, (Wizard, 5)), arcaneOnly: false, divineOnly: true));
    }

    /// <summary>A hierophant and their animal companion, standing this far apart.</summary>
    static (Creature Master, Creature Beast) Pair(World w, float apart)
    {
        var area = new Area { ResRef = "stack", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        var master = Make(w, (Druid, 3), (Wizard, 3), (Hierophant, 4));
        var beast = Make(w);
        beast.Master = master.Id;
        beast.AssociateType = NwRules.AssociateCompanion;
        foreach (var c in new[] { master, beast }) c.MaxHitPoints = c.CurrentHitPoints = 20;
        w.AddToArea(master, area, new Vector3(10, 10, 0), 0);
        w.AddToArea(beast, area, new Vector3(10 + apart, 10, 0), 0);
        return (master, beast);
    }

    static SpellCastInfo Spell(Creature caster, int spell, Creature target) => new()
    {
        SpellId = spell, CasterLevel = 5, ClassType = Druid, SpellLevel = 1, Target = target.Id, TargetLocation = target.Location,
    };

    [Theory]
    [InlineData(1f, true)]
    [InlineData(5f, false)]
    public void ASpellOnOneselfIsSharedWithTheCompanionWithinReach(float apart, bool shared)
    {
        var w = Make();
        var (master, beast) = Pair(w, apart);
        ForkStack.Share(w, master, Spell(master, 0, beast), 0, -1);       // cast on the companion itself: nothing to share
        ForkStack.Share(w, master, Spell(master, 0, master), 0, WildShape); // an ability, not a spell
        Assert.Empty(beast.Locals.Objects);
        ForkStack.Share(w, master, Spell(master, 0, master), 0, -1);
        Assert.Equal(shared, beast.Locals.Objects.ContainsValue(master.Id));
        Assert.Equal(shared, ForkStack.Alert(w, master));                  // Alertness comes with the same five feet
    }

    [Fact]
    public void ADeadCompanionSharesNothing()
    {
        var w = Make();
        var (master, beast) = Pair(w, 1);
        beast.IsDead = true;
        Assert.Null(ForkStack.CompanionOf(w, master));
        Assert.False(ForkStack.Alert(w, master));
    }

    [Fact]
    public void AHarmlessSpellOfTheMastersFindsAnAnimal()
    {
        const int Animal = 8, MagicalBeast = 19;
        var w = Make();
        var (master, beast) = Pair(w, 1);
        beast.Race = Animal;
        ForkStack.Empower(w, master, beast);
        ForkStack.Empower(w, master, beast);                               // twice keeps the first kind
        Assert.Equal(MagicalBeast, ForkStack.ScriptRace(beast));
        using (ForkStack.HarmlessScope(w, master, 0))
        {
            Assert.Equal(Animal, ForkStack.ScriptRace(beast));
            using (ForkStack.HarmlessScope(w, master, 1)) Assert.Equal(MagicalBeast, ForkStack.ScriptRace(beast));   // a hostile spell inside
            Assert.Equal(Animal, ForkStack.ScriptRace(beast));
        }
        Assert.Equal(MagicalBeast, ForkStack.ScriptRace(beast));
        using (ForkStack.HarmlessScope(w, Make(w, (Druid, 5)), 0)) Assert.Equal(MagicalBeast, ForkStack.ScriptRace(beast)); // someone else's spell
        Assert.Equal(MagicalBeast, beast.Race);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALevelGainedReachesTheCompanionAndSendsTheFamiliarAway(bool classic)
    {
        var w = Make(classic);
        var (master, beast) = Pair(w, 1);
        beast.Abilities[NwRules.AbilityInt] = 2;
        var familiar = Make(w);
        familiar.Master = master.Id;
        familiar.AssociateType = NwRules.AssociateFamiliar;
        ForkStack.LevelGained(w, master);
        Assert.Equal(9, beast.Abilities[NwRules.AbilityInt]);
        Assert.Equal(!classic, familiar.IsDestroyed);
        Assert.False(beast.IsDestroyed);
    }

    [Fact]
    public void TheArmourStopsEveryDivineSpellOrOnlyTheRowsOwn()
    {
        var w = Make();
        var all = Make(w, (Druid, 3), (Ranger, 4), (Hierophant, 1));
        Assert.False(ForkStack.ArmourStopsSpells(w, all, Druid));
        Wear(all, 5);
        Assert.True(ForkStack.ArmourStopsSpells(w, all, Druid));
        Assert.True(ForkStack.ArmourStopsSpells(w, all, Ranger));
        Assert.False(ForkStack.ArmourForbids(w, all, NwRules.FeatAnimalCompanion));   // extraordinary: still answers

        var only = Make(rows: $"0   {Druid} DRUIDARMOR {Druid} ****\n");
        var druid = Make(only, (Druid, 3), (Ranger, 4));
        Wear(druid, 5);
        Assert.True(ForkStack.ArmourStopsSpells(only, druid, Druid));
        Assert.False(ForkStack.ArmourStopsSpells(only, druid, Ranger));
        Assert.True(ForkStack.ArmourForbids(only, druid, WildShape));
    }

    /// <summary>PHB p.53 deliver touch spells: asked for, touching the companion, a touch spell at another creature.</summary>
    [Fact]
    public void TheCompanionTakesATouchSpellOnlyWhenAskedAndTouching()
    {
        var w = Make();
        var (master, beast) = Pair(w, 1f);
        var ally = Make(w);
        ally.MaxHitPoints = ally.CurrentHitPoints = 20;
        w.AddToArea(ally, master.Area!, new Vector3(20, 10, 0), 0);
        ForkStack.BeforeCast(w, master, 0, ally);
        Assert.Null(ForkSpellEmitter.Get(w, master));                      // not asked for
        master.Locals.Ints[ForkStack.DeliverLocal] = 1;
        ForkStack.BeforeCast(w, master, 2, ally);
        Assert.Null(ForkSpellEmitter.Get(w, master));                      // not a touch spell
        ForkStack.BeforeCast(w, master, 0, beast);
        Assert.Null(ForkSpellEmitter.Get(w, master));                      // on the companion itself
        ForkStack.BeforeCast(w, master, 0, ally);
        Assert.Equal(beast.Id, ForkSpellEmitter.Get(w, master)?.Emitter);
        Assert.Equal(ForkStack.DeliverTag, ForkSpellEmitter.Get(w, master)?.Tag);
        beast.Position = new Vector3(15, 10, 0);
        ForkStack.BeforeCast(w, master, 0, ally);
        Assert.Null(ForkSpellEmitter.Get(w, master));                      // no longer touching
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void TheCompanionGoesToDeliverAndAnotherSpellLosesTheCharge(int spell, bool attacks)
    {
        var w = Make();
        var (master, beast) = Pair(w, 1f);
        var other = Make(w);
        other.MaxHitPoints = other.CurrentHitPoints = 20;
        w.AddToArea(other, master.Area!, new Vector3(20, 10, 0), 0);
        ForkSpellEmitter.Hold(w, beast, master, Spell(master, spell, other), null, ForkStack.DeliverTag);
        ForkStack.Delivering(w, beast, other, spell);
        Assert.Equal(attacks, beast.Actions.OfType<AttackAction>().Any(a => a.Target == other.Id));
        Assert.Equal(!attacks, beast.Actions.OfType<MoveAction>().Any(a => a.TargetObject == other.Id));
        ForkStack.BeforeCast(w, master, 2, other);                         // the master casts something else
        Assert.Null(ForkSpellEmitter.Held(w, beast));
        ForkSpellEmitter.Hold(w, beast, master, Spell(master, spell, other), null, ForkStack.DeliverTag);
        ForkStack.BeforeCast(w, master, 0, master);                        // or a spell on themself
        Assert.Null(ForkSpellEmitter.Held(w, beast));
    }

    /// <summary>The whole way through a cast: the slot is spent and the spell lost in metal, not in hide, and not under the classic rules.</summary>
    [DataTheory]
    [InlineData(5, false, true)]
    [InlineData(3, false, false)]
    [InlineData(5, true, false)]
    public void ADivineSpellIsLostInMetalArmour(int torso, bool classic, bool lost)
    {
        const int Barkskin = 3;
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Druid");
        var w = f.Server.World;
        w.EnableScripts();
        var src = new MemorySource("stack rows");
        src.Set(ResKey.Of(ForkStack.Table, ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n    Class What Base Match\n0   {Druid} DRUIDARMOR {Druid} ****\n"));
        SparseRows.Densify(src);
        w.Resources.Add(src);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Druid, Level = 10 });
        pc.Abilities[NwRules.AbilityWis] = 20;
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].Memorized[2].Add((Barkskin, 0, true));
        int ac = w.Resources.TwoDA("parts_chest").GetInt(torso, "ACBONUS", 0);
        Wear(pc, torso, ac >= 4 ? 0 : -1);
        if (torso == 5) pc.Equipment[EquipSlot.Chest].Locals.Ints[ForkWeatherSystem.MetalLocal] = 1;
        pc.Actions.Add(new CastSpellAction { Spell = Barkskin, Target = pc.Id });
        for (int i = 0; i < 8 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.False(pc.Classes[0].Memorized[2][0].Ready);
        Assert.Equal(!lost, pc.Effects.Any(e => e.SpellId == Barkskin));
    }
}
