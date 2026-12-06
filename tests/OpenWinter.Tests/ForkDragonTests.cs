using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>True dragons as player races: what each age category gives, by dragon Hit Dice.</summary>
public class ForkDragonTests
{
    const int Race = 6, Class = 300;

    static byte[] Table(string text) => Encoding.ASCII.GetBytes(text.Replace("|", "\r\n"));

    static Creature Dragon(ModuleTransitionTests.Fixture f, out World w, int dice)
    {
        var (session, _) = f.Join("Drake");
        w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork dragon");
        // a wyrmling, a juvenile and a young adult black dragon, on the human's row
        source.Set(ResKey.Of("fork_dragon", ResType.TwoDA), Table("2DA V2.0||   Race HD Age Str Dex Con Int Wis Cha Natural DR SR Caster Dice Faces BreathDC FearDC|"
            + "0 6 4 0 0 0 0 0 0 0 3 0 0 0 2 4 13 0|1 6 13 3 6 0 2 2 0 2 12 0 0 0 8 4 18 0|2 6 16 4 8 0 4 4 2 4 15 5 17 1 10 4 21 19|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Race = Race;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkDragons.DragonClass, Level = dice });
        return pc;
    }

    [DataFact]
    public void TheStageSaysWhatTheNextAgeNeedsAndTheLastHasNone()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 5);
        var s = ForkDragons.StageOf(w, pc)!.Value;
        Assert.Equal((0, 4, 0, 3, 13), (s.Age, s.Dice, s.Caster, s.NextAge, s.NextDice));      // a wyrmling: the juvenile is 13 dice away
        pc.Classes[0].Level = 14;
        s = ForkDragons.StageOf(w, pc)!.Value;
        Assert.Equal((3, 13, 16), (s.Age, s.Dice, s.NextDice));
        Assert.Equal(1, s.NextCaster);
        pc.Classes[0].Level = 30;
        s = ForkDragons.StageOf(w, pc)!.Value;
        Assert.Equal((4, 0), (s.Age, s.NextDice));                                                // the last row has no next age
        Assert.Contains(ClassPanels.Describe(w, pc), g => g.Id == "class:truedragon");
    }

