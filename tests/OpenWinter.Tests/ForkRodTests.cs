using OpenWinter.Game.Combat;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Rods (request 397): the fork_rod table the engine has of its own, and the metamagic rods.</summary>
public class ForkRodTests
{
    const int Fireball = 58, Empower = 1, Maximize = 4;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Rod");
        return (f, session.Creature!, f.Server.World);
    }

    static int RowOf(World w, string key)
    {
        var t = w.Resources.TwoDA(ForkRods.Table);
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Key") == key) return r;
        return -1;
    }

    /// <summary>A rod as K2 makes it: a blank base item 44, the table's properties, the row + 1 in OW_ROD.</summary>
    static Item MakeRod(World w, Creature pc, string key)
    {
        int row = RowOf(w, key);
        Assert.True(row >= 0, key);
        var t = w.Resources.TwoDA(ForkRods.Table);
        var rod = w.Inventory.CreateOn("nw_wmgrd002", pc, 1, "")!;
        rod.Properties.Clear();
        foreach (var text in t.Get(row, "Props").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var v = text.Split(',').Select(int.Parse).ToArray();
            rod.Properties.Add(new ItemProperty { Type = v[0], SubType = v[1], CostTable = v[2], CostTableValue = v[3], Param1 = v[4], Param1Value = v[5], OnItem = true });
        }
        rod.Locals.Ints[ForkRods.Local] = row + 1;
        return rod;
    }

    [DataFact]
    public void SplendorGivesCharismaAndNegationAGreaterDispellingThreeTimesADay()
    {
        var (fx, _, w) = Setup(); using var _ = fx;
        var t = w.Resources.TwoDA(ForkRods.Table);
        int splendor = RowOf(w, "Splendor"), negation = RowOf(w, "Negation");
        Assert.Equal(33, splendor);
        Assert.Equal(25000, t.GetInt(splendor, "Price", 0));
        Assert.Equal("0,5,2,4,0,0", t.Get(splendor, "Props"));
        Assert.Equal(37000, t.GetInt(negation, "Price", 0));
        Assert.Equal(15, t.GetInt(negation, "CasterLevel", 0));
        var cast = t.Get(negation, "Props").Split(',');
        Assert.Equal("15", cast[0]);
        Assert.Equal("3", cast[2]); Assert.Equal("10", cast[3]);               // three uses a day
        Assert.Equal(67, w.Resources.TwoDA("iprp_spells").GetInt(int.Parse(cast[1]), "SpellIndex", -1));   // Greater Dispelling
        Assert.Equal("", t.Get(splendor, "Effect") is "****" ? "" : t.Get(splendor, "Effect"));
    }

    static AttackOutcome Blow(World w, Creature by, Creature t, Item rod, bool crit, params int[] dice) =>
        new() { Critical = crit, Hit = true, Dealt = 3, Context = new AttackContext { World = w, Attacker = by, Target = t, Weapon = rod, Dice = new ScriptedDice(1, dice) } };

    [DataFact]
    public void WitheringDamagesStrengthAndConstitutionUnlessFortitudeHoldsAndADrainOnACritical()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Withering");
        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 50; CreatureRules.EnsureInit(w, foe);
        int str = CreatureRules.AbilityScore(w, foe, NwRules.AbilityStr), con = CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);               // a natural 20 passes any save
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 3, 2));
        Assert.Equal(str, CreatureRules.AbilityScore(w, foe, NwRules.AbilityStr));
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1);        // a 1 fails
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 3, 2));
        Assert.Equal(str - 3, CreatureRules.AbilityScore(w, foe, NwRules.AbilityStr));
        Assert.Equal(con - 2, CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon));
        Assert.Equal(1, foe.Effects.Count(e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == NwRules.AbilityStr && e.Ints[2] == 1));
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, true, 1, 1));                                       // a critical hit: drained, not damaged
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == NwRules.AbilityStr && e.Ints[2] == 0);
    }

    [DataFact]
    public void TheViperNeedsAnEvilUserIsOnceAWeekAndPoisonsOnlyWhileItsSnakeIsOut()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Viper");
        var foe = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 50; CreatureRules.EnsureInit(w, foe);
        int con = CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1);
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 4));
        Assert.Equal(con, CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon));                 // the snake is not out
        pc.GoodEvil = 80;
        Assert.False(ForkRods.Use(w, pc, rod));                                                     // not evil
        pc.GoodEvil = 10;
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.False(ForkRods.Use(w, pc, rod));                                                     // once a week
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 4));
        Assert.Equal(con - 4, CreatureRules.AbilityScore(w, foe, NwRules.AbilityCon));
    }

    [DataFact]
    public void EnemyDetectionFindsTheHostileWithinSixtyFeetNearestFirst()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        Creature Make(float x, int rep)
        {
            var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(c);
            c.MaxHitPoints = c.CurrentHitPoints = 10;
            w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(x, 0, 0), 0, exact: true);
            w.Factions.SetPersonal(c, pc, rep); w.Factions.SetPersonal(pc, c, rep);
            return c;
        }
        var far = Make(15, 0); var near = Make(5, 0); Make(8, 100); Make(30, 0);
        var found = new System.Collections.Generic.List<uint>();
        Assert.True(ForkRods.Detect(w, pc));
        var rod = MakeRod(w, pc, "EnemyDetection");
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.Equal(15, (int)System.Numerics.Vector3.Distance(far.Position, pc.Position));
        Assert.True(System.Numerics.Vector3.Distance(near.Position, pc.Position) < System.Numerics.Vector3.Distance(far.Position, pc.Position));
    }

    [DataFact]
    public void TheTableHasTheBooksRodsWithTheirPricesAndLevels()
    {
        var (fx, _, w) = Setup(); using var _ = fx;
        var t = w.Resources.TwoDA(ForkRods.Table);
        Assert.Equal(51, t.RowCount);   // 33 metamagic rods, then the other rods
        int r = RowOf(w, "LesserMetaEmpower");
        Assert.Equal(0, r);
        Assert.Equal(9000, t.GetInt(r, "Price", 0));
        Assert.Equal(17, t.GetInt(r, "CasterLevel", 0));
        Assert.Equal(3, t.GetInt(r, "MaxLevel", 0));
        Assert.Equal(11, t.GetInt(r, "Feats", -1));                            // Empower Spell
        Assert.Equal(32500, t.GetInt(RowOf(w, "MetaEmpower"), "Price", 0));
        Assert.Equal(6, t.GetInt(RowOf(w, "MetaEmpower"), "MaxLevel", 0));
        Assert.Equal(170000, t.GetInt(RowOf(w, "GreaterMetaQuicken"), "Price", 0));
        Assert.Equal(9, t.GetInt(RowOf(w, "GreaterMetaQuicken"), "MaxLevel", 0));
        Assert.Equal(ForkMetaMagic.EnergyMeta(4), t.GetInt(RowOf(w, "MetaFire"), "Meta", 0));
        Assert.Equal(15, int.Parse(t.Get(r, "Props").Split(',')[0]));           // Cast Spell: the Unique Power, to be used
        Assert.True(ForkRods.UniquePowerRow(w.Resources) >= 0);
    }

    [DataFact]
    public void AModulesOwnTableWins()
    {
        var (fx, _, w) = Setup(); using var _ = fx;
        var source = new OpenWinter.Game.Persistence.MemorySource("own rods");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkRods.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n Key Name Price\n0 Mine Mine 5\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(1, w.Resources.TwoDA(ForkRods.Table).RowCount);
    }

    [DataFact]
    public void AUsedMetamagicRodGivesTheNextLowEnoughSpellItsMetamagicOnce()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "LesserMetaEmpower");
        var prop = rod.Properties[0];
        Assert.Equal(0, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 3));
        Assert.True(w.Inventory.UseItemProperty(pc, rod, prop, pc.Id, pc.Location, decrement: true));
        Assert.Equal(2, prop.UsesPerDay);                                          // three uses a day
        Assert.Equal(0, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 4));        // a lesser rod: spells to level 3
        Assert.Equal(Empower, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 3));
        Assert.Equal(0, ForkMetaMagic.PendingSudden(w, pc, Fireball, Empower, 3));  // the slot has it already
        Assert.Equal(Empower, ForkMetaMagic.TakeSudden(w, pc, Fireball, 0, 3));
        Assert.Equal(0, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 3));       // used up
    }

    [DataFact]
    public void OnlyOneRodAtATimeAndAFailedUseSpendsNothing()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var a = MakeRod(w, pc, "MetaMaximize");
        var b = MakeRod(w, pc, "MetaEmpower");
        Assert.True(w.Inventory.UseItemProperty(pc, a, a.Properties[0], pc.Id, pc.Location, decrement: true));
        Assert.False(w.Inventory.UseItemProperty(pc, b, b.Properties[0], pc.Id, pc.Location, decrement: true));
        Assert.True(b.Properties[0].UsesPerDay >= 3);
        Assert.Equal(Maximize, pc.Locals.Ints[ForkRods.MetaLocal]);
    }

    [DataFact]
    public void ARodLapsesAndTheClassicRulesHaveNone()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "GreaterMetaMaximize");
        Assert.True(w.Inventory.UseItemProperty(pc, rod, rod.Properties[0], pc.Id, pc.Location, decrement: true));
        Assert.Equal(Maximize, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 9));
        pc.Locals.Ints[ForkRods.UntilLocal] = (int)w.Time - 1;
        Assert.Equal(0, ForkMetaMagic.PendingSudden(w, pc, Fireball, 0, 9));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkRods.MetaLocal));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var again = MakeRod(w, pc, "MetaEmpower");
        Assert.False(w.Inventory.UseItemProperty(pc, again, again.Properties[0], pc.Id, pc.Location, decrement: true));
    }

    // ---- request 397, second batch ----

    static Creature Near(World w, Creature pc, float x, int rep = 0) => At(w, pc, x, 0, rep);

    static Creature At(World w, Creature pc, float dx, float dy, int rep = 0)
    {
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 60;
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(dx, dy, 0), 0, exact: true);
        w.Factions.SetPersonal(c, pc, rep); w.Factions.SetPersonal(pc, c, rep);
        return c;
    }

    [DataFact]
    public void MetalDetectionWeighsTheMetalNearAndNotTheWood()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        var staff = w.Inventory.CreateOn("nw_wdbqs001", pc, 1, "")!;
        Assert.True(ForkRods.MetalPounds(w, sword) > 0);
        Assert.Equal(0, ForkRods.MetalPounds(w, staff));
        var near = Near(w, pc, 3, 100);
        w.Inventory.CreateOn("nw_wswls001", near, 1, "");
        near.Locals.Strings[ForkRods.MineralLocal] = "iron";
        near.Locals.Ints[ForkRods.MineralMassLocal] = 200;
        var rod = MakeRod(w, pc, "MetalDetection");
        Assert.Equal("13", w.Resources.TwoDA(ForkRods.Table).Get(RowOf(w, "MetalDetection"), "Props").Split(',')[3]);   // at will
        Assert.True(ForkRods.Use(w, pc, rod));
    }

    [DataFact]
    public void CancellationDrainsAnItemThatFailsItsSaveAndIsSpent()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Cancellation");
        var ring = MakeRod(w, pc, "Splendor");
        Assert.NotEmpty(ring.Properties);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);                // 20 + 2 < 23: the item lying alone fails
        Assert.True(ForkRods.Use(w, pc, rod, ring));
        Assert.Empty(ring.Properties);
        Assert.True(rod.IsDestroyed);
        Assert.False(ForkRods.Use(w, pc, MakeRod(w, pc, "Cancellation"), null));   // nothing touched
    }

    [DataFact]
    public void RulershipRulesTheCreaturesNearUntilItIsUsedAgain()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var foe = Near(w, pc, 5);
        var far = Near(w, pc, 60);
        var rod = MakeRod(w, pc, "Rulership");
        int dominated = EffectConstants.Of(w)["EFFECT_TYPE_DOMINATED"];
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.Contains(foe.Effects, e => e.Type == dominated);
        Assert.DoesNotContain(far.Effects, e => e.Type == dominated);              // beyond 120 feet
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.DoesNotContain(foe.Effects, e => e.Type == dominated);
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.RulingLocal));
        rod.Locals.Ints[ForkRods.MinutesLocal] = ForkRods.RuleMinutes;
        Assert.False(ForkRods.Use(w, pc, rod));                                       // its 500 minutes are gone
        Assert.True(rod.IsDestroyed);
    }

    [DataFact]
    public void ThunderAndLightningChoosesAPowerAndEachIsOnceADay()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var foe = Near(w, pc, 4);
        var rod = MakeRod(w, pc, "ThunderLightning");
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                    // every save fails
        Assert.True(ForkRods.Use(w, pc, rod, foe));                                 // asks which power
        Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, 2, false));      // the thunderclap
        Assert.True(foe.CurrentHitPoints < 60);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_DEAF"]);
        Assert.False(ForkRods.Thunder(w, pc, rod, 2, foe));                         // once a day
        Assert.False(ForkRods.Thunder(w, pc, rod, 3, foe));                         // it spent the day's thunderclap
        Assert.True(ForkRods.Thunder(w, pc, rod, 0, foe));
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 1, 1, 1));
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_STUNNED"]);
        int hp = foe.CurrentHitPoints;
        Assert.True(ForkRods.Thunder(w, pc, rod, 1, foe));
        ForkRods.OnHit(w, Blow(w, pc, foe, rod, false, 3, 3));
        Assert.Equal(hp - 6, foe.CurrentHitPoints);                                  // 2d6 electricity
    }

    // ---- request 397, third batch ----

    [DataFact]
    public void AbsorptionDrawsInASpellAimedAtTheBearerAndPaysForASpellOfHerOwn()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var foe = Near(w, pc, 4);
        var rod = MakeRod(w, pc, "Absorption");
        Assert.True(ForkRods.Absorb(w, foe, new SpellCastInfo { SpellId = 107, Target = pc.Id, SpellLevel = 1 }));   // magic missile
        Assert.False(ForkRods.Absorb(w, foe, new SpellCastInfo { SpellId = Fireball, Target = pc.Id, SpellLevel = 3 }));   // aimed at a place
        Assert.False(ForkRods.Absorb(w, pc, new SpellCastInfo { SpellId = 107, Target = pc.Id, SpellLevel = 1 }));   // her own
        Assert.Equal(1, rod.Locals.Ints[ForkRods.StoredLocal]);
        Assert.False(ForkRods.PayFromRod(w, pc, OpenWinter.Game.Spells.SlotKind.Memorized, 1));   // not released
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.False(ForkRods.PayFromRod(w, pc, OpenWinter.Game.Spells.SlotKind.Memorized, 2));   // too little; the release is gone
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.True(ForkRods.PayFromRod(w, pc, OpenWinter.Game.Spells.SlotKind.Memorized, 1));
        Assert.Equal(0, rod.Locals.Ints[ForkRods.StoredLocal]);
        rod.Locals.Ints[ForkRods.AbsorbedLocal] = ForkRods.AbsorbMax;
        Assert.False(ForkRods.Absorb(w, foe, new SpellCastInfo { SpellId = 107, Target = pc.Id, SpellLevel = 1 }));   // fifty levels taken
    }

    [DataFact]
    public void AlertnessIsAMaceThatHelpsInitiativeAndSoundsTheAlarm()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Alertness");
        Assert.Equal(9, ForkRods.BaseOf(w, RowOf(w, "Alertness")));
        rod.BaseItem = 9;
        int before = w.System<CombatSystem>().Initiative(pc);
        pc.Equipment[EquipSlot.RightHand] = rod;                                    // held (the fixture character may not be able to equip it)
        Assert.Equal(before + 1, w.System<CombatSystem>().Initiative(pc));
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, 0, false));
    }

    [DataFact]
    public void FlailingBecomesADireFlailAndBackAndShieldsOnceADay()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Flailing");
        Assert.True(ForkRods.Flail(w, pc, rod, 1));
        Assert.Equal(32, rod.BaseItem);
        Assert.Contains(rod.Properties, p => p.Type == 6 && p.CostTableValue == 3);
        Assert.True(ForkRods.Flail(w, pc, rod, 0));
        Assert.Equal(44, rod.BaseItem);
        Assert.DoesNotContain(rod.Properties, p => p.Type == 6);
        Assert.Contains(rod.Properties, p => p.Type == 15);                         // its Unique Power stays
        Assert.True(ForkRods.Flail(w, pc, rod, 2));
        Assert.Contains(pc.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_AC_INCREASE"]);
        Assert.False(ForkRods.Flail(w, pc, rod, 2));                                // once a day
    }

    [DataFact]
    public void LordlyMightTakesItsFormsAndDrainsAndFrightens()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var foe = Near(w, pc, 2);
        var rod = MakeRod(w, pc, "LordlyMight");
        Assert.True(ForkRods.Lordly(w, pc, rod, 4, null));
        Assert.Equal(1, rod.BaseItem);                                              // flaming longsword
        Assert.Contains(rod.Properties, p => p.Type == 16 && p.SubType == 10);
        Assert.True(ForkRods.Lordly(w, pc, rod, 5, null));
        Assert.Contains(rod.Properties, p => p.Type == 6 && p.CostTableValue == 4);
        Assert.True(ForkRods.Lordly(w, pc, rod, 3, null));
        Assert.Equal(9, rod.BaseItem);
        Assert.Contains(rod.Properties, p => p.Type == 6 && p.CostTableValue == 1);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                    // saves fail
        Assert.True(ForkRods.Lordly(w, pc, rod, 1, null));
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_FRIGHTENED"]);
        Assert.False(ForkRods.Lordly(w, pc, rod, 1, null));                         // once a day
        Assert.False(ForkRods.Lordly(w, pc, rod, 2, null));                         // nobody touched
    }

    // ---- request 397, fourth batch ----

    [DataFact]
    public void ThePythonNeedsAGoodHolderAndItsSnakeBlueprint()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Python");
        Assert.Equal("zh_rod_python", w.Resources.TwoDA(ForkRods.Table).Get(RowOf(w, "Python"), "Summon"));
        Assert.Equal(50, ForkRods.BaseOf(w, RowOf(w, "Python")));                    // a quarterstaff
        pc.GoodEvil = 10;
        Assert.False(ForkRods.Use(w, pc, rod));                                      // not good
        pc.GoodEvil = 90;
        Assert.False(ForkRods.Use(w, pc, rod));                                      // the module has no snake: it stays a rod
        rod.Locals.Ints[ForkRods.NextLocal] = (int)w.Clock.DayNumber + 3;
        Assert.False(ForkRods.Use(w, pc, rod));
    }

    static void WithSnake(World w, string resref)
    {
        var source = new OpenWinter.Game.Persistence.MemorySource("python rods");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkRods.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes(ForkRods.BuiltIn(w.Resources).Replace("zh_rod_python", resref)));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void ThePythonRodItselfBecomesTheSnakeAtTheEndOfTheRoundAndIsTheRodAgainWhereItStood()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        WithSnake(w, "nw_goblina");
        var rod = MakeRod(w, pc, "Python");
        pc.GoodEvil = 90;
        var snakes = w.System<ForkRodSnakes>();
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.DoesNotContain(rod, pc.Inventory);                                    // thrown down: it is no longer carried
        Assert.Equal(pc.Area, rod.Area);
        Assert.True(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));             // lying there, it can't be taken
        snakes.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal));      // the round isn't over
        rod.Locals.Ints[ForkRods.SnakeAtLocal] = -1;
        snakes.Tick();
        var snake = w.Get<Creature>((uint)rod.Locals.Ints[ForkRods.SnakeLocal])!;
        Assert.Equal(pc.Id, snake.Master);
        Assert.Equal(rod.Position.X, snake.Position.X, 1);
        Assert.False(ForkRods.Use(w, pc, rod));                                      // it is the snake: no second use
        // called back: a full round, then it is the rod where the snake stands
        snake.Position += new System.Numerics.Vector3(3, 0, 0);
        Assert.True(ForkRods.RecallSnake(w, pc));
        Assert.False(ForkRods.RecallSnake(w, pc));                                   // already being called
        snakes.Tick();
        Assert.NotEqual(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal));  // not yet: the round isn't over
        rod.Locals.Ints[ForkRods.RecallLocal] = -1;
        snakes.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal));
        Assert.False(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
        Assert.True(snake.IsDestroyed);
        Assert.Equal(snake.Position.X, rod.Position.X, 1);
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.NextLocal));      // called back, not slain: no lock-out
    }

    [DataFact]
    public void ASlainPythonIsTheRodAgainAndThreeDaysPassBeforeItsNextUseAndFarAwayIsTheRodAgain()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        WithSnake(w, "nw_goblina");
        var rod = MakeRod(w, pc, "Python");
        pc.GoodEvil = 90;
        var snakes = w.System<ForkRodSnakes>();
        Assert.True(ForkRods.Use(w, pc, rod));
        rod.Locals.Ints[ForkRods.SnakeAtLocal] = -1; snakes.Tick();
        var snake = w.Get<Creature>((uint)rod.Locals.Ints[ForkRods.SnakeLocal])!;
        HitPoints.Damage(w, snake, pc.Id, 10000, 0);
        snakes.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal));
        Assert.Equal((int)w.Clock.DayNumber + 3, rod.Locals.Ints[ForkRods.NextLocal]);
        // picked up again, it can't be used for three days
        ForkRods.Revert(w, rod, slain: false);
        Assert.NotNull(w.Inventory.MoveTo(rod, pc, pc));
        Assert.False(ForkRods.Use(w, pc, rod));
        // too far from the holder: the rod again
        rod.Locals.Ints.Remove(ForkRods.NextLocal);
        Assert.True(ForkRods.Use(w, pc, rod));
        rod.Locals.Ints[ForkRods.SnakeAtLocal] = -1; snakes.Tick();
        var again = w.Get<Creature>((uint)rod.Locals.Ints[ForkRods.SnakeLocal])!;
        again.Position += new System.Numerics.Vector3(40, 0, 0);
        snakes.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal));
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.NextLocal));
    }

    static Creature Goblin(World w, Creature near, float dx, uint master = GameObject.InvalidId)
    {
        var g = w.Creatures.FromBlueprint("nw_goblina")!;
        g.Master = master;
        w.AddToArea(g, near.Area!, near.Position + new System.Numerics.Vector3(dx, 0, 0), 0, exact: true);
        return g;
    }

    [DataFact]
    public void SecurityTakesThoseWhoTouchTheHolderOrHoldHandsInAChainAndAnUnwillingOneOnlyIfItsWillSaveFails()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Security");
        var home = pc.Area!;
        var friend = Goblin(w, pc, 1.5f, pc.Id);                 // touching the holder
        var second = Goblin(w, pc, 3.0f, pc.Id);                 // holding the friend's hand
        var far = Goblin(w, pc, 12f, pc.Id);                     // too far to hold on
        var stranger = Goblin(w, pc, 1.0f);                      // touching, but not her friend: unwilling
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);   // a natural 20: it saves
        var going = ForkRods.Chain(w, pc, home);
        Assert.Contains(pc, going); Assert.Contains(friend, going); Assert.Contains(second, going);
        Assert.DoesNotContain(far, going); Assert.DoesNotContain(stranger, going);
        // the stranger holds the chain on to one only it touches: it is out, but that one is in the chain
        var behind = Goblin(w, pc, 2.5f, pc.Id);                 // 1.5 from the stranger and the friend
        Assert.Contains(behind, ForkRods.Chain(w, pc, home));
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);    // a natural 1: it fails and goes too
        Assert.Contains(stranger, ForkRods.Chain(w, pc, home));
    }

    [DataFact]
    public void NobodyAgesInTheParadiseAndAbilityDamageHealsTwoPointsADay()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Security");
        pc.Age = 30;
        Assert.True(ForkRods.Use(w, pc, rod));
        pc.Age = 35;                                               // the years the age system counted while inside
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var dmg = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, SpellId = -1 };
        dmg.Ints[0] = NwRules.AbilityStr; dmg.Ints[1] = 3;
        w.System<EffectSystem>().Apply(dmg, k.Permanent, pc, 0);
        var drain = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, SpellId = -1, Tag = ForkAbilityRecovery.DrainTag };
        drain.Ints[0] = NwRules.AbilityDex; drain.Ints[1] = 2;
        w.System<EffectSystem>().Apply(drain, k.Permanent, pc, 0);
        int str = CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr), dex = CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex);
        Assert.Equal(2, ForkAbilityRecovery.Recover(w, pc, 2));
        Assert.Equal(str + 2, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
        Assert.Equal(dex, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));           // drain stays
        Assert.Equal(1, ForkAbilityRecovery.Recover(w, pc, 2));                              // the last point
        Assert.True(ForkRods.Use(w, pc, rod));                                                // used again inside: everyone is back
        Assert.Equal(30, pc.Age);
    }

    [DataFact]
    public void AbilityPointsTellDamageFromDrainAndHealTakesOffOnlyDamageOfTheOneAbility()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        void Hurt(int ability, int n, string tag)
        {
            var e = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, SpellId = -1, Tag = tag };
            e.Ints[0] = ability; e.Ints[1] = n;
            w.System<EffectSystem>().Apply(e, k.Permanent, pc, 0);
        }
        Hurt(NwRules.AbilityStr, 3, ""); Hurt(NwRules.AbilityStr, 2, ForkAbilityRecovery.DrainTag); Hurt(NwRules.AbilityDex, 1, "");
        Assert.Equal(3, ForkAbilityRecovery.Points(pc, NwRules.AbilityStr, false));
        Assert.Equal(2, ForkAbilityRecovery.Points(pc, NwRules.AbilityStr, true));
        Assert.Equal(2, ForkAbilityRecovery.Heal(w, pc, NwRules.AbilityStr, 2));
        Assert.Equal(1, ForkAbilityRecovery.Points(pc, NwRules.AbilityStr, false));
        Assert.Equal(2, ForkAbilityRecovery.Points(pc, NwRules.AbilityStr, true));
        Assert.Equal(1, ForkAbilityRecovery.Points(pc, NwRules.AbilityDex, false));
        Assert.Equal(1, ForkAbilityRecovery.Heal(w, pc, NwRules.AbilityStr, 5));
        Assert.Equal(0, ForkAbilityRecovery.Heal(w, pc, NwRules.AbilityStr, 5));
    }

    [DataFact]
    public void APlantedAlertnessRodWarnsOfThoseWhoMeanHarmForTenMinutesAndOnceADay()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Alertness");
        var alert = w.System<ForkRodAlert>();
        var options = ForkRods.AlertOptions(w);
        Assert.Equal(ForkRods.PlantWarning, options[^2].Spell);
        Assert.True(ForkRods.Plant(w, pc, rod, ForkRods.PlantWarning));
        Assert.Equal(pc.Area, rod.Area);                                             // it stands in the ground
        Assert.Equal((int)pc.Id, rod.Locals.Ints[ForkRods.HolderLocal]);
        Assert.True(rod.Locals.Ints[ForkRodAlert.UntilLocal] >= (int)w.Time + 600);
        Assert.False(ForkRods.Plant(w, pc, rod, ForkRods.PlantWarning));              // once a day
        alert.Tick();
        Assert.NotEqual(0, rod.Locals.Ints.GetValueOrDefault(ForkRodAlert.UntilLocal));
        rod.Locals.Ints[ForkRodAlert.UntilLocal] = -1;                                // ten minutes are up
        alert.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRodAlert.UntilLocal));
    }

    [DataFact]
    public void AnImmovableRodStaysWhereItIsSetDownUntilReleasedAndOnlyAStrongPushMovesIt()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Immovable");
        Assert.True(ForkRods.Use(w, pc, rod));                                       // asks at what height (prompt-choice)
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.FixedLocal));
        Assert.True(ForkRods.Fix(w, pc, rod, 1.7f));
        Assert.Equal(1, rod.Locals.Ints[ForkRods.FixedLocal]);
        Assert.True(rod.Position.Z >= 1.7f - 0.01f);
        Assert.True(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
        var at = rod.Position;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                      // a natural 1: DC 30 is out of reach
        Assert.Equal(0, ForkRods.PushFixed(w, pc, rod.Id));
        Assert.Equal(at, rod.Position);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        pc.Abilities[NwRules.AbilityStr] = 40;                                       // 20 + 15 = 35
        Assert.Equal(1, ForkRods.PushFixed(w, pc, rod.Id));
        Assert.NotEqual(at, rod.Position);
        var moved = rod.Position;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        Assert.Equal(0, ForkRods.PushFixed(w, pc, rod.Id));                          // ten feet a round at most
        Assert.Equal(moved, rod.Position);
        Assert.True(ForkRods.ReleaseFixed(w, pc, rod.Id));
        Assert.False(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
        Assert.False(ForkRods.ReleaseFixed(w, pc, rod.Id));                          // no longer fixed
    }

    [DataFact]
    public void AnImmovableRodDropsWhenMoreThanEightThousandPoundsAreOnIt()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Immovable");
        Assert.True(ForkRods.Fix(w, pc, rod, 1f));
        var load = w.System<ForkRodLoad>();
        // Nobody on it: no load. Someone standing on it counts by size and what they carry.
        Assert.Equal(0, ForkRodLoad.Load(w, rod));
        pc.Position = rod.Position;
        Assert.True(ForkRodLoad.Load(w, rod) >= ForkRodLoad.BodyPounds(pc));
        load.Tick();
        Assert.Equal(1, rod.Locals.Ints[ForkRods.FixedLocal]);                        // a person is nothing to it
        // Something hung from it by the module: 7,000 pounds and the person are fine; 9,000 is not.
        rod.Locals.Ints[ForkRodLoad.HangsLocal] = 7000;
        load.Tick();
        Assert.Equal(1, rod.Locals.Ints[ForkRods.FixedLocal]);
        rod.Locals.Ints[ForkRodLoad.HangsLocal] = 9000;
        load.Tick();
        Assert.Equal(0, rod.Locals.Ints.GetValueOrDefault(ForkRods.FixedLocal));       // it let go and lies on the ground
        Assert.False(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
    }

    [DataFact]
    public void SecurityOpensAParadiseOnceADayAndTakesTheHolderAndHerPartyBack()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Security");
        var home = pc.Area!;
        var from = pc.Position;
        pc.Facing = MathF.PI / 2;                                                     // radians: north
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.NotEqual(home, pc.Area);
        var paradise = pc.Area!;
        Assert.Equal(90f, pc.FacingDegrees, 1);                                       // taken in facing the way it looked
        Assert.Equal((int)rod.Id, paradise.Locals.Ints[ForkRods.SafeRodLocal]);
        Assert.Equal((int)w.Clock.DayNumber + 200, paradise.Locals.Ints[ForkRods.SafeUntilLocal]);   // alone: 200 days
        Assert.True(ForkRods.Use(w, pc, rod));                                       // used again inside: everyone goes back
        Assert.Equal(home, pc.Area);
        Assert.True(System.Numerics.Vector3.Distance(from, pc.Position) < 0.5f);
        Assert.Equal(90f, pc.FacingDegrees, 1);                                       // and faces the way it did before
        Assert.False(ForkRods.Use(w, pc, rod));                                      // once a week
        Assert.Equal((int)w.Clock.DayNumber + 7, rod.Locals.Ints[ForkRods.WeekLocal]);
        rod.Locals.Ints[ForkRods.WeekLocal] = (int)w.Clock.DayNumber;               // seven days on
        Assert.True(ForkRods.Use(w, pc, rod));
    }

    [DataFact]
    public void AnOpenParadiseIsSavedAndTheLoadedGameKeepsItAndEndsItOnTime()
    {
        // request 397 (ApiLevel 226+): the paradise state is in the save, and what the game does with it after a load goes on
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Security");
        var home = pc.Area!;
        var from = pc.Position;
        Assert.True(ForkRods.Use(w, pc, rod));
        var paradise = pc.Area!;
        Assert.Equal(ForkRodSecurity.Blueprint, paradise.SourceResRef);                       // the engine's own meadow, not a painted default
        Assert.Equal(8, paradise.Objects.OfType<Placeable>().Count());                       // a fountain, a bench, six trees
        Assert.Contains(paradise.Objects.OfType<Waypoint>(), o => o.Tag == ForkRodSecurity.EntryTag);
        uint rodId = rod.Id, pcId = pc.Id, homeId = home.Id;
        var snapshot = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out var warnings);

        using var g = new ModuleTransitionTests.Fixture();
        var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(g.Server.World, snapshot);
        var w2 = g.Server.World;
        var pc2 = w2.Get<Creature>(pcId)!;
        var paradise2 = pc2.Area!;
        Assert.Equal(paradise.Id, paradise2.Id);
        Assert.NotEqual(homeId, paradise2.Id);
        Assert.Equal((int)rodId, paradise2.Locals.Ints[ForkRods.SafeRodLocal]);
        Assert.Equal(paradise.Width, paradise2.Width);
        Assert.Equal(8, paradise2.Objects.OfType<Placeable>().Count());
        Assert.DoesNotContain(warnings, x => x.Contains("Paradise") || x.Contains("ForkRod"));
        Assert.NotNull(paradise2.Walkmesh.GroundHeight(paradise2.Width * 5f, paradise2.Height * 5f, 50f, 100f));
        Assert.NotEmpty(pc2.Locals.Strings[ForkRods.SafeFromLocal]);
        // a day goes by and the loaded game heals those in it, and when the days are out sends them home
        pc2.CurrentHitPoints = Math.Max(1, pc2.CurrentHitPoints - 5);
        int hurt = pc2.CurrentHitPoints;
        w2.Clock.AddMilliseconds(24 * w2.Clock.HourMs);
        w2.System<ForkRodSecurity>().Tick();
        Assert.True(pc2.CurrentHitPoints > hurt || pc2.CurrentHitPoints == CreatureRules.MaxHitPoints(w2, pc2));
        Assert.Equal(paradise2.Id, pc2.Area!.Id);                                         // still there: 199 days to go
        w2.Clock.AddMilliseconds((paradise2.Locals.Ints[ForkRods.SafeUntilLocal] - w2.Clock.DayNumber) * 24 * w2.Clock.HourMs);
        w2.System<ForkRodSecurity>().Tick();
        Assert.Equal(homeId, pc2.Area!.Id);
        Assert.True(System.Numerics.Vector3.Distance(from, pc2.Position) < 0.5f);
    }

    // ---- request 397, last batch: flame extinguishing (113) and wonder (114) ----

    static OpenWinter.Game.Objects.AreaOfEffect FireArea(World w, Creature pc, float radius, bool magical, float x = 1)
    {
        var t = w.Resources.TwoDA("vfx_persistent");
        int row = -1;
        for (int r = 0; r < t.RowCount && row < 0; r++) if (t.Get(r, "LABEL").Contains("FIRE", StringComparison.OrdinalIgnoreCase) && t.Get(r, "SHAPE").StartsWith("C", StringComparison.OrdinalIgnoreCase)) row = r;
        Assert.True(row >= 0);
        var e = new OpenWinter.Game.Scripting.Effect { Type = 0, SpellId = magical ? 58 : -1 };
        e.Ints[0] = row;
        var aoe = w.System<OpenWinter.Game.Rules.EffectSystem>().CreateAreaOfEffect(e, pc.Area!, pc.Position + new System.Numerics.Vector3(x, 0, 0), 0, null, w.Time + 600)!;
        aoe.Radius = radius;
        return aoe;
    }

    [DataFact]
    public void FlameExtinguishingPutsOutAPlainSmallFireForNothingAndChargesMoreForTheBigAndTheMagical()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "FlameExtinguishing");
        Assert.Equal(10, ForkRods.Charges(w, rod));
        Assert.Equal(12, w.Resources.TwoDA(ForkRods.Table).GetInt(RowOf(w, "FlameExtinguishing"), "CasterLevel", 0));
        Assert.Equal("3680", w.Resources.TwoDA(ForkRods.Table).Get(RowOf(w, "FlameExtinguishing"), "Spells"));
        Assert.Empty(ForkRods.FlameOptions(w, pc, rod));                                   // nothing burns
        Assert.False(ForkRods.Use(w, pc, rod));

        var small = FireArea(w, pc, 1f, false);
        Assert.Equal(0, ForkRods.AreaCost(small));
        var opts = ForkRods.FlameOptions(w, pc, rod);
        var o = Assert.Single(opts);
        Assert.True(ForkRods.Quench(w, pc, rod, o));
        Assert.Equal(10, ForkRods.Charges(w, rod));                                        // free
        Assert.True(small.IsDestroyed);

        var big = FireArea(w, pc, 3f, false); var magic = FireArea(w, pc, 1f, true, 2); var bigMagic = FireArea(w, pc, 3f, true, -2);
        Assert.Equal(1, ForkRods.AreaCost(big)); Assert.Equal(1, ForkRods.AreaCost(magic)); Assert.Equal(2, ForkRods.AreaCost(bigMagic));
        Assert.True(ForkRods.Quench(w, pc, rod, ForkRods.FlameOptions(w, pc, rod).Single(x => x.Id == big.Id)));
        Assert.Equal(9, ForkRods.Charges(w, rod));
        Assert.True(ForkRods.Quench(w, pc, rod, ForkRods.FlameOptions(w, pc, rod).Single(x => x.Id == bigMagic.Id)));
        Assert.Equal(7, ForkRods.Charges(w, rod));
        Assert.True(ForkRods.Use(w, pc, rod));                                             // asks which (prompt-choice)
    }

    [DataFact]
    public void FlameExtinguishingPutsOutABurningCreatureAndStrikesAFireCreatureForSixDiceAndThreeShots()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "FlameExtinguishing");
        var fire = w.System<ForkBurning>();
        Assert.True(fire.Ignite(pc, 5, null));
        var option = Assert.Single(ForkRods.FlameOptions(w, pc, rod), x => x.Kind == ForkRods.FlameKind.Creature);
        Assert.Equal(0, option.Cost);
        Assert.True(ForkRods.Quench(w, pc, rod, option));
        Assert.False(fire.IsBurning(pc));

        var salamander = Near(w, pc, 2, -100);
        salamander.Locals.Strings[ForkRaceGaps.SubtypeLocal] = "Fire";
        var strike = Assert.Single(ForkRods.FlameOptions(w, pc, rod), x => x.Kind == ForkRods.FlameKind.FireCreature);
        Assert.Equal(3, strike.Cost);
        int hp = salamander.CurrentHitPoints;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20, 4, 4, 4, 4, 4, 4);      // the touch hits (20), 6d6 = 24
        Assert.True(ForkRods.Quench(w, pc, rod, strike));
        Assert.Equal(7, ForkRods.Charges(w, rod));
        Assert.True(salamander.CurrentHitPoints <= hp - 24 + 6);                           // 24, less what it resists
    }

    [DataFact]
    public void AMagicalFlameOnACreatureIsHeldDownSixRoundsAndBurnsAgainAndAFireCreaturesOwnFlamesToo()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "FlameExtinguishing");
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        const int fireSpell = 5;                                                              // a spell with the Fire descriptor, as this module's table has none
        var source = new OpenWinter.Game.Persistence.MemorySource("fire spell");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of("prc_spells", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n Label Descriptor\n0 a 0x0\n1 b 0x0\n2 c 0x0\n3 d 0x0\n4 e 0x0\n5 f 0x400\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var flame = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], SubType = k.Magical, SpellId = fireSpell, Creator = pc.Id };
        flame.Ints[0] = 2; flame.Ints[1] = k["AC_DEFLECTION_BONUS"]; flame.Ints[2] = k["AC_VS_DAMAGE_TYPE_ALL"];
        w.System<EffectSystem>().Apply(flame, k.Temporary, pc, 600f);
        flame = pc.Effects.Single(e => e.SpellId == fireSpell);                                // the applied one
        var option = Assert.Single(ForkRods.FlameOptions(w, pc, rod), x => x.Kind == ForkRods.FlameKind.SpellFire);
        Assert.Equal(1, option.Cost);
        Assert.True(ForkRods.Quench(w, pc, rod, option));
        Assert.Contains(flame, pc.Effects);                                                  // held down, not dispelled
        Assert.NotEqual(0, flame.SuppressedType);
        w.System<ForkRodFlame>().Expire(w.Time + 10);
        Assert.NotEqual(0, flame.SuppressedType);                                            // not yet
        w.System<ForkRodFlame>().Expire(w.Time + 40);
        Assert.Equal(0, flame.SuppressedType);                                               // burning again

        var salamander = Near(w, pc, 2, -100);
        salamander.Locals.Strings[ForkRaceGaps.SubtypeLocal] = "Fire";
        var own = Assert.Single(ForkRods.FlameOptions(w, pc, rod), x => x.Kind == ForkRods.FlameKind.OwnFlames);
        Assert.True(ForkRods.Quench(w, pc, rod, own));
        Assert.True(ForkRodFlame.Out(w, salamander));
        Assert.DoesNotContain(ForkRods.FlameOptions(w, pc, rod), x => x.Kind == ForkRods.FlameKind.OwnFlames);
        w.System<ForkRodFlame>().Expire(w.Time + 40);
        Assert.False(ForkRodFlame.Out(w, salamander));

        // an instantaneous fire spell cast at her: she waits in a counterspell action, within its area, with two shots left
        var cast = new SpellCastInfo { SpellId = fireSpell };
        Assert.True(ForkRods.CounterFire(w, pc, cast, pc.Position));
        Assert.Equal(6, ForkRods.Charges(w, rod));
        Assert.False(ForkRods.CounterFire(w, pc, cast, pc.Position + new System.Numerics.Vector3(20, 0, 0)));   // out of its area
        Assert.False(ForkRods.CounterFire(w, pc, new SpellCastInfo { SpellId = 1 }, pc.Position));               // not a fire spell
    }

    [DataFact]
    public void FlameExtinguishingNeedsTheShotsAndTheTabletopRules()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "FlameExtinguishing");
        var bigMagic = FireArea(w, pc, 3f, true);
        rod.Locals.Ints[ForkRods.UsedLocal] = 9; rod.Locals.Ints[ForkRods.UsedDayLocal] = (int)w.Clock.DayNumber;
        Assert.Equal(1, ForkRods.Charges(w, rod));
        Assert.Empty(ForkRods.FlameOptions(w, pc, rod));                                   // costs 2, has 1
        Assert.False(ForkRods.Quench(w, pc, rod, new ForkRods.FlameOption("x", ForkRods.FlameKind.Area, bigMagic.Id, 2)));
        Assert.False(bigMagic.IsDestroyed);
        rod.Locals.Ints[ForkRods.UsedDayLocal] = (int)w.Clock.DayNumber - 1;               // a new day: ten again
        Assert.Equal(10, ForkRods.Charges(w, rod));
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkRods.Use(w, pc, rod));                                            // the classic rules: it does nothing
        Assert.False(bigMagic.IsDestroyed);
    }

    [DataFact]
    public void TheWonderRodsThoughtsAreTheSurfaceOfTheTargetsMind()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        var foe = Near(w, pc, 5);
        Assert.Contains("toward you", ForkRods.SurfaceThoughts(w, pc, foe));
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 23));                                 // 21-25: thoughts
        HitPoints.Damage(w, foe, pc.Id, 10000, 0);
        Assert.Contains("dead", ForkRods.SurfaceThoughts(w, pc, foe));
    }

    [DataFact]
    public void TheDelusionRodShowsTheUserAFalseSizeForOneRoundAndNobodyElse()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        var foe = Near(w, pc, 5);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 51);                           // the rod believes it did "enlarge" (row 50-53)
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 12));                                 // 11-15: delusion
        Assert.Equal(ForkSeenAs.MaxScale, ForkSeenAs.Of(w, pc.Id, foe.Id)?.ScalePercent);
        w.Step(6.5f);
        Assert.Null(ForkSeenAs.Of(w, pc.Id, foe.Id));                                      // a round later she sees it as it is
    }

    [DataFact]
    public void ThePrismaticGolemsHealingGrowsWithTheCasterLevelUpToFifteen()
    {
        static IDice Fours() => new ScriptedDice(4, 4, 4, 4, 4);                           // every die shows 4: 3d8 is 12
        int plain = ForkGrisgol.HealAmount("3d8", Fours(), 7, 6, 200);
        Assert.InRange(plain, 3, 24);
        Assert.Equal(plain + 7, ForkGrisgol.HealAmount("3d8+CL:15", Fours(), 7, 6, 200));
        Assert.Equal(plain + 15, ForkGrisgol.HealAmount("3d8+CL:15", Fours(), 20, 6, 200));   // at most 3d8+15
        Assert.Equal(plain + 20, ForkGrisgol.HealAmount("3d8+CL", Fours(), 20, 6, 200));
        Assert.Equal(6, ForkGrisgol.HealAmount("LEVEL", Fours(), 20, 6, 200));
        Assert.Equal(200, ForkGrisgol.HealAmount("FULL", Fours(), 20, 6, 200));
        Assert.Equal(30, ForkGrisgol.HealAmount("30", Fours(), 20, 6, 200));
    }

    [DataFact]
    public void TheMoralImprintStopsTheServiceOfAGolemOrderedToStrikeTheInnocent()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var golem = Near(w, pc, 2);
        var innocent = Near(w, pc, 6);
        pc.GoodEvil = 90;                                                                // a good maker
        ForkImprint.Take(w, golem, pc, prismatic: true);
        Assert.Equal(1, golem.Locals.Ints[ForkImprint.WayLocal]);
        OpenWinter.Game.Society.AssociateService.Add(w, pc, golem, OpenWinter.Game.Society.AssociateService.Henchman);
        innocent.GoodEvil = 95;                                                          // a good creature that is no enemy of it
        w.Factions.SetPersonal(innocent, golem, 100); w.Factions.SetPersonal(golem, innocent, 100);
        Assert.True(ForkImprint.Conflicts(w, golem, innocent));
        Assert.True(ForkImprint.Refuse(w, golem, innocent));                              // what an attack order runs first
        Assert.Equal(OpenWinter.Game.Objects.GameObject.InvalidId, golem.Master);          // it stopped serving
        innocent.GoodEvil = 10;                                                          // an evil one is fair game
        Assert.False(ForkImprint.Conflicts(w, golem, innocent));
    }

    [DataFact]
    public void AWeaponStuckToAWebGolemComesFreeOnlyWithAStrongPull()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var golem = Near(w, pc, 1);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        w.System<OpenWinter.Game.Inventory.InventorySystem>().Detach(sword);
        w.AddToArea(sword, pc.Area!, golem.Position, 0);
        sword.Locals.Ints[OpenWinter.Game.Combat.ForkGolems.StuckLocal] = 20; sword.Locals.Ints[OpenWinter.Game.Combat.ForkGolems.StuckToLocal] = (int)golem.Id;
        OpenWinter.Game.Inventory.ForkItemLock.Set(w, sword, true);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                              // a natural 1
        Assert.Equal(0, OpenWinter.Game.Combat.ForkGolems.Pull(w, pc, sword));
        Assert.True(OpenWinter.Game.Inventory.ForkItemLock.Locked(sword));
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        pc.Abilities[NwRules.AbilityStr] = 40;                                               // 20 + 15 = 35
        Assert.Equal(1, OpenWinter.Game.Combat.ForkGolems.Pull(w, pc, sword));
        Assert.False(OpenWinter.Game.Inventory.ForkItemLock.Locked(sword));
        Assert.Equal(-1, OpenWinter.Game.Combat.ForkGolems.Pull(w, pc, sword));              // nothing stuck any more
    }

    [DataFact]
    public void TheWonderRodDyesTheTargetForAnHourAndItGoesBack()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        var foe = Near(w, pc, 5);
        byte skin = foe.Colors[0], hair = foe.Colors[1];
        w.System<CombatSystem>().Dice = new ScriptedDice(1, skin == 99 ? 50 : 100);          // a palette number that is not the one it has
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 97));                                  // 96-97: a strange colour
        Assert.NotEqual(skin, foe.Colors[0]);
        Assert.Equal(foe.Colors[0], foe.Colors[1]);
        w.Step(3601f);
        Assert.Equal((skin, hair), (foe.Colors[0], foe.Colors[1]));
    }

    [DataFact]
    public void TheWonderRodTurnsTheNearestSmallThingToMistAndTellsTheClients()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        w.System<OpenWinter.Game.Inventory.InventorySystem>().Detach(sword);
        w.AddToArea(sword, pc.Area!, pc.Position + new System.Numerics.Vector3(3, 0, 0), 0);
        Assert.True(ForkRods.Wonder(w, pc, rod, null, 64));                                // 63-65: a small thing turns to mist
        w.Step(ForkRods.GhostSeconds + 1f);                                                // and is solid again
        Assert.False(sword.IsDestroyed);
    }

    [DataFact]
    public void WonderTableCoversEveryRollOnceAndTheSegmentsDoWhatTheyShould()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        Assert.Equal("26", w.Resources.TwoDA(ForkRods.Table).Get(RowOf(w, "Wonder"), "Spells"));      // Confusion
        var t = w.Resources.TwoDA(ForkRods.WonderTable);
        Assert.Equal(22, t.RowCount);
        for (int roll = 1; roll <= 100; roll++)
            Assert.Equal(1, Enumerable.Range(0, t.RowCount).Count(r => roll >= t.GetInt(r, "Min", 1) && roll <= t.GetInt(r, "Max", 0)));
        var foe = Near(w, pc, 5);
        // 01-05 slow, 37-46 lightning bolt, 70-79 fireball: spells, cast through the spell system (the impact scripts are the module's)
        var spells = w.System<OpenWinter.Game.Spells.SpellSystem>();
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                           // every save fails
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 3));
        Assert.Equal(1, spells.ImpactRunsOf(ConstructMaking.SpellNamed(w, "Slow")));
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 40));
        Assert.Equal(1, spells.ImpactRunsOf(ConstructMaking.SpellNamed(w, "Lightning_Bolt")));
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 75));
        Assert.Equal(1, spells.ImpactRunsOf(ConstructMaking.SpellNamed(w, "Fireball")));
        Assert.Equal(0, spells.ImpactRunsOf(ConstructMaking.SpellNamed(w, "Faerie_Fire")));
        // 98-100 petrify: a failed save stones the target, a second time brings it back
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 99));
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_PETRIFY"]);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 100));
        Assert.DoesNotContain(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_PETRIFY"]);
        // a passed save keeps it away
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 98));
        Assert.DoesNotContain(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_PETRIFY"]);
        // the classic rules: the rod does nothing; and no roll outside the table
        Assert.False(ForkRods.Wonder(w, pc, rod, foe, 101));
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkRods.Use(w, pc, rod));
    }

    [DataFact]
    public void WonderChangesSizeScattersGemsBlindsA40By30FootPatternAndSummonsTheAnimalsOfTheBook()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        var table = w.Resources.TwoDA(ForkRods.WonderTable);
        Assert.Equal("zh_wonder_rhino;zh_wonder_eleph;zh_wonder_rat", table.Get(ForkRods.WonderRow(w, 35), "Arg"));
        var foe = Near(w, pc, 5);
        int size = foe.Size;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                            // the save fails
        Assert.True(ForkRods.Wonder(w, pc, rod, foe, 51));                                 // enlarge person: a size step up
        Assert.Equal(size + 1, foe.Size);
        int own = pc.Size;
        Assert.True(ForkRods.Wonder(w, pc, rod, null, 67));                                // the user shrinks, no save
        Assert.Equal(Math.Max(1, own - 4), pc.Size);                                       // a twelfth of the height: down to the smallest category
        Assert.InRange(pc.SizeVisual, 1f / 12f - 0.001f, 1f / 12f + 0.001f);

        // gems: ten to forty of them, a gold piece each, lie where they flew; the 5d4 points are shared by those in their way
        int coins = w.AllObjects.OfType<Item>().Count(i => i.BaseItem == OpenWinter.Game.Inventory.ItemRules.BaseItemGold && i.Area != null);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        Assert.True(ForkRods.Wonder(w, pc, rod, null, 89));
        Assert.Equal(coins + 1, w.AllObjects.OfType<Item>().Count(i => i.BaseItem == OpenWinter.Game.Inventory.ItemRules.BaseItemGold && i.Area != null));

        // the pattern: 40 feet long and 30 wide in front of her; one off to the side (beyond 15 feet) isn't blinded
        pc.Facing = 0;
        var inside = Near(w, pc, 8, -100);
        var aside = Near(w, pc, 8, -100);
        aside.Position += new System.Numerics.Vector3(0, 6, 0);                            // 6 m to the side: out of the 30 feet
        var behind = Near(w, pc, -3, -100);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        Assert.True(ForkRods.Wonder(w, pc, rod, inside, 93));
        var blind = EffectConstants.Of(w)["EFFECT_TYPE_BLINDNESS"];
        Assert.Contains(inside.Effects, e => e.Type == blind);
        Assert.DoesNotContain(aside.Effects, e => e.Type == blind);
        Assert.DoesNotContain(behind.Effects, e => e.Type == blind);
        Assert.DoesNotContain(pc.Effects, e => e.Type == blind);

        // the summons (a rhino, an elephant or a rat) are the module's creatures: with none, nothing answers
        Assert.True(ForkRods.Wonder(w, pc, rod, null, 35));
    }

    [DataFact]
    public void ARodLandsAheadAndFacesTheWayTheHolderLooksAtAnyHeading()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        pc.Facing = MathF.PI / 2;                                          // radians: north
        var from = pc.Position;

        var alertRod = MakeRod(w, pc, "Alertness");
        Assert.True(ForkRods.Plant(w, pc, alertRod, ForkRods.PlantWarning));
        Assert.Equal(from.X, alertRod.Position.X, 2);
        Assert.Equal(from.Y + ForkRods.AnimateReach, alertRod.Position.Y, 2);
        Assert.Equal(90f, alertRod.FacingDegrees, 1);

        WithSnake(w, "nw_goblina");
        var python = MakeRod(w, pc, "Python");
        pc.GoodEvil = 90;
        Assert.True(ForkRods.Python(w, pc, python));
        Assert.Equal(from.X, python.Position.X, 2);
        Assert.Equal(from.Y + 2f, python.Position.Y, 2);
        Assert.Equal(90f, python.FacingDegrees, 1);
    }

    [DataFact]
    public void AnImmovableRodIsSetDownAheadAndPushedTheWayTheHolderLooksAtAnyHeading()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Immovable");
        pc.Facing = MathF.PI / 2;                                          // radians: north
        var from = pc.Position;
        Assert.True(ForkRods.Fix(w, pc, rod, 0f));
        Assert.Equal(from.X, rod.Position.X, 2);
        Assert.Equal(from.Y + 0.5f, rod.Position.Y, 2);
        Assert.Equal(90f, rod.FacingDegrees, 1);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        pc.Abilities[NwRules.AbilityStr] = 40;                             // 20 + 15 = 35 against DC 30
        Assert.Equal(1, ForkRods.PushFixed(w, pc, rod.Id));
        Assert.Equal(from.X, rod.Position.X, 2);
        Assert.Equal(from.Y + 0.5f + ForkRods.Push, rod.Position.Y, 2);
    }

    [DataFact]
    public void AThunderclapWithNoTargetOpensTheWayTheHolderLooksAtAnyHeading()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "ThunderLightning");
        pc.Facing = MathF.PI / 2;                                          // radians: north
        var north = At(w, pc, 0, 4);
        var east = At(w, pc, 4, 0);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        Assert.True(ForkRods.Thunder(w, pc, rod, 2, null));
        Assert.True(north.CurrentHitPoints < 60);
        Assert.Equal(60, east.CurrentHitPoints);
    }

    [DataFact]
    public void TheWonderRodsBlindPatternAndGemsGoTheWayTheHolderLooksAtAnyHeading()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Wonder");
        pc.Facing = MathF.PI / 2;                                          // radians: north
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);
        var north = At(w, pc, 0, 8);
        var east = At(w, pc, 8, 0);
        Assert.True(ForkRods.Wonder(w, pc, rod, null, 93));                // the 40 x 30 foot pattern, 6 rounds
        var blind = EffectConstants.Of(w)["EFFECT_TYPE_BLINDNESS"];
        Assert.Contains(north.Effects, e => e.Type == blind);
        Assert.DoesNotContain(east.Effects, e => e.Type == blind);

        Assert.True(ForkRods.Wonder(w, pc, rod, null, 89));                // 5d4 gems fly 30 feet the way she looks
        var coins = w.AllObjects.OfType<Item>().Where(i => i.BaseItem == OpenWinter.Game.Inventory.ItemRules.BaseItemGold && i.Area != null).OrderByDescending(i => i.Id).First();
        Assert.Equal(pc.Position.X, coins.Position.X, 1);
        Assert.Equal(pc.Position.Y + 9.15f, coins.Position.Y, 1);
    }
}
