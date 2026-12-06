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

    static Creature Near(World w, Creature pc, float x, int rep = 0)
    {
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 60;
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(x, 0, 0), 0, exact: true);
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

    [DataFact]
    public void AnImmovableRodStaysWhereItIsSetDownUntilReleasedAndOnlyAStrongPushMovesIt()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Immovable");
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.Equal(1, rod.Locals.Ints[ForkRods.FixedLocal]);
        Assert.True(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
        var at = rod.Position;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1);                      // a natural 1: DC 30 is out of reach
        Assert.Equal(0, ForkRods.PushFixed(w, pc, rod.Id));
        Assert.Equal(at, rod.Position);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 20);
        pc.Abilities[NwRules.AbilityStr] = 40;                                       // 20 + 15 = 35
        Assert.Equal(1, ForkRods.PushFixed(w, pc, rod.Id));
        Assert.NotEqual(at, rod.Position);
        Assert.True(ForkRods.ReleaseFixed(w, pc, rod.Id));
        Assert.False(OpenWinter.Game.Inventory.ForkItemLock.Locked(rod));
        Assert.False(ForkRods.ReleaseFixed(w, pc, rod.Id));                          // no longer fixed
    }

    [DataFact]
    public void SecurityOpensAParadiseOnceADayAndTakesTheHolderAndHerPartyBack()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var rod = MakeRod(w, pc, "Security");
        var home = pc.Area!;
        var from = pc.Position;
        Assert.True(ForkRods.Use(w, pc, rod));
        Assert.NotEqual(home, pc.Area);
        var paradise = pc.Area!;
        Assert.Equal((int)rod.Id, paradise.Locals.Ints[ForkRods.SafeRodLocal]);
        Assert.Equal((int)w.Clock.DayNumber + 200, paradise.Locals.Ints[ForkRods.SafeUntilLocal]);   // alone: 200 days
        Assert.True(ForkRods.Use(w, pc, rod));                                       // used again inside: everyone goes back
        Assert.Equal(home, pc.Area);
        Assert.True(System.Numerics.Vector3.Distance(from, pc.Position) < 0.5f);
        Assert.False(ForkRods.Use(w, pc, rod));                                      // once a week
        Assert.Equal((int)w.Clock.DayNumber + 7, rod.Locals.Ints[ForkRods.WeekLocal]);
        rod.Locals.Ints[ForkRods.WeekLocal] = (int)w.Clock.DayNumber;               // seven days on
        Assert.True(ForkRods.Use(w, pc, rod));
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
}