    [DataFact]
    public void ADragonGrowsWithItsDragonHitDiceOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 2);
        Assert.Equal(0, ForkDragons.Age(w, pc));                  // too few dice still make a wyrmling
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), sr = CreatureRules.SpellResistance(w, pc);
        pc.Classes[0].Level = 12;
        Assert.Equal(0, ForkDragons.Age(w, pc));
        Assert.Equal(3, ForkDragons.NaturalArmor(w, pc));
        pc.Classes[0].Level = 13;
        Assert.Equal(3, ForkDragons.Age(w, pc));
        Assert.Equal(str + 6, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.Equal(sr, CreatureRules.SpellResistance(w, pc));
        pc.Classes.Add(new CreatureClass { Class = Class, Level = 10 });
        Assert.Equal(3, ForkDragons.Age(w, pc));                  // class levels do not age a dragon
        pc.Classes[0].Level = 18;
        Assert.Equal(4, ForkDragons.Age(w, pc));
        Assert.Equal(str + 8, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.Equal(17, CreatureRules.SpellResistance(w, pc));
        Assert.Equal(5, ItemPropertyRules.ItemDamageReduction(w, pc, 0));
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, pc, 1));   // a magic weapon gets through
    }

    [DataFact]
    public void ACompanionGrowsThroughTheAgesOfItsKind()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var c = Dragon(f, out var w, 4);
        c.Race = 11;                                              // any dragon
        Assert.False(ForkDragons.IsTrueDragon(w, c));
        int str = CreatureRules.BaseAbility(w, c, NwRules.AbilityStr);
        c.Locals.Ints[ForkDragons.KinLocal] = Race;
        Assert.Equal(0, ForkDragons.Age(w, c));
        Assert.Equal(0, ForkDragons.NaturalArmor(w, c));          // its blueprint has the wyrmling's already
        Assert.Equal(str, CreatureRules.BaseAbility(w, c, NwRules.AbilityStr));
        c.Classes[0].Level = 16;
        Assert.Equal(4, ForkDragons.Age(w, c));
        Assert.Equal(12, ForkDragons.NaturalArmor(w, c));
        Assert.Equal(str + 8, CreatureRules.BaseAbility(w, c, NwRules.AbilityStr));
        Assert.Equal(17, CreatureRules.SpellResistance(w, c));
    }

    [DataFact]
    public void OnlyATrueDragonGoesOnInTheDragonClass()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 16);
        Classes(w, string.Concat(Enumerable.Range(0, ForkDragons.DragonClass).Select(i => $"{i} Other ****|")) + $"{ForkDragons.DragonClass} Dragon zcp_var|");
        pc.Locals.Ints["PRC_PrereqDragon"] = 1;                   // what PRC8 sets once the starting Hit Dice are done
        Assert.Empty(ProgressionRules.PrerequisiteErrors(w, pc, ForkDragons.DragonClass));
        pc.Race = 1;
        Assert.Single(ProgressionRules.PrerequisiteErrors(w, pc, ForkDragons.DragonClass));
    }

    [DataFact]
    public void DragonHitDiceCountInFullForAPrerequisiteBaseAttack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 30);
        Classes(w, "0 Ascendant zcp_bab|");
        Assert.Empty(ProgressionRules.PrerequisiteErrors(w, pc, 0));
        pc.Classes[0].Level = 29;
        Assert.Single(ProgressionRules.PrerequisiteErrors(w, pc, 0));
        pc.Classes[0].Level = 30;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;             // classic: the game's own, halved after level 20
        Assert.Single(ProgressionRules.PrerequisiteErrors(w, pc, 0));
    }

    [DataFact]
    public void ADragonAscendantOutgrowsWhatHurtsOthers()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 16);
        foreach (int immunity in new[] { NwRules.ImmunityMind, NwRules.ImmunityAbilityDecrease, NwRules.ImmunityNegativeLevel })
            Assert.False(ForkDragons.Immune(w, pc, immunity));
        pc.Feats.Add(ForkDragons.FeatEpicReduction);
        Assert.Equal(5, ItemPropertyRules.ItemDamageReduction(w, pc, 5));
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, pc, 6));
        pc.Feats.Add(ForkDragons.FeatMoreReduction);
        Assert.Equal(10, ItemPropertyRules.ItemDamageReduction(w, pc, 0));
        pc.Feats.Add(ForkDragons.FeatAscendantResistance);
        Assert.Equal(33, CreatureRules.SpellResistance(w, pc));
        pc.Feats.Add(ForkDragons.FeatLifewarding);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityNegativeLevel));
        Assert.False(ForkDragons.Immune(w, pc, NwRules.ImmunityMind));
        pc.Feats.Add(ForkDragons.FeatIronMind);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        pc.Abilities[NwRules.AbilityCha] = 20;
        Assert.Equal(0, ForkDragons.Deflection(w, pc));
        pc.Feats.Add(ForkDragons.FeatDeflection);
        Assert.Equal(CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha), ForkDragons.Deflection(w, pc));
    }

    [DataFact]
    public void ADragonAscendantFillsItsHitDiceAndKeepsItsForm()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 16);
        int best = 16 * ProgressionRules.HitDie(w, ForkDragons.DragonClass), before = CreatureRules.HitPointBonus(w, pc);
        pc.BaseHitPoints = best - 40;
        Assert.Equal(0, ForkDragons.HitPoints(w, pc));
        pc.Feats.Add(ForkDragons.FeatMoreHitPoints);
        Assert.Equal(16, ForkDragons.HitPoints(w, pc));                  // one for each Hit Die
        Assert.Equal(before + 16, CreatureRules.HitPointBonus(w, pc));
        pc.Feats.Add(ForkDragons.FeatMoreHitPoints + 1);
        pc.Feats.Add(ForkDragons.FeatMoreHitPoints + 2);
        Assert.Equal(40, ForkDragons.HitPoints(w, pc));                  // 48 would pass the best its dice could roll
        pc.BaseHitPoints = best - 140;
        Assert.Equal(48, ForkDragons.HitPoints(w, pc));
        pc.Feats.Add(ForkDragons.FeatFullHitPoints);
        Assert.Equal(140, ForkDragons.HitPoints(w, pc));

        Assert.False(CreatureRules.BreathesWater(w, pc));
        pc.Feats.Add(ForkDragons.FeatImmortality);
        Assert.True(CreatureRules.BreathesWater(w, pc));

        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        pc.Feats.Add(ForkDragons.FeatTransmutationImmunity);
        fx.Apply(new Effect { Type = NwRules.EffectPetrify, Creator = GameObject.InvalidId }, k.Permanent, pc, 0);
        Assert.DoesNotContain(pc.Effects, e => e.Type == NwRules.EffectPetrify);
        fx.Apply(new Effect { Type = NwRules.EffectPetrify, Creator = pc.Id }, k.Permanent, pc, 0);   // its own magic still works on it
        Assert.Contains(pc.Effects, e => e.Type == NwRules.EffectPetrify);
    }

    static void Classes(World w, string rows)
    {
        var source = new MemorySource("fork dragon classes");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Table("2DA V2.0||   Label PreReqTable|" + rows));
        source.Set(ResKey.Of("zcp_bab", ResType.TwoDA), Table("2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 BAB BAB 30 ****|"));
        source.Set(ResKey.Of("zcp_var", ResType.TwoDA), Table("2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Var VAR PRC_PrereqDragon 0|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void OthersAreNoDragons()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 16);
        pc.Race = 1;
        Assert.False(ForkDragons.IsTrueDragon(w, pc));
        Assert.Equal(-1, ForkDragons.Age(w, pc));
        Assert.Equal(0, ForkDragons.NaturalArmor(w, pc));
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, pc, 0));
    }

    [DataFact]
    public void ADragonCastsAsASorcererOfItsAgeOrAsItsPriestAfterTheTransformation()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 18);                            // a young adult: casts as a 1st-level sorcerer
        Assert.Equal(1, ForkDragons.InnateCasterLevel(w, pc));
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer));   // no sorcerer level to hold the spellbook
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassSorcerer, Level = 2 });
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(3, CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer));   // it stacks with levels taken
        Assert.Equal(3, CreatureRules.KnownSpellLevel(w, pc, NwRules.ClassSorcerer));
        Assert.Contains(CreatureRules.CasterLevelSources(w, pc, NwRules.ClassSorcerer), s => s.Levels == 1);

        // the divine transformation of a dragon priesthood: the levels go to its divine class instead
        const int Transformation = 2900;
        var source = new MemorySource("fork castshift");
        source.Set(ResKey.Of(ForkExtraCasterLevels.ShiftTable, ResType.TwoDA), Table($"2DA V2.0||   Feat|0 {Transformation}|"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassCleric, Level = 1 });
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(3, CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer));
        pc.Feats.Add(Transformation);
        Assert.Equal(NwRules.ClassCleric, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.Equal((2, 2), (CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer), CreatureRules.CasterLevel(w, pc, NwRules.ClassCleric)));

        // request 445: with a second divine class the player chooses where the levels go; a class it lacks is refused
        pc.Classes.Add(new CreatureClass { Class = 3, Level = 1 });
        Assert.Equal(NwRules.ClassCleric, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.True(ForkExtraCasterLevels.Choose(w, pc, 3));
        Assert.Equal(3, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.False(ForkExtraCasterLevels.Choose(w, pc, NwRules.ClassSorcerer));
        Assert.True(ForkExtraCasterLevels.Choose(w, pc, -1));
        Assert.Equal(NwRules.ClassCleric, ForkExtraCasterLevels.DragonClass(w, pc));

        // request 412: a spell-like ability whose CL is AGE takes the higher of the age category and the sorcerer levels
        var like = new MemorySource("fork spelllike age");
        like.Set(ResKey.Of(ForkSpellLikeTable.Table, ResType.TwoDA), Table($"2DA V2.0||   Feat Spell AtWill Uses CL|0 {Transformation} 0 1 1 AGE|"));
        w.Resources.AddFirst(like); w.Resources.ClearCaches();
        ForkSpellLikeTable.Sync(w, pc);
        var ability = pc.SpellAbilities.First(x => x.TableRow >= 0);
        Assert.Equal(Math.Max(Math.Max(1, ForkDragons.Age(w, pc)), 2), ability.CasterLevel);

        // request 460: Uses may be AGE, as many uses a day as the age category number
        var uses = new MemorySource("fork spelllike age uses");
        uses.Set(ResKey.Of(ForkSpellLikeTable.Table, ResType.TwoDA), Table($"2DA V2.0||   Feat Spell AtWill Uses CL|0 {Transformation} 0 0 AGE 1|"));
        w.Resources.AddFirst(uses); w.Resources.ClearCaches();
        ForkSpellLikeTable.Sync(w, pc);
        Assert.Equal(Math.Max(1, ForkDragons.Age(w, pc)), pc.SpellAbilities.Count(x => x.TableRow >= 0));

        // request 470: CL HALF (or HD/2) is half the hit dice, at least 1
        var half = new MemorySource("fork spelllike half");
        half.Set(ResKey.Of(ForkSpellLikeTable.Table, ResType.TwoDA), Table($"2DA V2.0||   Feat Spell AtWill Uses CL|0 {Transformation} 0 1 1 HALF|1 {Transformation} 0 1 1 HD/2|"));
        w.Resources.AddFirst(half); w.Resources.ClearCaches();
        ForkSpellLikeTable.Sync(w, pc);
        Assert.All(pc.SpellAbilities.Where(x => x.TableRow >= 0), a => Assert.Equal(Math.Max(1, pc.TotalLevel / 2), a.CasterLevel));
        Assert.Equal(2, pc.SpellAbilities.Count(x => x.TableRow >= 0));

        // other systems add theirs
        Func<World, Creature, int, int> more = (_, _, cls) => cls == NwRules.ClassCleric ? 5 : 0;
        ForkExtraCasterLevels.Providers.Add(more);
        try { Assert.Equal(7, CreatureRules.CasterLevel(w, pc, NwRules.ClassCleric)); }
        finally { ForkExtraCasterLevels.Providers.Remove(more); }
    }

    /// <summary>The module data A3 builds: the dragons' racial class casts with the sorcerer's tables.</summary>
    static void SorcererTablesOnTheDragonRow(World w)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n');
        var header = System.Text.RegularExpressions.Regex.Split(lines.First(l => l.Contains("PreReqTable")).Trim(), "[ \t]+").ToList();
        List<string> Cells(string line) => System.Text.RegularExpressions.Regex.Matches(line, "\"[^\"]*\"|[^ \t]+").Select(m => m.Value).ToList();
        var sorcerer = lines.Select(Cells).First(c => c.Count == header.Count + 1 && c[0] == NwRules.ClassSorcerer.ToString());
        for (int i = 0; i < lines.Length; i++)
        {
            var cells = Cells(lines[i]);
            if (cells.Count != header.Count + 1 || cells[0] != ForkDragons.DragonClass.ToString()) continue;
            foreach (var col in new[] { "SpellCaster", "SpellGainTable", "SpellKnownTable", "SpellTableColumn", "SpellcastingAbil", "MemorizesSpells", "Arcane", "CanCastSpontaneously" })
                if (header.IndexOf(col) is >= 0 and var at) cells[at + 1] = sorcerer[at + 1];
            lines[i] = string.Join(" ", cells);
        }
        var source = new MemorySource("dragon row casts");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines)));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    [DataFact]
    public void ADragonBelowItsCastingAgeLearnsNoSpellsFromItsHitDice()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 2);                             // a wyrmling: no sorcery yet
        SorcererTablesOnTheDragonRow(w);
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].Level = 3;                                      // Hit Dice of the racial row are not sorcerer levels
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass));
        Assert.Empty(ProgressionRules.Plan(w, pc, new LevelChoice { Class = ForkDragons.DragonClass }).Spells);
        Assert.Null(SpellRelearn.Owed(w, pc, pc.Classes[0]));
    }

    [DataFact]
    public void APureDragonCastsWithItsRacialClassAndItsFirstSorcererLevelKeepsTheSpells()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 18);                            // a young adult: casts as a 1st-level sorcerer
        Assert.Equal(NwRules.ClassSorcerer, ForkExtraCasterLevels.DragonClass(w, pc));   // the row can't cast yet
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass));
        SorcererTablesOnTheDragonRow(w);
        CreatureRules.EnsureInit(w, pc);
        Assert.Equal(ForkDragons.DragonClass, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.Equal(1, CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass));      // its age, not its 18 Hit Dice
        Assert.Equal(1, CreatureRules.KnownSpellLevel(w, pc, ForkDragons.DragonClass));
        Assert.True(CreatureRules.SpellSlotBreakdown(w, pc, ForkDragons.DragonClass, 1).Total > 0);
        pc.Race = 7;                                                  // a dragon the table doesn't know casts nothing with the row
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass));
        pc.Race = Race;

        // the Hit Die that brings the age learns its spells at once
        pc.Classes[0].Level = 15;
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass));
        var grow = ProgressionRules.Plan(w, pc, new LevelChoice { Class = ForkDragons.DragonClass });
        var pick = Assert.Single(grow.Spells);
        Assert.Equal(-1, pick.LearnInto);
        Assert.True(pick.PerLevel.Values.Sum() > 0);

        // its first sorcerer level takes the spells it knew: one spellbook, nothing to choose again
        pc.Classes[0].Level = 16;
        int cantrip = pick.Choices[0][0];
        pc.Classes[0].KnownSpells[0].Add(cantrip);
        var first = ProgressionRules.Plan(w, pc, new LevelChoice { Class = NwRules.ClassSorcerer });
        var after = first.After!.Classes;
        Assert.Contains(cantrip, after.First(k => k.Class == NwRules.ClassSorcerer).KnownSpells[0]);
        Assert.Empty(after.First(k => k.Class == ForkDragons.DragonClass).KnownSpells[0]);
        Assert.DoesNotContain(cantrip, Assert.Single(first.Spells).Choices[0]);
        LevelApplier.Apply(w, pc, new LevelChoice { Class = NwRules.ClassSorcerer }, first);
        Assert.Contains(cantrip, pc.Classes.First(k => k.Class == NwRules.ClassSorcerer).KnownSpells[0]);
        Assert.Empty(pc.Classes.First(k => k.Class == ForkDragons.DragonClass).KnownSpells[0]);
        Assert.Equal(NwRules.ClassSorcerer, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.Equal((2, 0), (CreatureRules.CasterLevel(w, pc, NwRules.ClassSorcerer), CreatureRules.CasterLevel(w, pc, ForkDragons.DragonClass)));

        // and later Hit Dice that bring an age teach the sorcerer
        pc.Classes[0].Level = 15;
        var later = ProgressionRules.Plan(w, pc, new LevelChoice { Class = ForkDragons.DragonClass });
        Assert.Equal(NwRules.ClassSorcerer, Assert.Single(later.Spells).LearnInto);
    }

    [DataFact]
    public void ADragonsLevelAdjustmentFollowsItsAgeUnderTabletopRules()
    {
        // Request 478: fork_dragon.2da LA, the age's total level adjustment (MM: black 3/3/3/4 then none from young adult, blue 4/4/5/0)
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Drake");
        var w = f.Server.World;
        var source = new MemorySource("fork dragon la");
        source.Set(ResKey.Of("fork_dragon", ResType.TwoDA), Table("2DA V2.0||   Race HD Age LA|"
            + "0 6 4 0 3|1 6 7 1 3|2 6 10 2 3|3 6 13 3 4|4 6 16 4 0|5 7 4 0 4|6 7 7 1 4|7 7 10 2 5|8 7 13 3 0|9 8 4 0 ****|10 8 7 1 2|"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Creature Drake(int race, int dice)
        {
            var c = new Creature { Race = (ushort)race };
            c.Classes.Add(new CreatureClass { Class = ForkDragons.DragonClass, Level = dice });
            return c;
        }
        int ecl = w.Resources.TwoDA("ecl").GetInt(Race, "LA", 0);
        foreach (var (dice, la) in new[] { (4, 3), (7, 3), (10, 3), (13, 4), (16, 0), (30, 0) })
            Assert.Equal(la, ForkLevelAdjustment.Of(w, Drake(Race, dice)));              // black: each age's own
        Assert.Equal(new[] { 4, 4, 5, 0 }, new[] { 4, 7, 10, 13 }.Select(d => ForkLevelAdjustment.Of(w, Drake(7, d))).ToArray());   // blue: none at 13 dice
        Assert.Equal(ForkLevelAdjustment.OfRace(w, 8), ForkLevelAdjustment.Of(w, Drake(8, 4)));      // **** keeps the old source
        Assert.Equal(2, ForkLevelAdjustment.Of(w, Drake(8, 7)));
        Assert.Equal(w.Resources.TwoDA("ecl").GetInt(1, "LA", 0), ForkLevelAdjustment.Of(w, new Creature { Race = (ushort)1 }));   // a race with no dragon rows: as before

        var young = Drake(Race, 13);

        // classic rules: ecl.2da's, whatever the age
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ecl, ForkLevelAdjustment.Of(w, young));
    }

    [DataFact]
    public void WithoutAnLaColumnADragonKeepsItsRacesAdjustment()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Dragon(f, out var w, 14);                                           // the table has no LA column
        Assert.Equal(ForkLevelAdjustment.OfRace(w, Race), ForkLevelAdjustment.Of(w, pc));
    }
}
