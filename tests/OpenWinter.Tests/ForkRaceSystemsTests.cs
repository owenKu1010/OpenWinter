using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Race skill bonuses by land and material, trees, a race laid over a character's own, monster classes.</summary>
public class ForkRaceSystemsTests
{
    const int Human = 6, Dwarf = 0, Fighter = 4, Wizard = 10, Outsider = 24, Search = 14, Appraise = 20, TreeLook = 901, Con = 2, Cha = 5;

    static MemorySource Tables(params (string Name, string Text)[] tables)
    {
        var source = new MemorySource("race systems");
        foreach (var (name, text) in tables)
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + text));
        return source;
    }

    static World Make(bool classic, params (string Name, string Text)[] tables)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        rm.AddFirst(Tables(tables));
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static readonly (string, string) SkillTable = ("fork_race_skill", "Race Skill Bonus Terrain Material\r\n"
        + $"0 {Human} {Search} 2 Frozen ****\r\n1 {Human} {Appraise} 2 **** Stone;Ice\r\n2 {Human} {Appraise} 4 Frozen Metal\r\n3 {Human} {Search} 8 Nowhere ****\r\n");

    [DataFact]
    public void ARaceIsBetterAtASkillOnOneKindOfLand()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.Resources.AddFirst(Tables(SkillTable));
        var (session, _) = f.Join("Traveller");
        var pc = session.Creature!;
        pc.Race = Human;
        pc.Area!.Locals.Strings[ForkTerrain.TerrainLocal] = "none";
        int plain = CreatureRules.SkillRank(w, pc, Search);
        Assert.Equal(0, ForkRaceSkill.Bonus(w, pc, Search));
        pc.Area.Locals.Strings[ForkTerrain.TerrainLocal] = "Frozen";
        Assert.Equal(2, ForkRaceSkill.Bonus(w, pc, Search));
        Assert.Equal(plain + 2, CreatureRules.SkillRank(w, pc, Search));
        pc.Race = Dwarf;
        Assert.Equal(0, ForkRaceSkill.Bonus(w, pc, Search));
        pc.Race = Human;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkRaceSkill.Bonus(w, pc, Search));
    }

    [DataTheory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void ARaceIsBetterAtASkillAboutThingsOfOneMaterial(bool classic, int bonus)
    {
        var w = Make(classic, SkillTable);
        var c = new Creature { Race = Human };
        var stone = new Item();
        stone.Locals.Strings[ForkRaceSkill.MaterialLocal] = "stone";
        var wood = new Item();
        wood.Locals.Strings[ForkRaceSkill.MaterialLocal] = "Wood";
        Assert.Equal("stone", ForkRaceSkill.ItemMaterial(w, stone));
        Assert.Equal("", ForkRaceSkill.ItemMaterial(w, new Item()));
        Assert.Equal(bonus, ForkRaceSkill.Bonus(w, c, Appraise, stone));
        Assert.Equal(0, ForkRaceSkill.Bonus(w, c, Appraise, wood));
        Assert.Equal(0, ForkRaceSkill.Bonus(w, c, Appraise));                 // not a check about a thing
        Assert.Equal(0, ForkRaceSkill.Bonus(w, c, Search, stone));
        var metal = new Item();
        metal.Locals.Strings[ForkRaceSkill.MaterialLocal] = "Metal";
        Assert.Equal(0, ForkRaceSkill.Bonus(w, c, Appraise, metal));          // that row is for frozen land, and it stands nowhere
    }

    [DataFact]
    public void TreesArePlaceablesTheTableLists()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.Resources.AddFirst(Tables(("fork_trees", $"Appearance\r\n0 {TreeLook}\r\n1 ****\r\n")));
        var (session, _) = f.Join("Traveller");
        var pc = session.Creature!;
        var area = pc.Area!;
        var at = pc.Position;
        Placeable Put(int look, float dx)
        {
            var p = new Placeable { Appearance = look };
            w.AddToArea(p, area, at + new Vector3(dx, 0, 0), 0);
            return p;
        }
        var far = Put(TreeLook, 6f);
        var near = Put(TreeLook, 1f);
        var chest = Put(4, 0.5f);
        var here = new Location(area.Id, at, 0);
        Assert.True(ForkTrees.IsTree(w, near));
        Assert.False(ForkTrees.IsTree(w, chest));
        Assert.Equal(new[] { near, far }, ForkTrees.Within(w, here, 18f));
        Assert.Equal(new[] { near }, ForkTrees.Within(w, here, 1.5f));
        Assert.Empty(ForkTrees.Within(w, here, 0.5f));
    }

    [DataFact]
    public void ARaceIsLaidOverACharactersOwn()
    {
        var w = Make(classic: false);
        var mine = ProgressionRules.RaceFeats(w, Human);
        var theirs = ProgressionRules.RaceFeats(w, Dwarf);
        Assert.NotEmpty(mine);
        Assert.NotEmpty(theirs);
        var c = new Creature { Race = Human };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 3 });
        c.Feats.AddRange(mine);
        c.Abilities[Con] = 12;
        c.Abilities[Cha] = 12;
        c.Template.SetWord("SkillPoints", 2);
        Assert.Equal(ForkRaceOverlay.NoSuchRow, ForkRaceOverlay.Lay(w, c, 9999));
        Assert.Equal(ForkRaceOverlay.NotApplicable, ForkRaceOverlay.Lay(w, c, Human));
        Assert.False(c.IsRace(Dwarf));

        Assert.Equal(ForkRaceOverlay.Done, ForkRaceOverlay.Lay(w, c, Dwarf));
        Assert.Equal(Dwarf, ForkRaceOverlay.Of(c));
        Assert.Equal(Human, (int)c.Race);                                      // what it looks like stays
        Assert.True(c.IsRace(Dwarf) && c.IsRace(Human));
        Assert.All(theirs, feat => Assert.Contains(feat, c.Feats));
        Assert.All(mine.Except(theirs), feat => Assert.DoesNotContain(feat, c.Feats));
        Assert.Equal(14, CreatureRules.BaseAbility(w, c, Con));                // the dwarf's on top of the human's none
        Assert.Equal(10, CreatureRules.BaseAbility(w, c, Cha));
        // a human's extra point a level: 4 at first level and 2 since; 2 unspent pay, 4 are owed
        Assert.Equal(0, (int)c.Template.GetInt("SkillPoints"));
        Assert.Equal(4, c.Locals.Ints[ForkRaceOverlay.SkillDebtLocal]);
        Assert.Equal(1, c.Locals.Ints[ForkRaceOverlay.FeatDebtLocal]);
        Assert.Equal(3, ForkRaceOverlay.Carried(c).Count);
        Assert.Equal(ForkRaceOverlay.NotApplicable, ForkRaceOverlay.Lay(w, c, 1));   // once and for good

        var classic = Make(classic: true);
        var other = new Creature { Race = Human };
        Assert.Equal(ForkRaceOverlay.NotApplicable, ForkRaceOverlay.Lay(classic, other, Dwarf));
        Assert.Empty(ForkRaceOverlay.Carried(other));
    }

    [DataFact]
    public void ARaceLaidOverKeepsMovementTypeAndLanguagesAndTakesTheRest()
    {
        // Races of the Dragon p.10: size, movement, languages known, type stay; the other racial traits are the new row's
        var w = Make(classic: false, ("racialtypes",
            "Label FeatsTable ExtraSkillPointsPerLevel ExtraFeatsAtFirstLevel ForkPnpType ForkSubtype ForkPnpClimb ForkWaterDays ForkLangAuto ForkPnpBreath\r\n"
            + "0 SeaKin **** 0 0 MonstrousHumanoid Aquatic 20 7 1 4\r\n"
            + "1 Dragonborn **** 0 0 Humanoid Dragonblood **** **** 5 ****\r\n"));
        var c = new Creature { Race = 0 };
        c.Locals.Ints[OpenWinter.Game.Progression.ForkLanguages.Local] = 1 << 1;
        Assert.Equal(7, WaterDependency.DaysOf(w, c));
        Assert.Equal(ForkRaceOverlay.Done, ForkRaceOverlay.Lay(w, c, 1));
        Assert.Equal(0, WaterDependency.DaysOf(w, c));                         // the sea-kin's water dependency goes
        Assert.Equal(20, CreatureRules.ClimbSpeed(w, c));                      // its climb speed stays
        Assert.Equal("MonstrousHumanoid", CreatureRules.CreatureType(w, c));        // and its type
        Assert.True(ForkRaceGaps.HasSubtype(w, c, "Aquatic") && ForkRaceGaps.HasSubtype(w, c, "Dragonblood"));
        Assert.Equal(1 << 1 | 1 << 5, c.Locals.Ints[OpenWinter.Game.Progression.ForkLanguages.Local]);   // keeps its tongue, learns the row's
    }

    [DataFact]
    public void TabletopRulesReadTheBooksLevelAdjustment()
    {
        // Fiend Folio p.138: a shyft is +3; PRC8's ecl.2da keeps +1 for classic play
        var w = Make(classic: false, ("racialtypes", "Label ForkPnpLA\r\n0 Shyft 3\r\n1 Plain ****\r\n"), ("ecl", "LA\r\n0 1\r\n1 2\r\n"));
        Assert.Equal((3, 2), (ForkLevelAdjustment.OfRace(w, 0), ForkLevelAdjustment.OfRace(w, 1)));
        Assert.Equal("3", ForkLevelAdjustment.TwoDAOverride(w, "ECL", "LA", 0));       // what Get2DAString answers
        Assert.Null(ForkLevelAdjustment.TwoDAOverride(w, "ecl", "LA", 1));
        Assert.Null(ForkLevelAdjustment.TwoDAOverride(w, "ecl", "Label", 0));
        Assert.Equal(3, ForkLevelAdjustment.Of(w, new Creature { Race = 0 }));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(1, ForkLevelAdjustment.OfRace(w, 0));
        Assert.Null(ForkLevelAdjustment.TwoDAOverride(w, "ecl", "LA", 0));
    }

    [DataFact]
    public void TabletopRulesReadTheBooksClassPrerequisitesAndAlignment()
    {
        // Request 218: PRC8's table and alignment stay for classic play; the book's are read under tabletop rules
        var w = Make(classic: false,
            ("classes", "Label Name PreReqTable ForkPnpPreReq AlignRestrict AlignRstrctType ForkPnpAlignRestrict ForkPnpAlignRstrctType EpicLevel\r\n" +
                        "0 Fighter 1 **** **** 0x00 0x0 **** **** -1\r\n" +
                        "1 Champion 1 cls_pres_cham cls_pnp_cham 0x10 0x2 0x15 0x3 ****\r\n" +
                        "2 Seer 1 **** cls_pnp_seer 0x00 0x0 **** **** ****\r\n"),
            ("cls_pres_cham", "LABEL ReqType ReqParam1 ReqParam2\r\n0 Base BAB 5 ****\r\n"),
            ("cls_pnp_cham", "LABEL ReqType ReqParam1 ReqParam2\r\n0 Base BAB 7 ****\r\n"),
            ("cls_pnp_seer", "LABEL ReqType ReqParam1 ReqParam2\r\n0 Base BAB 1 ****\r\n"));
        Assert.Equal("cls_pnp_cham", ForkPnpClassTables.PreReqTable(w, 1));
        Assert.Equal("", ForkPnpClassTables.PreReqTable(w, 0));
        Assert.True(ProgressionRules.IsPrestige(w, 2));                                  // a table under tabletop rules only
        Assert.Equal((0x15, 3), ForkPnpClassTables.Alignment(w, 1));
        // the book bars evil, chaotic and neutral-on-an-axis (0x15 on both axes): lawful good only
        Assert.True(ProgressionRules.AlignmentAllowed(w, 1, 100, 100));
        Assert.False(ProgressionRules.AlignmentAllowed(w, 1, 100, 50));
        Assert.False(ProgressionRules.AlignmentAllowed(w, 1, 0, 100));
        Assert.Equal("cls_pnp_cham", ForkPnpClassTables.TwoDAOverride(w, "CLASSES", "PreReqTable", 1));   // what Get2DAString answers
        Assert.Equal("0x15", ForkPnpClassTables.TwoDAOverride(w, "classes", "AlignRestrict", 1));
        Assert.Equal("0x03", ForkPnpClassTables.TwoDAOverride(w, "classes", "alignrstrcttype", 1));
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "AlignRestrict", 2));
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "PreReqTable", 0));
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "Label", 1));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal("cls_pres_cham", ForkPnpClassTables.PreReqTable(w, 1));
        Assert.False(ProgressionRules.IsPrestige(w, 2));
        Assert.Equal((0x10, 2), ForkPnpClassTables.Alignment(w, 1));
        Assert.True(ProgressionRules.AlignmentAllowed(w, 1, 0, 50));                       // PRC8 bars evil only
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "PreReqTable", 1));
    }

    [DataFact]
    public void TabletopRulesReadTheBooksBonusFeatTable()
    {
        // Request 270: PRC8's bonus feat table stays for classic play
        var w = Make(classic: false,
            ("classes", "Label Name BonusFeatsTable ForkPnpBonusFeats EpicLevel\r\n" +
                        "0 Arms 1 cls_bfeat_old cls_bfeat_pnp -1\r\n" +
                        "1 Same 1 cls_bfeat_old **** -1\r\n" +
                        "2 Added 1 **** cls_bfeat_pnp -1\r\n"),
            ("cls_bfeat_old", "Bonus\r\n0 1\r\n1 0\r\n2 0\r\n"),
            ("cls_bfeat_pnp", "Bonus\r\n0 0\r\n1 0\r\n2 2\r\n"));
        Assert.Equal(0, ProgressionRules.BonusFeatSlots(w, 0, 1));
        Assert.Equal(2, ProgressionRules.BonusFeatSlots(w, 0, 3));
        Assert.Equal(1, ProgressionRules.BonusFeatSlots(w, 1, 1));
        Assert.Equal(2, ProgressionRules.BonusFeatSlots(w, 2, 3));
        Assert.Equal("cls_bfeat_pnp", ForkPnpClassTables.TwoDAOverride(w, "classes", "BonusFeatsTable", 0));   // what Get2DAString answers
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "BonusFeatsTable", 1));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(1, ProgressionRules.BonusFeatSlots(w, 0, 1));
        Assert.Equal(0, ProgressionRules.BonusFeatSlots(w, 0, 3));
        Assert.Equal(0, ProgressionRules.BonusFeatSlots(w, 2, 3));
        Assert.Null(ForkPnpClassTables.TwoDAOverride(w, "classes", "BonusFeatsTable", 0));
    }

    [DataFact]
    public void TheClassicRulesCanReadAnotherBonusFeatTable()
    {
        // Request 461, 2: the book's table is BonusFeatsTable, the old numbers ForkClassicBonusFeats
        var w = Make(classic: false,
            ("classes", "Label Name BonusFeatsTable ForkClassicBonusFeats EpicLevel\r\n" +
                        "0 Arms 1 cls_bfeat_book cls_bfeat_old -1\r\n"),
            ("cls_bfeat_book", "Bonus\r\n0 0\r\n1 0\r\n2 0\r\n"),
            ("cls_bfeat_old", "Bonus\r\n0 1\r\n1 0\r\n2 4\r\n"));
        Assert.Equal(0, ProgressionRules.BonusFeatSlots(w, 0, 3));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(4, ProgressionRules.BonusFeatSlots(w, 0, 3));
        Assert.Equal("cls_bfeat_old", ForkPnpClassTables.TwoDAOverride(w, "classes", "BonusFeatsTable", 0));
    }

    [DataFact]
    public void TheMonsterTableFillsUnsetLocals()
    {
        // Request 200: blueprint row first, then appearance; a creature's own locals stay; Large+ takes the book's reach
        var w = Make(classic: false,
            ("fork_monster", "Label ResRef Appearance Speed Fly FlyMan Reach Long Darkvision Type Subtype Vars\r\n" +
                             "0 RedDragon c_dragred **** 40 150 2 **** 1 120 Dragon Fire OW_X=3;OW_Y=fire\r\n" +
                             "1 Giant **** 77 40 **** **** **** **** 60 Giant **** ****\r\n" +
                             "2 Imp **** 105 20 50 5 5 **** **** **** **** ****\r\n"));
        var dragon = w.Creatures.FromTemplate(new GffStruct());
        dragon.ResRef = "C_DRAGRED";
        dragon.AppearanceType = 77;                                   // the blueprint's row wins over the appearance's
        dragon.Size = 6;
        dragon.Locals.Ints["OW_DARKVISION"] = 60;                     // its own is kept
        ForkMonster.FromTable(w, dragon);
        Assert.Equal(150, dragon.Locals.Ints[ForkFlight.SpeedLocal]);
        Assert.Equal(2, dragon.Locals.Ints[ForkFlight.ManeuverLocal]);
        Assert.Equal(40, dragon.Locals.Ints["OW_SPEED"]);
        Assert.Equal(60, dragon.Locals.Ints["OW_DARKVISION"]);
        Assert.Equal(15, dragon.Locals.Ints["OW_REACH"]);             // Gargantuan, long
        Assert.Equal("Dragon", dragon.Locals.Strings["OW_TYPE"]);
        Assert.Equal("Fire", dragon.Locals.Strings[ForkRaceGaps.SubtypeLocal]);
        Assert.Equal(3, dragon.Locals.Ints["OW_X"]);
        Assert.Equal("fire", dragon.Locals.Strings["OW_Y"]);

        var giant = w.Creatures.FromTemplate(new GffStruct());
        giant.AppearanceType = 77;
        giant.Size = 4;
        ForkMonster.FromTable(w, giant);
        Assert.Equal(10, giant.Locals.Ints["OW_REACH"]);              // Large, tall
        Assert.False(giant.Locals.Ints.ContainsKey(ForkFlight.SpeedLocal));
        Assert.False(giant.Locals.Strings.ContainsKey(ForkRaceGaps.SubtypeLocal));

        var imp = w.Creatures.FromTemplate(new GffStruct());
        imp.AppearanceType = 105;
        imp.Size = 1;
        ForkMonster.FromTable(w, imp);
        Assert.Equal(5, imp.Locals.Ints["OW_REACH"]);                 // the table's reach, not the size's
        Assert.Equal(-1, ForkMonster.Row(w, w.Creatures.FromTemplate(new GffStruct())));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var classic = w.Creatures.FromTemplate(new GffStruct());
        classic.AppearanceType = 77;
        ForkMonster.FromTable(w, classic);
        Assert.Empty(classic.Locals.Ints);
    }

    [DataFact]
    public void AMonsterFliesByItsLocals()
    {
        // MM: a dragon flies 150 ft. (poor); fork_monster.2da (request 200) writes these locals when it enters the world
        var w = Make(classic: false);
        var c = w.Creatures.FromTemplate(new GffStruct());
        Assert.False(ForkFlight.HasWings(w, c));
        c.Locals.Ints[ForkFlight.SpeedLocal] = 150;
        c.Locals.Ints[ForkFlight.ManeuverLocal] = ForkFlight.Poor;
        Assert.Equal((150, ForkFlight.Poor, false), (ForkFlight.SpeedFeet(w, c), ForkFlight.Maneuver(w, c), ForkFlight.CanHover(w, c)));
        c.Locals.Ints[ForkFlight.HoverLocal] = 1;                                    // the Hover feat
        Assert.True(ForkFlight.CanHover(w, c));
        c.Locals.Ints[ForkFlight.SpeedLocal] = 0;                                    // a script grounds it
        Assert.False(ForkFlight.HasWings(w, c));
    }

    static readonly (string, string) MonsterTable = ("fork_monclass",
        "Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave DRBypass\r\n"
        + $"0 {Fighter} 1 1 {Human} {Outsider} 2 0 0 0 0 0 0 0 0 **** 0 0 0 0 ****\r\n"
        + $"1 {Fighter} 2 0 **** **** **** 2 0 0 0 0 0 1 0 **** 0 0 0 4 sword\r\n"
        + $"2 {Fighter} 3 1 **** **** **** 4 0 0 0 0 0 3 5 2 12 10 100 100 Silver|good\r\n");

    static (World, Creature) Monster(bool classic)
    {
        var w = Make(classic, MonsterTable);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Experience = CreatureRules.XPForLevel(w, 20);
        return (w, c);
    }

    [DataFact]
    public void AMonsterClassLevelGivesItsRegenerationAsATaggedEffect()
    {
        var table = ("fork_monclass",
            "Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave DRBypass Regen\r\n"
            + $"0 {Fighter} 1 1 {Human} {Outsider} 2 0 0 0 0 0 0 0 0 **** 0 0 0 0 **** 0\r\n"
            + $"1 {Fighter} 2 0 **** **** **** 2 0 0 0 0 0 1 0 **** 0 0 0 4 sword 0\r\n"
            + $"2 {Fighter} 3 1 **** **** **** 4 0 0 0 0 0 3 5 2 12 10 100 100 Silver|good 2\r\n");
        var w = Make(false, table);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Classes.Single().Level = 3;
        Assert.Equal(2, ForkMonsterClass.Regeneration(w, c));
        ForkFeatGifts.Sync(w, c);
        Assert.Contains(c.Effects, e => e.Tag == ForkFeatGifts.RegenTag && e.Ints[0] == 2);
        c.Classes.Single().Level = 2;
        ForkFeatGifts.Sync(w, c);
        Assert.DoesNotContain(c.Effects, e => e.Tag == ForkFeatGifts.RegenTag);
    }

    [DataFact]
    public void AMonsterClassLevelGivesItsFeatsAndCastsAtPartOfItsLevel()
    {
        var table = ("fork_monclass",
            "Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave DRBypass Feats CastLevel\r\n"
            + $"0 {Fighter} 1 1 {Human} {Outsider} 2 0 0 0 0 0 0 0 0 **** 0 0 0 0 **** 5 ****\r\n"
            + $"1 {Fighter} 2 1 **** **** **** 2 0 0 0 0 0 1 0 **** 0 0 0 4 sword 5;6 1\r\n"
            + $"2 {Fighter} 3 1 **** **** **** 4 0 0 0 0 0 3 5 2 12 10 100 100 Silver|good 5;6;7 1\r\n"
            + $"3 {Fighter} 4 1 **** **** **** 4 0 0 0 0 0 3 5 2 12 10 100 100 Silver|good 5;6;7 2\r\n");
        var w = Make(false, table);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Feats.Remove(6); c.Feats.Remove(7);
        c.Classes.Single().Level = 3;
        ForkFeatGifts.Sync(w, c);
        Assert.True(c.Feats.Contains(6) && c.Feats.Contains(7));
        c.Classes.Single().Level = 2;
        ForkFeatGifts.Sync(w, c);
        Assert.True(c.Feats.Contains(6));
        Assert.False(c.Feats.Contains(7));                                   // gone with the level
        Assert.Equal(1, ForkMonsterClass.CasterLevel(w, c, Fighter));
        c.Classes.Single().Level = 4;
        Assert.Equal(2, ForkMonsterClass.CasterLevel(w, c, Fighter));        // half of 4
        Assert.Equal(2, ForkExtraCasterLevels.OwnLevels(w, c, Fighter));
    }

    [DataFact]
    public void AMonsterClassLevelWithoutAHitDieGivesOnlyWhatTheTableSays()
    {
        var (w, c) = Monster(classic: false);
        Assert.True(ForkMonsterClass.IsMonsterClass(w, Fighter));
        Assert.Equal(3, ForkMonsterClass.Levels(w, Fighter));
        Assert.Equal(0, ProgressionRules.HitDie(w, Fighter, 2));
        Assert.Equal(ProgressionRules.HitDie(w, Fighter), ProgressionRules.HitDie(w, Fighter, 3));
        Assert.Equal(0, LevelApplier.HitPointsForLevel(w, 2, 0, alwaysMax: false, new Random(1)));

        int strength = CreatureRules.BaseAbility(w, c, 0), armor = CreatureRules.ArmorClass(w, c).Total;
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: true);
        Assert.Equal((0, 0, 0, false), (plan.HitDie, plan.SkillPointsGained, plan.GeneralFeatSlots, plan.AbilityIncrease));
        Assert.Contains(ProgressionRules.ClassErrors(w, c, Wizard, player: true), e => e.Message.Contains("finished first"));
        Assert.Equal(Fighter, ForkMonsterClass.Unfinished(w, c));

        c.Classes.Single().Level = 2;
        Assert.Equal((Fighter, 2), ForkMonsterClass.Of(w, c));
        Assert.Equal(1, ForkMonsterClass.HitDice(w, c));
        Assert.Equal(strength + 2, CreatureRules.BaseAbility(w, c, 0));
        Assert.Equal(1, ForkMonsterClass.NaturalArmor(w, c));
        Assert.Equal(4, ForkMonsterClass.SaveBonus(w, c, NwRules.SaveTypePoison));
        Assert.False(ForkMonsterClass.PoisonImmune(w, c));
        Assert.Equal(armor + 1, CreatureRules.ArmorClass(w, c).Total);

        c.Classes.Single().Level = 3;
        Assert.Equal(2, ForkMonsterClass.HitDice(w, c));
        Assert.Equal(-1, ForkMonsterClass.Unfinished(w, c));
        Assert.DoesNotContain(ProgressionRules.ClassErrors(w, c, Wizard, player: true), e => e.Message.Contains("finished first"));
        Assert.Equal(12, ForkMonsterClass.SpellResistance(w, c));
        Assert.True(CreatureRules.SpellResistance(w, c) >= 12);
        Assert.Equal(5, ForkMonsterClass.DamageReduction(w, c, 1));
        Assert.Equal(0, ForkMonsterClass.DamageReduction(w, c, 2));           // a +2 weapon overcomes it
        Assert.Equal("silver|good", ForkMonsterClass.DamageReductionBypass(w, c));
        Assert.Equal(5, ForkMonsterClass.DamageReduction(w, c, ForkReduction.Blow(w, 5, BlowTraits.None, 0)));   // request 556: the bypass text decides, not the power
        Assert.Equal(0, ForkMonsterClass.DamageReduction(w, c, ForkReduction.Blow(w, 0, BlowTraits.Silver, 0)));
        Assert.Equal(0, ForkMonsterClass.DamageReduction(w, c, ForkReduction.Blow(w, 0, BlowTraits.Good, 0)));
        c.Classes.Single().Level = 2;
        Assert.Null(ForkMonsterClass.DamageReductionBypass(w, c));            // "sword" is no trait
        c.Classes.Single().Level = 3;
        Assert.True(ForkMonsterClass.ValidBypass("-") && ForkMonsterClass.ValidBypass("good+silver|coldiron"));
        Assert.Equal(10, ForkMonsterClass.Resistance(w, c, OpenWinter.Game.Combat.CombatK.DamageCold));
        Assert.True(ForkMonsterClass.Resistance(w, c, OpenWinter.Game.Combat.CombatK.DamageFire) > 1000);
        Assert.Equal(0, ForkMonsterClass.Resistance(w, c, OpenWinter.Game.Combat.CombatK.DamageAcid));
        Assert.True(ForkMonsterClass.PoisonImmune(w, c));
        Assert.Equal(0, ForkMonsterClass.SaveBonus(w, c, NwRules.SaveTypePoison));
    }

    [DataFact]
    public void AMonsterClassIsForItsRaceAndAnOldCharacterHasFinishedIt()
    {
        var (w, c) = Monster(classic: false);
        var elf = new Creature { Race = 1 };
        Assert.Equal("That class is for another race.", ForkMonsterClass.Refusal(w, elf, Fighter));
        Assert.Null(ForkMonsterClass.Refusal(w, elf, Wizard));
        var fresh = new Creature { Race = Human };
        Assert.Equal("Your race begins in its own class.", ForkMonsterClass.Refusal(w, fresh, Wizard));
        Assert.Null(ForkMonsterClass.Refusal(w, fresh, Fighter));

        var old = new Creature { Race = Human };                               // given its race's Hit Dice at once
        old.Classes.Add(new CreatureClass { Class = Outsider, Level = 2 });
        old.Classes.Add(new CreatureClass { Class = Wizard, Level = 1 });
        Assert.Equal((Fighter, 3), ForkMonsterClass.Of(w, old));
        Assert.Equal(3, ForkMonsterClass.NaturalArmor(w, old));
        Assert.Equal(3, ForkMonsterClass.HitDice(w, old));
        Assert.Null(ForkMonsterClass.Refusal(w, old, Wizard));
        Assert.NotNull(ForkMonsterClass.Refusal(w, old, Fighter));
        old.Classes[0].Level = 1;                                              // part of them: what that many Hit Dice give
        Assert.Equal((Fighter, 2), ForkMonsterClass.Of(w, old));
        Assert.Equal(1, ForkMonsterClass.NaturalArmor(w, old));

        var (classic, mine) = Monster(classic: true);
        Assert.Null(ForkMonsterClass.Refusal(classic, elf, Fighter));
        Assert.Null(ForkMonsterClass.Refusal(classic, mine, Wizard));
        Assert.Equal((-1, 0), ForkMonsterClass.Of(classic, old));              // only tabletop rules read an old character so
        classic.Module.Locals.Ints[ForkRacialHitDice.Variable] = 1;              // ... or forced racial Hit Dice, whichever rules (F8)
        Assert.Equal((Fighter, 2), ForkMonsterClass.Of(classic, old));
        classic.Module.Locals.Ints[ForkRacialHitDice.Variable] = ForkRacialHitDice.TabletopOnly;
        Assert.Equal((-1, 0), ForkMonsterClass.Of(classic, old));
        classic.Module.Locals.Ints.Remove(ForkRacialHitDice.Variable);
        mine.Classes.Single().Level = 2;
        Assert.Equal(1, ForkMonsterClass.NaturalArmor(classic, mine));         // one that has the levels has what they give
    }

    [DataFact]
    public void ASizeChangeLastsAsLongAsItsEffects()
    {
        var w = Make(classic: false);
        var c = new Creature { Race = Human, Size = 3 };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 3 });
        w.Register(c);
        var effects = w.System<EffectSystem>();
        int armor = CreatureRules.ArmorClass(w, c).Size;
        Assert.Equal(ForkSizeChange.NotApplicable, ForkSizeChange.Change(w, c, 0, 60));          // no step is nothing to change
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, c, 1, 60));
        Assert.Equal((4, 1, 3), (c.Size, c.SizeShift, c.WieldSize));       // what it holds grew with it
        Assert.Equal(2, c.Effects.Count(e => e.Tag == ForkSizeChange.LargerTag));
        Assert.Equal(armor - 1, CreatureRules.ArmorClass(w, c).Size);
        Assert.Equal(10, CreatureRules.ReachFeet(w, c));
        float space = PersonalSpace.Radius(w, c);
        Assert.Equal(space, PersonalSpace.Radius(w, c));
        ForkSizeChange.End(w, c);
        Assert.Equal(space / ForkSizeChange.ScaleStep, PersonalSpace.Radius(w, c), 4);   // request 72: the room it takes follows its size
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, c, 1, 60));
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, c, 1, 60));   // the same again: no further
        Assert.Equal(4, c.Size);
        Assert.Equal(2, c.Effects.Count(e => e.Tag == ForkSizeChange.LargerTag));

        Assert.Equal(ForkSizeChange.Countered, ForkSizeChange.Change(w, c, -1, 60));
        Assert.Equal((3, 0), (c.Size, c.SizeShift));
        Assert.DoesNotContain(c.Effects, e => e.Tag == ForkSizeChange.LargerTag || e.Tag == ForkSizeChange.SmallerTag);
        Assert.Equal(5, CreatureRules.ReachFeet(w, c));

        var pixie = new Creature { Race = Human, Size = 2 };
        w.Register(pixie);
        Assert.Equal(ForkSizeChange.Done, ForkSizeChange.Change(w, c, -1, 60, pixie.Id, 6));
        Assert.Equal((2, -1, 3), (c.Size, c.SizeShift, c.WieldSize));
        Assert.All(c.Effects.Where(e => e.Tag == ForkSizeChange.SmallerTag), e => Assert.Equal((pixie.Id, 6), (e.Creator, e.CasterLevel)));  // dispel checks the caster's level
        effects.Remove(c, c.Effects.First(e => e.Tag == ForkSizeChange.SmallerTag));   // one is dispelled: the other goes too
        Assert.Equal((3, 0), (c.Size, c.SizeShift));
        Assert.DoesNotContain(c.Effects, e => e.Tag == ForkSizeChange.SmallerTag);

        c.Size = ForkSizeChange.Colossal;   // request 748: nothing grows past colossal
        Assert.Equal(ForkSizeChange.NotApplicable, ForkSizeChange.Change(w, c, 1, 60));
        Assert.Equal((2, 6), ForkSizeChange.Dice(1, 8, 1));
        Assert.Equal((1, 10), ForkSizeChange.Dice(2, 6, -1));
        Assert.Equal((1, 6), ForkSizeChange.Dice(1, 8, -1));
        Assert.Equal((5, 6), ForkSizeChange.Dice(5, 6, 1));                // off the table: as it is
    }
    [DataTheory]
    [InlineData(false, 3)]
    [InlineData(true, 0)]
    public void ASaveBonusAgainstSpellsGrowsWithLevel(bool classic, int bonus)
    {
        var w = Make(classic, ("fork_magic", "Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus Save PerLevels\r\n"
            + $"0 {Human} **** **** SAVE **** **** **** **** **** **** 1 **** 5\r\n"));
        var c = new Creature { Race = Human };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 11 });
        Assert.Equal(bonus, CreatureRules.ForkMagicBonus(w, c, CreatureRules.MagicSave, 16));
    }

    [DataTheory]
    [InlineData(false, 4, 8, 3)]
    [InlineData(true, 0, 0, 1)]
    public void AFeatSaveBonusHasATypeAConditionAndSpells(bool classic, int cold, int near, int spell)
    {
        const int Feat = 5400, Spell = 16;
        string school = Make(false).Resources.TwoDA("spells").Get(Spell, "School");
        var w = Make(classic, ("fork_feat_save", "Feat SaveType Bonus Pnp Type Cond Spells School\r\n"
            + $"0 {Feat} {NwRules.SaveTypeCold} 2 **** sacred **** **** ****\r\n1 {Feat} {NwRules.SaveTypeCold} 3 **** Sacred **** **** ****\r\n"
            + $"2 {Feat} {NwRules.SaveTypeCold} 1 **** **** **** **** ****\r\n3 {Feat} {NwRules.SaveTypeCold} 4 **** morale NEAR **** ****\r\n"
            + $"4 {Feat} **** 2 **** sacred **** 3;{Spell} ****\r\n5 {Feat} **** 1 0 **** **** **** {school}\r\n"));
        var c = new Creature { Race = Human };
        Assert.Equal(0, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeCold));
        c.Feats.Add(Feat);
        Assert.Equal(cold, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeCold));       // the higher sacred one, and the nameless one
        c.Locals.Ints["NEAR"] = 1;
        Assert.Equal(near, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeCold));
        Assert.Equal(spell, CreatureRules.FeatSaveBonusFor(w, c, 0, Spell));
        Assert.Equal(spell, CreatureRules.SpellSaveBonus(w, c, Spell));
        Assert.Equal(0, CreatureRules.FeatSaveBonusFor(w, c, 0, 9999));
        Assert.Equal(0, CreatureRules.FeatSaveBonus(w, c, NwRules.SaveTypeFire));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClassOrAFeatGivesDarkvision(bool classic)
    {
        const int Feat = 5400;
        var w = Make(classic, ("fork_darkvision", $"Feat Class MinLevel Feet Extra\r\n0 **** {Fighter} 4 30 0\r\n1 **** {Fighter} 7 60 0\r\n2 {Feat} **** **** 60 30\r\n"));
        var c = new Creature { Race = Human };
        var levels = new CreatureClass { Class = Fighter, Level = 3 };
        c.Classes.Add(levels);
        int none = CreatureRules.DarkvisionFeetOf(w, c);
        var sight = CreatureRules.NightSightOf(w, c);
        int Feet(int level) { levels.Level = level; return CreatureRules.DarkvisionFeetOf(w, c); }
        if (classic)
        {
            c.Feats.Add(Feat);
            Assert.Equal(none, Feet(7));
            Assert.Equal(sight, CreatureRules.NightSightOf(w, c));
            return;
        }
        Assert.Equal(0, none);
        Assert.Equal(30, Feet(4));
        Assert.Equal(NightSight.Dark, CreatureRules.NightSightOf(w, c));
        Assert.Equal(60, Feet(7));
        c.Feats.Add(Feat);
        Assert.Equal(90, Feet(7));                 // it has it already: the feat's 30 more
        Assert.Equal(60, Feet(3));
    }

    [DataFact]
    public void AReplacesColumnLetsAClassFeatNotCountAsDarkvisionAlreadyHad()
    {
        var w = Make(false, ("fork_darkvision", $"Feat Class MinLevel Feet Extra Replaces\r\n0 **** {Fighter} 1 60 30 228\r\n"));
        var c = new Creature { Race = Human };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Feats.Add(228);                                                  // the class's feat table gives it
        Assert.Equal(60, CreatureRules.DarkvisionFeetOf(w, c));            // not 60 + 30: the human had none of its own
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEffectGivesASenseWhileItLasts(bool classic)
    {
        var w = Make(classic);
        var c = new Creature { Race = Human };
        Assert.Equal(NightSight.None, CreatureRules.NightSightOf(w, c));
        Assert.False(ForkSenses.AutoSearch(w, c));
        var low = new Effect { Tag = ForkSenses.LowLightName };
        var blind = new Effect { Tag = ForkSenses.BlindsightName + "_60" };
        c.Effects.Add(low);
        c.Effects.Add(blind);
        c.Locals.Ints[ForkSenses.AutoSearchName] = 5;
        c.Locals.Ints[ForkSenses.BlindsenseName] = 30;
        Assert.Equal(classic ? NightSight.None : NightSight.LowLight, CreatureRules.NightSightOf(w, c));
        Assert.Equal(!classic, ForkSenses.AutoSearch(w, c));
        Assert.Equal(classic ? 0 : 60, CreatureRules.BlindsightFeet(w, c));
        Assert.Equal(classic ? 30 : 60, ForkSenses.PinpointFeet(w, c));
        c.Effects.Remove(low);
        c.Effects.Remove(blind);
        Assert.Equal(NightSight.None, CreatureRules.NightSightOf(w, c));
        Assert.Equal(0, CreatureRules.BlindsightFeet(w, c));
        Assert.Equal(30, ForkSenses.PinpointFeet(w, c));
    }
    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClassChangesTheCreatureType(bool classic)
    {
        const int Elemental = 16, Savant = 5400, Lich = 5401, Undead = 24;
        var w = Make(classic, ("fork_creaturetype", $"Feat Class MinLevel Race Type Classic\r\n0 **** {Wizard} 10 {Elemental} **** ****\r\n1 {Lich} **** **** {Undead} Undead 1\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        var levels = new CreatureClass { Class = Wizard, Level = 9 };
        c.Classes.Add(levels);
        var bane = new Effect { VersusRace = Elemental };
        var human = new Effect { VersusRace = Human };
        Assert.Equal(-1, ForkCreatureType.Of(w, c));
        Assert.True(CreatureRules.IsHumanoid(w, c));
        Assert.True(EffectQueries.AppliesVersus(human, c));
        levels.Level = 10;
        Assert.Equal(classic ? -1 : Elemental, ForkCreatureType.Of(w, c));
        Assert.Equal(classic ? "Humanoid" : "Elemental", CreatureRules.CreatureType(w, c));
        Assert.Equal(!classic, EffectQueries.AppliesVersus(bane, c));
        Assert.Equal(classic, EffectQueries.AppliesVersus(human, c));
        Assert.Equal(classic, CreatureRules.NeedsBreath(w, c));
        Assert.True(c.IsRace(Human));                               // its own race for what it may wear or learn
        c.Feats.Add(Lich);                                          // the later row, under either rules
        Assert.Equal(Undead, ForkCreatureType.Of(w, c));
        Assert.False(CreatureRules.NeedsBreath(w, c));
        c.Feats.Remove(Lich);
        levels.Level = 1;
        c.Locals.Ints[ForkCreatureType.Local] = Elemental;
        Assert.True(c.CountsAsRace(Elemental));
        Assert.False(c.CountsAsRace(Human));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARaceHoldsAClericToItsDomain(bool classic)
    {
        const int Cleric = 2, Air = 0, Animal = 1, Death = 3, Elf = 1;
        var w = Make(classic, ("fork_race_domain", $"Race Must Only\r\n0 {Human} {Air} ****\r\n1 {Elf} **** {Animal};{Death}\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        bool Refused(int d1, int d2, bool replay = false)
            => ProgressionRules.Plan(w, c, new LevelChoice { Class = Cleric, Domain1 = d1, Domain2 = d2, AnyDomains = replay }, player: true).Errors.Any(e => e.Code == "domains");
        Assert.Equal(!classic, Refused(Animal, Death));
        Assert.False(Refused(Death, Air));
        Assert.False(Refused(Animal, Death, replay: true));          // a character made before the rule keeps its domains
        var filled = PackageBuilder.Complete(w, c, new LevelChoice { Class = Cleric, Domain1 = Animal, Domain2 = Death });
        Assert.Equal(classic ? (Animal, Death) : (Air, Animal), (filled.Domain1, filled.Domain2));
        c.Race = Elf;
        Assert.Equal(!classic, Refused(Air, Death));
        Assert.False(Refused(Death, Animal));
        Assert.Equal(classic ? 0 : 2, ForkRaceDomain.For(w, Elf).Only.Count);
        c.Race = Human;
        c.Locals.Ints[ForkRaceOverlay.Local] = Elf + 1;              // an elf laid over a human counts as both
        Assert.False(Refused(Animal, Death));
        Assert.False(Refused(Death, Air));
        Assert.Null(ForkRaceDomain.Error(w, c, Animal, Death));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADeityGrantsOnlyItsOwnDomainsToAClericAndTheRacesMustHaveToBeAmongThem(bool classic)
    {
        const int Cleric = 2, Air = 0, Animal = 1, War = 2, Death = 3;
        var w = Make(classic, ("fork_race_domain", $"Race Must Only\r\n0 {Human} {Air} ****\r\n"),
            ("fork_deitydomain", $"Deity Domain\r\n0 Kossuth|Flame {Animal}\r\n1 Kossuth|Flame {Death}\r\n2 Akadi {Air}\r\n3 Akadi {Animal}\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        bool Refused(int d1, int d2) => ProgressionRules.Plan(w, c, new LevelChoice { Class = Cleric, Domain1 = d1, Domain2 = d2 }, player: true).Errors.Any(e => e.Code == "domains");
        c.Deity = "Akadi";
        Assert.False(Refused(Air, Animal));
        Assert.Equal(!classic, Refused(Air, Death));
        c.Deity = "flame";                                   // an alias, any case; the race's Air is not his
        Assert.Equal(!classic, Refused(Animal, Death));
        c.Deity = "Unlisted";
        Assert.False(Refused(Air, Death));                           // a deity the table doesn't list holds nothing back
        Assert.Equal(classic ? 0 : 2, ForkRaceDomain.OfDeity(w, "Kossuth").Count);
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PowerResistanceIsItsOwnNumberAndBreachingWearsOnlyIt(bool classic)
    {
        var w = Make(classic, ("fork_powerres", "Feat Race Class MinLevel Value PerLevel\r\n0 **** **** 2 3 10 1\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 5 });
        Assert.Equal(classic ? 0 : 15, ForkPowerResistance.Value(w, c));                    // 10 + 1 a level of class 2
        c.Locals.Ints[ForkPowerResistance.Local] = 30;
        Assert.Equal(classic ? 0 : 30, ForkPowerResistance.Value(w, c));                    // the best of the sources
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectSpellResistanceDecrease, Tag = ForkPowerResistance.BreachTag, Ints = { [0] = 4 }, Creator = c.Id }, k.Permanent, c, 0);
        Assert.Equal(classic ? 0 : 26, ForkPowerResistance.Value(w, c));
        c.Locals.Ints.Remove(ForkPowerResistance.Local);
        Assert.Equal(0, classic ? 0 : CreatureRules.SpellResistance(w, c));                // spell resistance has none to lose
        Assert.False(ForkPowerResistance.Answers(w, 0));                                    // spell 0 is no power
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpellResistanceFromTheTableIsAConstantAndSomeALevel(bool classic)
    {
        // Request 470 item 2: a pureblood yuan-ti's spell resistance is 14 + its class levels.
        var w = Make(classic, ("fork_spellres", $"Feat Race Class MinLevel Value PerLevel\r\n0 **** {Human} **** **** 14 1\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 3 });
        c.Classes.Add(new CreatureClass { Class = 4, Level = 2 });
        Assert.Equal(classic ? 0 : 19, ForkSpellResTable.Value(w, c));
        Assert.Equal(classic ? 0 : 19, CreatureRules.SpellResistance(w, c));
        Assert.Equal(0, ForkPowerResistance.Value(w, c));                                    // spell resistance only
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResistanceCanGrowWithTheHitDiceAndTheBestSourceStands(bool classic)
    {
        // Request 470 item 2, spec: PerHD, a githyanki's 5 + hit dice (both tables).
        var w = Make(classic, ("fork_spellres", $"Feat Race Class MinLevel Value PerLevel PerHD\r\n0 **** {Human} **** **** 5 **** 1\r\n"),
            ("fork_powerres", $"Feat Race Class MinLevel Value PerLevel PerHD\r\n0 **** {Human} **** **** 5 **** 2\r\n"));
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Race = Human;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 2, Level = 4 });
        Assert.Equal(classic ? 0 : 9, CreatureRules.SpellResistance(w, c));
        Assert.Equal(classic ? 0 : 13, ForkPowerResistance.Value(w, c));
        c.Locals.Ints[ForkPowerResistance.Local] = 30;                                        // the best of the sources, not a sum
        Assert.Equal(classic ? 0 : 30, ForkPowerResistance.Value(w, c));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void HarmingWhatTheRaceSworeToSpareCosts(bool classic)
    {
        const int Dragon = 11, GreenLook = 44, TreeWalk = 5402;
        var w = Make(classic, ("fork_race_pact", "Race VsRace VsAppearance VsSubtype Hours Attack Save Caster LoseFeats\r\n"
            + $"0 {Human} {Dragon} {GreenLook};45 **** **** 1 1 1 {TreeWalk}\r\n"));
        var elf = w.Creatures.FromTemplate(new GffStruct());
        elf.Race = Human;
        elf.Feats.Add(TreeWalk);
        var red = w.Creatures.FromTemplate(new GffStruct());
        red.Race = Dragon;
        red.AppearanceType = 50;
        var green = w.Creatures.FromTemplate(new GffStruct());
        green.Race = Dragon;
        green.AppearanceType = GreenLook;

        OpenWinter.Game.Society.SocietyService.SetLastHostileActor(w, red, elf);
        Assert.False(ForkRacePact.IsPaying(elf));
        Assert.True(CreatureRules.HasFeat(w, elf, TreeWalk, ignoreUses: true));
        int will = CreatureRules.SavingThrow(w, elf, NwRules.SaveWill);
        OpenWinter.Game.Society.SocietyService.SetLastHostileActor(w, green, elf);
        Assert.Equal(!classic, ForkRacePact.IsPaying(elf));
        Assert.Equal(classic, CreatureRules.HasFeat(w, elf, TreeWalk, ignoreUses: true));
        Assert.Equal(classic ? 0 : 1, ForkRacePact.CasterPenalty(w, elf));
        Assert.Equal(classic ? 0 : 1, ForkRacePact.ManifesterPenalty(w, elf));   // request 452: no Manifester column, so the Caster number
        Assert.Equal(classic ? will : will - 1, CreatureRules.SavingThrow(w, elf, NwRules.SaveWill));
        Assert.Equal(classic ? 0 : 1, elf.Effects.Count(e => e.Type == NwRules.EffectAttackDecrease && e.Ints[0] == 1));
        OpenWinter.Game.Society.SocietyService.SetLastHostileActor(w, green, elf);          // again: the time starts over, the price stays one
        Assert.Equal(classic ? 0 : 1, elf.Effects.Count(e => e.Type == NwRules.EffectAttackDecrease));
        w.System<EffectSystem>().RemoveWhere(elf, e => e.Tag?.StartsWith(ForkRacePact.TagPrefix) == true);   // the day is over
        Assert.False(ForkRacePact.IsPaying(elf));
        Assert.True(CreatureRules.HasFeat(w, elf, TreeWalk, ignoreUses: true));
    }

    [DataTheory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void AStorePricesAThingByWhatTheRaceKnowsOfItsMaterial(bool classic, int percent)
    {
        var w = Make(classic, SkillTable);
        var c = new Creature { Race = Human };
        w.Register(c);
        var store = new Store { MarkUp = 150, MarkDown = 50 };
        w.Register(store);
        var stone = new Item { BaseItem = 1, Cost = 1000 };
        stone.Locals.Strings[ForkRaceSkill.MaterialLocal] = "stone";
        var wood = new Item { BaseItem = 1, Cost = 1000 };
        wood.Locals.Strings[ForkRaceSkill.MaterialLocal] = "Wood";
        w.Register(stone);
        w.Register(wood);
        int sell = w.Inventory.SellPrice(store, wood, c), buy = w.Inventory.BuyPrice(store, wood, c), value = sell * 100 / 150;
        Assert.Equal(sell, w.Inventory.SellPrice(store, stone));                 // nobody asking: the plain price
        Assert.Equal(value * (150 - percent) / 100, w.Inventory.SellPrice(store, stone, c));
        Assert.Equal(value * (50 + percent) / 100, w.Inventory.BuyPrice(store, stone, c));
        Assert.Equal(value * 50 / 100, buy);
    }

    [DataFact]
    public void ARacesPicksGiveTheChosenFeatsUnderTabletopAndAllUnderClassic()
    {
        // Request 457: a dromite picks one of four resistances; a feyri may finish with none for +2 level adjustment
        var w = Make(classic: false,
            ("fork_race_choice", "Race Group Feat Count Min NoneLA Name\r\n0 5 CHITIN 2000 1 **** **** Chitin\r\n1 5 CHITIN 2001 **** **** **** ****\r\n2 5;6 SLA 2010 2 0 2 ****\r\n3 5 SLA 2011 **** **** **** ****\r\n4 5 SLA 2012 **** **** **** ****\r\n"),
            ("racialtypes", "Label ForkPnpLA\r\n0 A ****\r\n1 B ****\r\n2 C ****\r\n3 D ****\r\n4 E ****\r\n5 Dromite 1\r\n6 Other ****\r\n"));
        var c = new Creature { Race = 5 };
        var groups = ForkRaceChoice.Groups(w, c);
        Assert.Equal(new[] { "CHITIN", "SLA" }, groups.Select(g => g.Id));
        Assert.Equal(("Chitin", 1, 1), (groups[0].Name, groups[0].Count, groups[0].Min));
        Assert.Equal(new[] { 2010, 2011, 2012 }, groups[1].Feats);
        Assert.Empty(ForkRaceChoice.Feats(w, c));                                         // nothing until picked

        Assert.Equal(ForkRaceChoice.Bad, ForkRaceChoice.Choose(w, c, "CHITIN", 2010));    // not an option of that group
        Assert.Equal(ForkRaceChoice.TooFew, ForkRaceChoice.Choose(w, c, "chitin", -1));
        Assert.Equal(ForkRaceChoice.Done, ForkRaceChoice.Choose(w, c, "chitin", 2001));
        Assert.Equal(ForkRaceChoice.Finished, ForkRaceChoice.Choose(w, c, "CHITIN", 2000));   // one only, and final
        Assert.Equal(new[] { 2001 }, ForkRaceChoice.Feats(w, c));
        Assert.Contains(2001, CreatureRules.AllFeats(w, c));                              // counts as the creature's own

        Assert.Equal(1, ForkLevelAdjustment.Of(w, c));
        Assert.Equal(ForkRaceChoice.Done, ForkRaceChoice.Choose(w, c, "SLA", -1));         // finished with none
        Assert.Equal(3, ForkLevelAdjustment.Of(w, c));                                    // +2
        Assert.Equal("-", c.Locals.Strings["OW_RACEPICK_SLA"]);

        var d = new Creature { Race = 6 };                                                // shares the SLA group's first row only
        Assert.Equal(ForkRaceChoice.Done, ForkRaceChoice.Choose(w, d, "SLA", 2010));
        Assert.Equal(ForkRaceChoice.Done, ForkRaceChoice.Choose(w, d, "SLA", -1));         // finished early with one
        Assert.Equal(new[] { 2010 }, ForkRaceChoice.Feats(w, d));
        Assert.Equal(0, ForkRaceChoice.ExtraLA(w, d));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                       // classic: every option, no picking
        var e = new Creature { Race = 5 };
        Assert.Equal(new[] { 2000, 2001, 2010, 2011, 2012 }, ForkRaceChoice.Feats(w, e));
        Assert.Equal(ForkRaceChoice.Classic, ForkRaceChoice.Choose(w, e, "CHITIN", 2000));
        Assert.Equal(0, ForkRaceChoice.ExtraLA(w, c));
    }
}
