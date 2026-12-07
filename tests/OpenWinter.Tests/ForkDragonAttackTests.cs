using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 409 (the dragon's attacks from the book's table, crush, tail sweep, a bite that grabs), 410 (a look for each age) and 413 (a dragon's age counts for the DR prerequisite).</summary>
public class ForkDragonAttackTests
{
    const int Race = 6, Dragon = 101, Bite = 70, Claw = 72, Fighter = 4;

    static byte[] Table(string text) => Encoding.ASCII.GetBytes(text.Replace("|", "\r\n"));

    static void Tables(World w, params (string Name, string Text)[] tables)
    {
        var source = new MemorySource("dragon attacks");
        foreach (var (name, text) in tables) source.Set(ResKey.Of(name, ResType.TwoDA), Table("2DA V2.0||" + text));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [Theory]
    [InlineData("1d4/1d6/1d8/2d6/2d8/3d6/4d6", 1, "1d4")]
    [InlineData("1d4/1d6/1d8/2d6/2d8/3d6/4d6", 5, "2d8")]
    [InlineData("1d4/1d6/1d8/2d6/2d8/3d6/4d6", 7, "4d6")]
    [InlineData("1d4/1d6/1d8", 5, "")]
    [InlineData("-/1d6", 1, "")]
    [InlineData("****/1d6", 1, "")]
    [InlineData("2d6", 4, "2d6")]
    [InlineData("1d4,1d6", 2, "1d6")]
    public void ACellListsTheValueOfEachOfTheSevenSizes(string cell, int size, string expected) =>
        Assert.Equal(expected, NaturalWeapons.BySize(cell, size));

    static World Natural(out Creature dragon, int size)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("natural weapons");
        source.Set(ResKey.Of("fork_natural", ResType.TwoDA), Table("2DA V2.0|| Race Name BaseItem Count NumDice Die Secondary Armed Dice7 StrHalves Grab|"
            + $"0 {Dragon} **** {Bite} 1 1 8 0 1 1d4/1d6/1d8/2d6/2d8/3d6/4d6 **** 1|"
            + $"1 {Dragon} **** {Claw} 2 1 6 0 0 1d3/1d4/1d6/1d8/2d6/2d8/2d8 **** ****|"
            + $"2 {Dragon} **** {Claw} 1 1 4 1 0 -/1d6/1d8/2d6/2d6/2d8/2d8 3 ****|"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        dragon = w.Creatures.FromTemplate(new GffStruct());
        dragon.Classes.Add(new CreatureClass { Class = Fighter, Level = 11 });
        dragon.Race = Dragon;
        dragon.Abilities[0] = 18;
        dragon.MaxHitPoints = dragon.CurrentHitPoints = 100;
        w.Register(dragon);
        CreatureRules.EnsureInit(w, dragon);
        dragon.Size = size;
        return w;
    }

    static string Dice(PlannedAttack p) => p.Weapon!.Locals.Strings.GetValueOrDefault(NaturalWeapons.DiceLocal) ?? "";

    [DataTheory]
    [InlineData(5, "2d8 2d6 2d6 2d6")]      // Huge: bite 2d8, claws 2d6, tail slap 2d6
    [InlineData(3, "1d8 1d6 1d6 1d8")]      // Medium
    [InlineData(7, "4d6 2d8 2d8 2d8")]      // Colossal
    [InlineData(1, "1d4 1d3 1d3 1d4")]      // Tiny: the tail slap's own Die (a **** of the list) is 1d4
    public void TheBookTableGivesEachSizeItsOwnDiceAndTheTailSlapOneAndAHalfStrength(int size, string dice)
    {
        var w = Natural(out var dragon, size);
        var plan = ((CreatureCombatRules)w.System<CombatSystem>().Rules).PlanRound(dragon);
        Assert.Equal(dice, string.Join(" ", plan.Select(Dice)));
        var tail = plan[^1].Weapon!;
        Assert.Equal(6, NaturalWeapons.Strength(tail, 4));            // 1.5 x +4 of the tail slap
        Assert.Equal(4, NaturalWeapons.Strength(plan[0].Weapon, 4));  // the bite and the claws as primary ones: full
        Assert.Equal(4, NaturalWeapons.Strength(plan[1].Weapon, 4));
    }

    [DataFact]
    public void OnlyTheBiteOfAnyKindMarkedGrabStartsTheGrab()
    {
        var w = Natural(out var dragon, 5);
        Assert.True(NaturalWeapons.GrabMarked(w, dragon));
        var plan = ((CreatureCombatRules)w.System<CombatSystem>().Rules).PlanRound(dragon);
        Assert.Equal(1, plan[0].Weapon!.Locals.Ints.GetValueOrDefault(CombatSystem.GrabTriggerLocal));      // the bite
        Assert.Equal(0, plan[1].Weapon!.Locals.Ints.GetValueOrDefault(CombatSystem.GrabTriggerLocal));      // a claw
        dragon.Race = 1;
        Assert.False(NaturalWeapons.GrabMarked(w, dragon));
    }

    // ----------------------------------------------------------------------------------------------- crush and sweep

    const string Big = "2DA V2.0||Kind Race MinSize FoeSmaller Dice7 StrHalves Reach7 Arc Half Prone|";

    static Creature Foe(ModuleTransitionTests.Fixture f, Creature dragon, Vector3 at, int size = 2)
    {
        var w = f.Server.World;
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 80, MaxHitPoints = 80, Race = 1, Size = size, Faction = 0 };
        Array.Fill(c.Abilities, 10);
        w.AddToArea(c, dragon.Area!, at, 0, exact: true, enterEvent: false);
        return c;
    }

    static (World W, Creature Dragon, Creature Pc) Giant(ModuleTransitionTests.Fixture f, int size, string rows)
    {
        var (session, _) = f.Join("Crushed");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Size = 2;
        var dragon = new Creature { RulesInitialised = true, CurrentHitPoints = 300, MaxHitPoints = 300, Race = 11, Size = size, Faction = 1 };
        Array.Fill(dragon.Abilities, 10);
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(-6, 0, 0), 0, exact: true, enterEvent: false);
        Tables(w, ("fork_bigattack", Big.Replace("2DA V2.0||", "") + rows));
        return (w, dragon, pc);
    }

    [DataFact]
    public void AHugeDragonCrushesTheSmallAndAGargantuanOneSweepsBehindIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, dragon, pc) = Giant(f, 5, "0 crush 11 5 2 10 **** 15 360 0 0|1 sweep 11 6 2 6 **** 20 180 0 0|");
        dragon.Position = pc.Position + new Vector3(-2, 0, 0);
        Assert.True(w.Factions.IsEnemyOf(dragon, pc));
        int hp = pc.CurrentHitPoints;
        ForkGraft.Die = _ => 1;
        try
        {
            Assert.Equal(1, ForkBigAttacks.Use(w, dragon, "crush"));
            Assert.Equal(hp - 10, pc.CurrentHitPoints);
            Assert.Equal(0, ForkBigAttacks.Use(w, dragon, "sweep"));      // Huge: not big enough to sweep
            dragon.Size = 6;
            dragon.Facing = 0;                                          // facing +x, the foe is in front of it: not behind
            Assert.Equal(0, ForkBigAttacks.Use(w, dragon, "sweep"));
            dragon.Facing = MathF.PI;                                   // turned round: the foe is behind
            Assert.Equal(1, ForkBigAttacks.Use(w, dragon, "sweep"));
            Assert.Equal(hp - 16, pc.CurrentHitPoints);
            pc.Size = 4;                                                // Large: only two sizes under a Gargantuan one would do for FoeSmaller 2, and it is 2: hurt
            Assert.Equal(1, ForkBigAttacks.Use(w, dragon, "sweep"));
            pc.Size = 5;                                                // Huge: just one size under
            Assert.Equal(0, ForkBigAttacks.Use(w, dragon, "sweep"));
        }
        finally { ForkGraft.Die = null; }
    }

    [DataFact]
    public void ASavedCrushDoesNothingUnlessHalfAndAFailedOneCanThrowDown()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, dragon, pc) = Giant(f, 5, "0 crush 11 5 2 10 **** 15 360 1 1|");
        dragon.Position = pc.Position + new Vector3(-2, 0, 0);
        int hp = pc.CurrentHitPoints;
        ForkGraft.Die = _ => 20;
        try { ForkBigAttacks.Use(w, dragon, "crush"); } finally { ForkGraft.Die = null; }
        Assert.Equal(hp - 5, pc.CurrentHitPoints);                       // saved: half
        Assert.False(pc.Effects.Any(e => e.Type == CombatK.EffectKnockdown));
        ForkGraft.Die = _ => 1;
        try { ForkBigAttacks.Use(w, dragon, "crush"); } finally { ForkGraft.Die = null; }
        Assert.Equal(hp - 15, pc.CurrentHitPoints);
        Assert.True(pc.Effects.Any(e => e.Type == CombatK.EffectKnockdown));
    }

    [DataFact]
    public void ACrushNeedsTheRowTheSizeAndTheTabletopRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, dragon, pc) = Giant(f, 4, "0 crush 11 5 2 10 **** 15 360 0 0|");
        dragon.Position = pc.Position + new Vector3(-2, 0, 0);
        Assert.Equal(0, ForkBigAttacks.Use(w, dragon, "crush"));         // Large: under MinSize 5
        dragon.Size = 5;
        dragon.Race = 3;
        Assert.Equal(0, ForkBigAttacks.Use(w, dragon, "crush"));         // not its race
        dragon.Race = 11;
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkBigAttacks.Classic, ForkBigAttacks.Use(w, dragon, "crush"));
    }

    // ----------------------------------------------------------------------------------------------- a look for each age

    static Creature Aged(ModuleTransitionTests.Fixture f, out World w, int dice)
    {
        var (session, _) = f.Join("Drake");
        w = f.Server.World;
        var pc = session.Creature!;
        Tables(w, ("fork_dragon", "   Race HD Age Str Dex Con Int Wis Cha Natural DR SR Caster Dice Faces BreathDC FearDC Appearance Scale|"
            + "0 6 4 0 0 0 0 0 0 0 3 0 0 0 2 4 13 0 200 40|1 6 13 3 6 0 2 2 0 2 12 5 0 0 8 4 18 0 201 100|2 6 16 4 8 0 4 4 2 4 15 5 17 1 10 4 21 19 **** 150|"));
        pc.Race = Race;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkDragons.DragonClass, Level = dice });
        return pc;
    }

    static float Scale(World w, Creature c) => c.VisualTransforms != null && c.VisualTransforms.TryGetValue((0, 10), out var t) ? t.ValueAt(w.Time) : 1f;

    [DataFact]
    public void ADragonLooksAsItsAgeSaysAndTheOldLookComesBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Aged(f, out var w, 2);
        var look = w.System<ForkDragonLook>();
        int own = pc.AppearanceType;
        look.Refresh(pc);
        Assert.Equal(200, pc.AppearanceType);
        Assert.Equal(0.4f, Scale(w, pc), 3);
        pc.Classes[0].Level = 13;
        look.Refresh(pc);
        Assert.Equal(201, pc.AppearanceType);
        Assert.Equal(1f, Scale(w, pc), 3);
        pc.AppearanceType = 5;                                           // a script, an item: laid over again
        look.Refresh(pc);
        Assert.Equal(201, pc.AppearanceType);
        pc.Classes[0].Level = 16;                                        // an age with no look of its own: the old one, the age's scale
        look.Refresh(pc);
        Assert.Equal(own, pc.AppearanceType);
        Assert.Equal(1.5f, Scale(w, pc), 3);
        Assert.DoesNotContain(ForkDragonLook.WasLocal, pc.Locals.Ints.Keys);
    }

    [DataFact]
    public void APolymorphedDragonKeepsTheShapeAndGetsItsLookBackAfterwards()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Aged(f, out var w, 13);
        var look = w.System<ForkDragonLook>();
        look.Refresh(pc);
        Assert.Equal(201, pc.AppearanceType);
        pc.PolymorphForm = new PolymorphState();
        pc.AppearanceType = 7;
        look.Refresh(pc);
        Assert.Equal(7, pc.AppearanceType);
        pc.PolymorphForm = null;
        pc.AppearanceType = 201;                                         // what ending a polymorph restores
        pc.Classes[0].Level = 2;                                         // and it grew meanwhile
        look.Refresh(pc);
        Assert.Equal(200, pc.AppearanceType);
        Assert.Equal(0.4f, Scale(w, pc), 3);
    }

    // ----------------------------------------------------------------------------------------------- the DR prerequisite

    [DataFact]
    public void AClassAsksForDamageReductionAndATrueDragonsAgeGivesIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = Aged(f, out var w, 2);
        var classes = w.Resources.TwoDA("classes");
        int cls = Enumerable.Range(0, classes.RowCount).First(r => classes.Get(r, "PreReqTable").Length > 0);
        Tables(w, (classes.Get(cls, "PreReqTable"), "   LABEL ReqType ReqParam1 ReqParam2|0 a DR 5 0|"));
        bool Refused() => ProgressionRules.PrerequisiteErrors(w, pc, cls).Any(e => e.Message.Contains("damage reduction 5/magic"));
        Assert.True(Refused());                                          // a wyrmling has none
        pc.Classes[0].Level = 13;                                        // a young dragon's 5/magic
        Assert.False(Refused());
        Assert.Equal(5, FeatGiftsReduction(w, pc));
    }

    static int FeatGiftsReduction(World w, Creature c) => ForkFeatGifts.Reduction(w, c, 0);
}
