using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 393: the small combat, skill and misc interfaces of the fourth variant batch (E-numbers as in the effect list).</summary>
public class ForkMiscApi393Tests
{
    const int Longsword = 1;

    static void Table(Scene s, string name, string text)
    {
        var source = new MemorySource("test " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
    }

    static void Swing(Scene s, Creature foe)
    {
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 80).ToArray());
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 80 && foe.CurrentHitPoints == foe.MaxHitPoints; i++) s.F.Server.Tick(.1f);
        Assert.True(foe.CurrentHitPoints < foe.MaxHitPoints);
    }

    // ------------------------------------------------------------------ E59

    [DataFact]
    public void AFeatPutsAConditionOnATargetThatFailsTheSave()
    {
        using var s = new Scene();
        Table(s, "fork_onhit", "   Feat Effect Save SaveType DC Rounds Chance Melee\n0  9500 NAUSEATED 1 0 99 2 **** ****\n1  9501 SHAKEN 3 0 0 3 **** ****\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        var foe = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(9500);                                                              // Fortitude against DC 99: fails
        s.Pc.Feats.Add(9501);                                                              // Will against DC 0: passes
        Swing(s, foe);
        Assert.Contains(foe.Effects, e => e.Tag == CombatSystem.NauseatedTag);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == ForkClassRules.ShakenTag);
    }

    [DataFact]
    public void AnArmedRowNeedsTheDeclaredBlowAndASavedTargetGetsTheOnSaveCondition()
    {
        using var s = new Scene();
        Table(s, "fork_onhit", "   Feat Effect Save SaveType DC Rounds Chance Melee Armed OnSave\n0  9500 NAUSEATED 1 0 0 2 **** **** OW_ARMED SHAKEN\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        var foe = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(9500);
        s.Pc.Locals.Ints["OW_ARMED"] = 0;
        Swing(s, foe);
        Assert.Empty(foe.Effects.Where(e => e.Tag == CombatSystem.NauseatedTag || e.Tag == ForkClassRules.ShakenTag));   // not declared: nothing
        foe.CurrentHitPoints = foe.MaxHitPoints;
        s.Pc.Locals.Ints["OW_ARMED"] = 1;
        Swing(s, foe);
        Assert.Contains(foe.Effects, e => e.Tag == ForkClassRules.ShakenTag);      // DC 0: the save holds, the OnSave condition goes on
        Assert.DoesNotContain(foe.Effects, e => e.Tag == CombatSystem.NauseatedTag);
        Assert.Equal(0, s.Pc.Locals.Ints["OW_ARMED"]);                              // the declaration is used up
    }

    [DataFact]
    public void AConditionFromAFeatIsNotPutOnUnderTheClassicRules()
    {
        using var s = new Scene();
        s.Classic();
        Table(s, "fork_onhit", "   Feat Effect Save SaveType DC Rounds Chance Melee\n0  9500 NAUSEATED 1 0 99 2 **** ****\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        var foe = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(9500);
        Swing(s, foe);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == CombatSystem.NauseatedTag);
    }

    // ------------------------------------------------------------------ E19

    [DataFact]
    public void ExtraAttackAddsAttacksToTheRoundUnderTheTabletopRulesOnly()
    {
        using var s = new Scene();
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int plain = rules.PlanRound(s.Pc).Count;
        s.Pc.Locals.Ints[CreatureCombatRules.ExtraAttackLocal] = 2;
        Assert.Equal(plain + 2, rules.PlanRound(s.Pc).Count);
        Assert.Equal(2, rules.PlanRound(s.Pc).Count(p => p.Extra));
        s.Classic();
        Assert.Equal(plain, rules.PlanRound(s.Pc).Count);
    }

    // ------------------------------------------------------------------ E23

    sealed class HighDice : IDice { public int Roll(int sides) => sides; }

    [DataFact]
    public void PrecisionDiceTakeCombinedConditionsAndOptionalEnergy()
    {
        using var s = new Scene();
        Table(s, "fork_precision", "   Feat Dice Cond Energy\n0  9504 1d6 Melee,VsAttacker ****\n1  9505 2d6 Unarmed,Align:Evil Fire\n");
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var a = rules.Context(s.Pc, foe, sword, false, new HighDice());
        s.Pc.Feats.Add(9504); s.Pc.Feats.Add(9505);
        Assert.Empty(ForkPrecision.Dice(s.W, (CreatureCombatRules)rules, a));                                 // the foe has not struck at me, the blow is armed
        Assert.True(ForkBonuses.BlowMeets(s.W, "Melee", a));
        Assert.False(ForkBonuses.BlowMeets(s.W, "Unarmed", a));
        Assert.False(ForkBonuses.BlowMeets(s.W, "VsAttacker", a));
    }

    [DataFact]
    public void PrecisionDiceAreRolledOnceOnACriticalAndNotAgainstWhatCannotBeStruckPrecisely()
    {
        using var s = new Scene();
        Table(s, "fork_precision", "   Feat Dice Cond\n0  9502 2d6 Melee\n1  9503 3d6 Sneak\n");
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var foe = s.Foe(1.2f, 0);
        DamageRoll Hit(bool critical) => s.Combat.Rules.Damage(s.Combat.Rules.Context(s.Pc, foe, sword, false, new HighDice()), critical);
        int plain = Hit(false).Total, plainCrit = Hit(true).Total;
        s.Pc.Feats.Add(9502);
        s.Pc.Feats.Add(9503);                                                                // Sneak: the foe is not flanked or flat-footed
        Assert.Equal(plain + 12, Hit(false).Total);
        Assert.Equal(plainCrit + 12, Hit(true).Total);                                       // not multiplied by the critical
        foe.Plot = true;                                                                     // a plot creature takes no precision damage
        Assert.Equal(plain, Hit(false).Total);
        foe.Plot = false;
        s.Classic();
        Assert.Equal(plain, Hit(false).Total);
    }

    // ------------------------------------------------------------------ E82

    [DataFact]
    public void AFeatGivesHitPointsForEachLevelUnderTheTabletopRulesOnly()
    {
        using var s = new Scene();
        Table(s, "fork_feat_hp", "   Feat PerLevel Class\n0  9504 2 ****\n1  9505 3 4\n2  9506 5 99");
        s.Pc.Classes.First().Level = 4;
        int levels = s.Pc.TotalLevel;
        int plain = CreatureRules.HitPointBonus(s.W, s.Pc);
        s.Pc.Feats.Add(9504);
        s.Pc.Feats.Add(9506);                                                              // a class it has no levels of: nothing
        Assert.Equal(plain + 2 * levels, CreatureRules.HitPointBonus(s.W, s.Pc));
        s.Pc.Feats.Add(9505);
        Assert.Equal(plain + 2 * levels + 3 * CreatureRules.ClassLevel(s.Pc, 4), CreatureRules.HitPointBonus(s.W, s.Pc));
        s.Classic();
        Assert.Equal(plain, CreatureRules.HitPointBonus(s.W, s.Pc));
    }

    // ------------------------------------------------------------------ E27

    [DataFact]
    public void ACheckCanUseHalfALevelOrAnotherSkillInPlaceOfWhatItHas()
    {
        using var s = new Scene();
        Table(s, "fork_skillsub", "   Feat Skill UseSkill Mode Class Div\n0  9510 6 **** Level 4 2\n1  9511 6 17 Skill **** ****");
        var skills = s.W.System<SkillSystem>();
        const int Listen = SkillIds.Listen, Spot = SkillIds.Spot;
        s.Pc.Classes.First().Level = 8;
        s.Pc.Skills[Listen] = 0;
        s.Pc.Skills[Spot] = 0;
        int plain = skills.Check(s.Pc, Listen, 0, feedback: false).Bonus;
        s.Pc.Feats.Add(9510);
        Assert.Equal(plain + 4, skills.Check(s.Pc, Listen, 0, feedback: false).Bonus);       // half of 8 levels in place of no ranks
        s.Pc.Skills[Listen] = 6;
        Assert.Equal(plain + 6, skills.Check(s.Pc, Listen, 0, feedback: false).Bonus);       // it only helps: 6 ranks are more than 4
        s.Pc.Skills[Listen] = 0;
        s.Pc.Feats.Add(9511);
        s.Pc.Skills[Spot] = 10;
        Assert.Equal(skills.Bonus(s.Pc, Spot), skills.Check(s.Pc, Listen, 0, feedback: false).Bonus);   // Spot's modifier in place of Listen's
        s.Classic();
        Assert.Equal(plain, skills.Check(s.Pc, Listen, 0, feedback: false).Bonus);
    }

    [DataFact]
    public void BoltedOnGearCountsOnlyWhereItsRowSaysItWorks()
    {
        using var s = new Scene();
        Table(s, "fork_gear", "   Label Name SkillBonus ArmourOnly Terrain EntangleEscape HiddenDC\n0  camo c hide:2 **** ITEM **** ****\n1  keel k swim:2 1 **** **** ****\n2  cutter n **** **** **** 4 15\n");
        const int Hide = SkillIds.Hide, Swim = 20;
        var shield = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(56));
        shield.Template.SetString(ForkGear.GearField, "keel");
        Assert.Equal(0, ForkGear.SkillBonus(s.W, s.Pc, Swim));                      // a keel does a shield no good
        shield.Template.SetString(ForkGear.GearField, "camo");
        Assert.Equal(0, ForkGear.SkillBonus(s.W, s.Pc, Hide));                      // no ground painted on it
        shield.Locals.Strings[ForkGear.CamouflageLocal] = ForkTerrain.Of(s.W, s.Pc).ToString();
        Assert.Equal(2, ForkGear.SkillBonus(s.W, s.Pc, Hide));
        shield.Template.SetString(ForkGear.GearField, "cutter");
        Assert.Equal(15, ForkGear.HiddenDC(s.W, s.Pc));
        Assert.Equal(0, ForkGear.EntangleBonus(s.W, s.Pc));                         // only the body armour's spikes cut a net
    }

    [DataFact]
    public void AMasterGlyphWorksOnThoseInsideAndLetsThemGo()
    {
        using var s = new Scene();
        Table(s, "fork_abolethglyph", "   Label Name Radius Effect\n0  LAW law 30 LAW\n");
        s.Pc.LawfulChaotic = 15;
        var at = new Location(s.Pc.Area!.Id, s.Pc.Position, 0);
        var glyph = ForkAbolethGlyph.CreateMaster(s.W, at, null, "LAW")!;
        for (int i = 0; i < 30; i++) s.F.Server.Tick(.1f);
        Assert.Contains(s.Pc.Effects, e => e.Tag == "OW_ABG_LAW");
        ForkAbolethGlyph.Suppress(s.W, glyph);
        for (int i = 0; i < 30; i++) s.F.Server.Tick(.1f);
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == "OW_ABG_LAW");
        ForkAbolethGlyph.SpellLanded(s.W, glyph, ForkAbolethGlyph.Disjunction);
        Assert.True(glyph.IsDestroyed || !ForkAbolethGlyph.Glyphs(s.Pc.Area!).Any());
    }

    [DataFact]
    public void APlainGlyphCastsItsSpellOnTheEnemyThatComesToIt()
    {
        using var s = new Scene();
        var foe = s.Foe(6f, 0);
        var glyph = ForkAbolethGlyph.Create(s.W, new Location(foe.Area!.Id, foe.Position, 0), s.Pc, 107, 9)!;   // magic missile
        for (int i = 0; i < 80; i++) s.F.Server.Tick(.1f);
        Assert.True(glyph.Locals.Floats.GetValueOrDefault(ForkAbolethGlyph.ReadyLocal) > 0);
        Assert.True(foe.CurrentHitPoints < foe.MaxHitPoints);
    }

    [DataFact]
    public void AGlyphStandsFacingTheWayItsLocationSays()
    {
        using var s = new Scene();
        var glyph = ForkAbolethGlyph.Create(s.W, new Location(s.Pc.Area!.Id, s.Pc.Position + new System.Numerics.Vector3(6, 0, 0), 90), s.Pc, 107, 9)!;
        Assert.Equal(90f, glyph.FacingDegrees, 1);
    }

    [DataFact]
    public void ArmourSpikesTakeTheirOwnEnchantment()
    {
        using var s = new Scene();
        var armour = s.Give(s.Pc, EquipSlot.Chest, s.Make(16));
        armour.Template.SetInt(ForkGear.SpikesField, 1);
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Plus() => rules.Enhancement(rules.Context(s.Pc, foe, armour, true, new HighDice()));
        Assert.Equal(0, Plus());
        armour.Locals.Ints[ForkArmorSpikes.EnhanceLocal] = 2;
        Assert.Equal(2, Plus());
    }

    [DataFact]
    public void AWallWalkerGoesAtHalfSpeedOnTheCeiling()
    {
        using var s = new Scene();
        s.Pc.Locals.Ints[CreatureRules.ClimbLocal] = 1;
        s.Pc.Locals.Ints[CreatureRules.ClimbHalfLocal] = 1;
        Assert.Equal(1f, CreatureRules.ClimbSpeedFactor(s.W, s.Pc));                 // on the floor
        s.Pc.Locals.Ints["OW_CLINGING"] = 1;
        Assert.Equal(CreatureRules.IsClinging(s.Pc) ? 0.5f : 1f, CreatureRules.ClimbSpeedFactor(s.W, s.Pc));
        Assert.True(CreatureRules.IsClinging(s.Pc));
        Assert.NotNull(ForkRun.Refusal(s.W, s.Pc));
    }

    [DataFact]
    public void ExoticArmourWithoutItsFeatIsWornButCostsItsCheckPenaltyOnAttacks()
    {
        using var s = new Scene();
        Table(s, "fork_armor", "   Label AC CheckPenalty Exotic ExoticFeat\n0  odd 5 -4 1 9520\n");
        var armour = s.Make(16);
        armour.Template.SetString(ForkArmor.KindField, "odd");
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        s.Give(s.Pc, EquipSlot.Chest, armour);
        int Attack() => rules.AttackBonus(rules.Context(s.Pc, foe, sword, false, new HighDice()));
        int penalty = ForkArmor.UnfamiliarPenalty(s.W, s.Pc);
        Assert.True(penalty > 0);
        int without = Attack();
        s.Pc.Feats.Add(9520);
        Assert.Equal(0, ForkArmor.UnfamiliarPenalty(s.W, s.Pc));
        Assert.Equal(without + penalty, Attack());
    }

    [DataFact]
    public void OneThatSqueezesGoesThroughCracksButNotWhatIsAirtight()
    {
        using var s = new Scene();
        Assert.False(ForkSqueeze.Is(s.W, s.Pc));
        s.Pc.Locals.Ints[ForkSqueeze.Mark] = 1;
        Assert.True(ForkSqueeze.Is(s.W, s.Pc));
        Assert.Same(s.Pc.Area!.Walkmesh.Squeezing, CreatureRules.GroundFor(s.W, s.Pc));
        var door = new Door();
        Assert.True(ForkSqueeze.Leaves(door));
        door.Locals.Ints[ForkSqueeze.AirtightLocal] = 1;
        Assert.False(ForkSqueeze.Leaves(door));
        var thing = new Placeable();
        Assert.False(ForkSqueeze.Leaves(thing));
        thing.Locals.Ints[ForkSqueeze.BarsLocal] = 1;
        Assert.True(ForkSqueeze.Leaves(thing));
        s.Classic();
        Assert.False(ForkSqueeze.Is(s.W, s.Pc));
    }

    [DataFact]
    public void AnEffectGivesMovementModesAndTakesThemBackWhenItEnds()
    {
        using var s = new Scene();
        var k = EffectConstants.Of(s.W);
        var effects = s.W.System<EffectSystem>();
        var wings = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Creator = s.Pc.Id, Tag = ForkFeatGifts.MoveTag + "fly=60,man=4" };
        effects.Apply(wings, k.Permanent, s.Pc, 0);
        for (int i = 0; i < 30; i++) s.F.Server.Tick(.1f);
        Assert.Equal(60, s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal));
        Assert.Equal(4, s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.ManeuverLocal));
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Creator = s.Pc.Id, Tag = ForkFlight.NoFlyTag }, k.Permanent, s.Pc, 0);
        Assert.NotNull(ForkFlight.Hindrance(s.W, s.Pc));
        effects.RemoveWhere(s.Pc, e => e.Tag.StartsWith(ForkFeatGifts.MoveTag, StringComparison.Ordinal));
        for (int i = 0; i < 30; i++) s.F.Server.Tick(.1f);
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal));
    }

    [DataFact]
    public void LoweredReductionTakesTheLargestOffWhatTheCreatureHas()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        ForkLowerReduction.Apply(s.W, foe, s.Pc.Id, 5, 60);
        Assert.Equal(5, ForkLowerReduction.Of(foe));
        ForkLowerReduction.Apply(s.W, foe, s.Pc.Id, 5, 60);
        Assert.Single(foe.Effects.Where(e => e.Tag == "OW_LOWERDR:5"));
    }

    [DataFact]
    public void APsionicSealOnAChestGoesOffOnceAndIsGone()
    {
        using var s = new Scene();
        var chest = new Placeable { Tag = "chest" };
        s.W.Register(chest);
        s.W.AddToArea(chest, s.Pc.Area!, s.Pc.Position, 0, exact: true, enterEvent: false);
        Assert.True(ForkPsiSeal.Place(s.W, null, chest, 107, 5));
        Assert.False(ForkPsiSeal.Place(s.W, null, chest, 107, 5));      // one to an object
        var foe = s.Foe(1.2f, 0);
        Assert.True(ForkPsiSeal.Fire(s.W, chest, foe));
        Assert.False(ForkPsiSeal.Fire(s.W, chest, foe));
    }

    [DataFact]
    public void TheGreaterIceHeartFreezesItsBearer()
    {
        using var s = new Scene();
        var heart = s.Make(Longsword);
        heart.Locals.Strings[ForkIceHeart.SpecialLocal] = ForkIceHeart.Greater;
        s.Give(s.Pc, EquipSlot.RightHand, heart);
        int before = s.Pc.CurrentHitPoints;
        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        Assert.True(s.Pc.CurrentHitPoints < before);
    }

    /// <summary>677 C: a handler hears an open or unlock attempt on a shut door and may stop it.</summary>
    [Fact]
    public void ADoorTellsWhoTriesItAndMayRefuse()
    {
        using var s = new Scene();
        var door = new Door();
        var locked = (ILockable)door;
        locked.IsLocked = true;
        s.W.Register(door);
        s.W.AddToArea(door, s.Pc.Area!, s.Pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        var seen = new List<(GameObject?, DoorAttempt, int)>();
        bool stop = true;
        s.W.Events.DoorTried += (_, by, how, spell) => { seen.Add((by, how, spell)); return stop; };
        Assert.False(OpenWinter.Game.WorldObjects.DoorService.Unlock(s.W, door, s.Pc));
        Assert.False(OpenWinter.Game.WorldObjects.DoorService.Open(s.W, door, s.Pc));
        s.W.System<OpenWinter.Game.Spells.SpellSystem>().Landed(door, s.Pc.Id, 41, false);
        Assert.Equal([(s.Pc, DoorAttempt.Unlock, -1), (s.Pc, DoorAttempt.Open, -1), (s.Pc, DoorAttempt.Spell, 41)], seen);
        Assert.True(locked.IsLocked);
        stop = false;
        locked.IsLocked = false;
        Assert.True(OpenWinter.Game.WorldObjects.DoorService.Open(s.W, door, s.Pc));
    }

    /// <summary>677 G: the dead keep which spell killed them; a shove says what stopped it.</summary>
    [Fact]
    public void KillingSpellAndShoveBlocker()
    {
        using var s = new Scene();
        var foe = s.Foe(1.5f, 0);
        var to = new System.Numerics.Vector2(s.Pc.Position.X - foe.Position.X, s.Pc.Position.Y - foe.Position.Y);
        float went = Movement.Push(s.W, foe, to, 6, out var blocker);
        Assert.True(went < 6);
        Assert.Same(s.Pc, blocker);
        float away = Movement.Push(s.W, foe, -to, 1, out blocker);
        Assert.Equal(1, away, 2);
        Assert.Null(blocker);
        int told = -2;
        s.W.Events.CreatureDied += (c, _) => told = HitPoints.KillingSpell(c);
        HitPoints.Kill(s.W, foe, s.Pc.Id, spellId: 41);
        Assert.Equal(41, told);
    }

    /// <summary>680 (PHB p.113): Strength x1.5 on a one-handed weapon in two hands; not light ones, a rapier, or with a shield.</summary>
    [Theory]
    [InlineData(1, false, 6)]      // longsword
    [InlineData(1, true, 4)]       // longsword and a shield
    [InlineData(22, false, 4)]     // dagger
    [InlineData(51, false, 4)]     // rapier
    [InlineData(13, false, 6)]     // greatsword
    public void StrengthOnAWeaponHeldInBothHands(int baseItem, bool shield, int expected)
    {
        using var s = new Scene();
        s.Pc.Abilities[NwRules.AbilityStr] = 18;
        var weapon = s.Make(baseItem);
        s.Give(s.Pc, EquipSlot.RightHand, weapon);
        if (shield) s.Give(s.Pc, EquipSlot.LeftHand, s.Make(57));
        var rules = (CreatureCombatRules)s.Combat.Rules;
        Assert.Equal(expected, rules.StrengthDamage(rules.Context(s.Pc, s.Foe(1, 0), weapon, false, new HighDice()), rules.Stats(weapon)));
    }

    /// <summary>679: only a card with a row runs, and rules-info lists them.</summary>
    [Fact]
    public void HandbookCardsComeFromTheTable()
    {
        using var s = new Scene();
        Assert.Empty(ForkHandbook.Cards(s.W));
        Assert.False(ForkHandbook.Use(s.W, s.Pc, 5));
        Table(s, "fork_handbook", "Label Card Script\n0 Area 42 zh_hb_area\n1 Shadow 5 zh_hb_shadow");
        Assert.Equal([5, 42], ForkHandbook.Cards(s.W));
        Assert.True(ForkHandbook.Use(s.W, s.Pc, 42));
        Assert.False(ForkHandbook.Use(s.W, s.Pc, 8));
    }

    /// <summary>687 G, I: the console's creatures and time, for whoever may cheat.</summary>
    [Fact]
    public void CheatConsoleActsOnCreaturesAndTheClock()
    {
        using var s = new Scene();
        var foe = s.Foe(3, 0);
        bool Ask(string kind, object data) => OpenWinter.Game.Requests.ClientRequests.Handle(s.W, s.Pc, kind, System.Text.Json.JsonSerializer.Serialize(data));
        Assert.True(Ask("cheat-creature", new { target = foe.Id, action = "kill" }));
        Assert.False(foe.IsDead);                                   // not allowed to cheat
        s.Pc.Player!.IsDM = true;
        Ask("cheat-creature", new { target = foe.Id, action = "kill" });
        Assert.True(foe.IsDead);
        Ask("cheat-creature", new { target = foe.Id, action = "heal" });
        Assert.False(foe.IsDead);
        Ask("cheat-time", new { hour = 13 });
        Assert.Equal(13, s.W.Clock.Hour);
        Assert.True(Ask("cheat-nearby", new { }));
        var stunned = s.Foe(4, 0);
        Ask("cheat-effect", new { target = stunned.Id, effect = "stun", rounds = 2 });
        Assert.Contains(stunned.Effects, e => e.Tag == "OW_CHEAT_EFFECT");
        Ask("cheat-clear", new { target = stunned.Id });
        Assert.DoesNotContain(stunned.Effects, e => e.Tag == "OW_CHEAT_EFFECT");
        Assert.True(Ask("cheat-effect", new { }));
        Assert.True(Ask("cheat-unlock", new { }));
        Ask("cheat-mark", new { scope = "here", name = "OW_RUNNING_WATER", type = "int", value = 1 });
        Assert.True(ForkTemplateVampire.InRunningWater(s.Pc));
        Ask("cheat-mark", new { scope = "area", name = "OW_WIND", type = "int", value = 40 });
        Assert.Equal(1, s.Pc.Area!.Locals.Ints["OW_WEATHER_FIXED"]);
        Assert.True(Ask("cheat-mark", new { }));
        Ask("cheat-mark", new { scope = "object", target = s.Pc.Id, name = "ZH_CHAIN", type = "int", value = 1 });
        Assert.Equal(1, s.Pc.Locals.Ints["ZH_CHAIN"]);
        Ask("cheat-mark", new { clear = true });
        Assert.False(ForkTemplateVampire.InRunningWater(s.Pc));
        Assert.False(s.Pc.Area!.Locals.Ints.ContainsKey("OW_WIND") || s.Pc.Area!.Locals.Ints.ContainsKey("OW_WEATHER_FIXED"));
        s.W.Destroy(stunned);
        Ask("cheat-areamark", new { mark = "water", on = true });
        Assert.Equal(1, s.Pc.Area!.Locals.Ints[ForkVehicles.WaterMark]);
        Ask("cheat-areamark", new { mark = "water", on = true });
        Assert.Single(ForkPlaces.List(s.Pc));
        Ask("cheat-areamark", new { mark = "water", on = false });
        Assert.False(s.Pc.Area!.Locals.Ints.ContainsKey(ForkVehicles.WaterMark));
        Assert.True(Ask("cheat-jump", new { area = "no_such_area" }));
        var area = s.Pc.Area!;
        int Count() => area.Objects.OfType<Creature>().Count(c => !c.IsDestroyed);
        int before = Count();
        Ask("cheat-spawn", new { resref = "nw_fm_bat01", hostile = true, count = 3 });
        Assert.Equal(before + 3, Count());
        var made = area.Objects.OfType<Creature>().Last(c => c != foe && c != s.Pc);
        Assert.Equal(s.W.Factions.StandardFaction(0), made.Faction);   // hostile = STANDARD_FACTION_HOSTILE
        int level = made.TotalLevel;
        Ask("cheat-class", new { target = made.Id, @class = 4, levels = 2 });
        Assert.Equal(level + 2, made.TotalLevel);
        Assert.True(Ask("cheat-despawn", new { }));
        Assert.Equal(before, Count());
        Assert.False(foe.IsDestroyed);                              // only what the console spawned
        long day = s.W.Clock.DayNumber;
        Ask("cheat-wait", new { days = 2 });
        Assert.Equal(day + 2, s.W.Clock.DayNumber);
        Ask("cheat-time", new { moon = 4 });
        Assert.Equal(4, ForkMoon.Phase(s.W));
        Ask("cheat-weather", new { heat = 3, lava = 1 });
        Assert.Equal((3, 1), (area.Locals.Ints["OW_HEAT"], area.Locals.Ints["OW_LAVA"]));
        Ask("cheat-weather", new { heat = 0 });
        Assert.False(area.Locals.Ints.ContainsKey("OW_HEAT"));
        Ask("cheat-freecraft", new { on = true });
        var quote = ItemCrafting.ForMaker(s.W, s.Pc, new ItemCrafting.Quote(1000, 500, 40, 2));
        Assert.Equal((0, 0, 2), (quote.Gold, quote.Xp, quote.Days));
        Assert.True(Ask("cheat-craft-finish", new { }));
        Assert.True(Ask("cheat-planes", new { }));
        Ask("cheat-creature", new { target = foe.Id, action = "destroy" });
        Assert.True(foe.IsDestroyed);
    }

    /// <summary>706: kept DC and damage bonuses by race; a natural weapon's damage as one energy; save penalties against a kind.</summary>
    [Fact]
    public void KeptBonusesNaturalEnergyAndPenalties()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var other = s.Foe(2, 0);
        var k = EffectConstants.Of(s.W);
        foe.Race = 24;
        other.Race = 6;
        s.W.System<EffectSystem>().Apply(ForkOnceEffect.BonusOnceVersus(s.W, 5, ForkOnceEffect.Damage, 24), k.Permanent, s.Pc, 0);
        Assert.Equal(0, ForkOnceEffect.TakeAimed(s.W, s.Pc, ForkOnceEffect.Damage, other, -1));
        Assert.Equal(5, ForkOnceEffect.TakeAimed(s.W, s.Pc, ForkOnceEffect.Damage, foe, -1));
        s.F.Server.Tick(.1f);
        Assert.Equal(0, ForkOnceEffect.TakeAimed(s.W, s.Pc, ForkOnceEffect.Damage, foe, -1));

        var sword = s.Make(1);
        s.Give(s.Pc, EquipSlot.RightHand, sword);
        sword.Locals.Ints[NaturalWeapons.AlsoLocal] = 1;
        s.Pc.Locals.Ints[NaturalWeapons.CreatureEnergyLocal] = k["DAMAGE_TYPE_COLD"];
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var roll = rules.Damage(rules.Context(s.Pc, foe, sword, false, new HighDice()), critical: false);
        Assert.Equal(k["DAMAGE_TYPE_COLD"], Assert.Single(roll.ByType).Key);
    }

    /// <summary>702: luck feats give points; a failed save is rolled again for them.</summary>
    [Fact]
    public void LuckPointsRollAFailedSaveAgain()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        Table(s, ForkLuckFeats.Table, "   Feat Points Roll Cost Skills PerDay\n0  900 1 save 1 **** ****\n1  901 1 save1 1 **** 1\n");
        s.Pc.Feats.Add(900);
        s.Pc.Feats.Add(901);
        s.Pc.Locals.Ints[ForkLuckFeats.AutoLocal] = 1;
        Assert.Equal(2, ForkLuckFeats.Left(s.W, s.Pc));
        var log = s.W.System<ForkRollLog>();
        log.Saved(s.Pc, foe, 3, 1, 0, 15, false);
        var entry = log.Recent()[0];
        Assert.NotEqual(-1, ForkLuckFeats.Reroll(s.W, s.Pc, entry.Id));   // a natural 1 becomes a 20
        Assert.True(entry.Success);
        Assert.Equal(20, entry.Roll);
        Assert.Equal(1, ForkLuckFeats.Left(s.W, s.Pc));
        Assert.True(ForkLuckFeats.Spend(s.W, s.Pc, "save"));
        Assert.False(ForkLuckFeats.Spend(s.W, s.Pc, "save"));
    }

    /// <summary>702: Quick Recovery takes a move action and saves again; Verminfriend turns a vermin away.</summary>
    [Fact]
    public void QuickRecoveryAndVerminfriend()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var k = EffectConstants.Of(s.W);
        Assert.Equal(ForkAberrantFeats.NoEffect, ForkAberrantFeats.QuickRecovery(s.W, s.Pc));
        s.W.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Extraordinary, Creator = foe.Id }, k.Permanent, s.Pc, 0);
        int answer = ForkAberrantFeats.QuickRecovery(s.W, s.Pc);
        Assert.Contains(answer, new[] { ForkAberrantFeats.Recovered, ForkAberrantFeats.Failed });
        if (answer == ForkAberrantFeats.Failed) Assert.Equal(ForkAberrantFeats.NoMove, ForkAberrantFeats.QuickRecovery(s.W, s.Pc));

        foe.Race = 25;
        s.Pc.Locals.Ints[ForkAberrantFeats.VerminfriendLocal] = 1;
        var dice = ForkAberrantFeats.Dice;
        try
        {
            ForkAberrantFeats.Dice = _ => 100;
            Assert.True(ForkAberrantFeats.TurnsAway(s.W, foe, s.Pc));
            ForkAberrantFeats.Dice = _ => -100;
            Assert.True(ForkAberrantFeats.TurnsAway(s.W, foe, s.Pc));    // still barred
            Assert.False(ForkAberrantFeats.TurnsAway(s.W, s.Pc, foe));   // striking it ends the feat's good
            Assert.False(ForkAberrantFeats.TurnsAway(s.W, foe, s.Pc));
        }
        finally { ForkAberrantFeats.Dice = dice; }
    }

    /// <summary>710: a grapple asked for by script can be held from farther off than 4 m.</summary>
    [Fact]
    public void AScriptedGrappleHeldFromAfar()
    {
        using var s = new Scene();
        var foe = s.Foe(8, 0);
        var grapples = s.W.System<GrappleSystem>();
        s.Pc.Locals.Ints[GrappleSystem.ReachLocal] = 35;
        Assert.True(grapples.Begin(s.Pc, foe, 100, 1));
        grapples.Step(1f);
        Assert.True(grapples.IsHolding(s.Pc));
        grapples.Release(s.Pc);
        s.Pc.Locals.Ints.Remove(GrappleSystem.ReachLocal);
        Assert.True(grapples.Begin(s.Pc, foe, 100, 1));
        grapples.Step(1f);
        Assert.False(grapples.IsHolding(s.Pc));
    }

    /// <summary>706 (6, 7, 9, 12, 14): lingering auras, a thing lifted, a lake drained, passers-by with their alignment, a watched round.</summary>
    [Fact]
    public void AurasLiftsDrainsPassersAndRounds()
    {
        using var s = new Scene();
        var foe = s.Foe(3, 0);
        var k = EffectConstants.Of(s.W);
        var cone = s.W.System<ForkDetectCone>();
        var fx = s.W.System<EffectSystem>();
        var spell = new Effect { Type = k.Icon, SubType = k.Magical, Creator = s.Pc.Id, SpellId = 1, CasterLevel = 3 };
        fx.Apply(spell, k.Permanent, foe, 0);
        Assert.Empty(cone.Lingering(foe));
        fx.RemoveWhere(foe, e => e.SpellId == 1);
        Assert.Equal(3, Assert.Single(cone.Lingering(foe)).Level);

        var item = s.Make(1);
        s.W.AddToArea(item, foe.Area!, foe.Position, 0);
        float ground = item.Position.Z;
        Assert.Equal(3f, ForkTelekinesis.Move(s.W, item, 0, 0, 3f), 2);
        Assert.Equal(ground + 3f, item.Position.Z, 2);
        Assert.True(ForkTelekinesis.Move(s.W, item, 1f, 0) > 0.9f);
        Assert.Equal(ground + 3f, item.Position.Z, 1);

        var area = s.Pc.Area!;
        area.Locals.Strings[ForkTerrain.TerrainLocal] = "lake";
        Assert.Equal(Terrain.Lake, ForkTerrain.Of(s.W, s.Pc));
        Assert.True(ForkWater.Add(s.W, area, new System.Numerics.Vector2(s.Pc.Position.X, s.Pc.Position.Y), 5f, -ForkWater.MaxFeet) > 0);
        Assert.Equal(Terrain.Marsh, ForkTerrain.Of(s.W, s.Pc));

        foe.GoodEvil = 10;
        var passes = s.W.System<ForkTracePasses>();
        passes.Step(5f);
        foe.Position += new System.Numerics.Vector3(0, ForkTracePasses.Metres + 1, 0);
        passes.Step(5f);
        var seen = ForkTraces.Of(s.W, area, ForkTraceKind.Pass).First(t => t.Actor == foe.Id);
        Assert.Equal(10, ForkTraces.Parse(ForkTraces.ToText([seen]))[0].GoodEvil);

        int rounds = 0;
        ForkRoundStart.Fired = c => { if (c == foe) rounds++; };
        try
        {
            foe.Locals.Ints[ForkRoundStart.WatchLocal] = 1;
            for (int i = 0; i < 140; i++) s.F.Server.Tick(.1f);
        }
        finally { ForkRoundStart.Fired = null; }
        Assert.True(rounds >= 1);
    }

    /// <summary>708: a simulacrum has half the levels, serves its maker, never grows, and is gone when it falls.</summary>
    [Fact]
    public void ASimulacrumIsHalfOfItsOriginal()
    {
        using var s = new Scene();
        var foe = s.Foe(3, 0);
        foe.Classes.Clear();
        foe.Classes.Add(new CreatureClass { Class = 4, Level = 8 });
        Assert.Equal(4, ForkSimulacrum.HitDice(foe));
        Assert.Null(ForkSimulacrum.Create(s.W, foe, s.Pc.Location, s.Pc, 3));
        var copy = ForkSimulacrum.Create(s.W, foe, s.Pc.Location, s.Pc, 15);
        Assert.NotNull(copy);
        Assert.Equal(4, copy!.TotalLevel);
        Assert.Equal(8, foe.TotalLevel);
        Assert.Equal(s.Pc.Id, copy.Master);
        Assert.False(copy.IsRaiseable);
        copy.Experience = 1_000_000;
        Assert.False(CreatureRules.CanLevelUp(s.W, copy));
        HitPoints.Die(s.W, copy, s.Pc.Id);
        for (int i = 0; i < 10; i++) s.F.Server.Tick(.1f);
        Assert.True(copy.IsDestroyed);
        Assert.False(foe.IsDestroyed);
    }

    /// <summary>714: a fire with a difficulty takes a full-round action and a save; one nobody plays tries by itself.</summary>
    [Fact]
    public void AlchemicalFireIsPutOutByASave()
    {
        using var s = new Scene();
        var foe = s.Foe(3, 0);
        foe.CurrentHitPoints = foe.MaxHitPoints = 100;
        var fire = s.W.System<ForkBurning>();
        Assert.True(fire.Ignite(s.Pc, 1, foe, 1, 4, 255));
        Assert.Contains(s.Pc.Effects, e => e.Tag == ForkBurning.EffectTag);
        Assert.Contains(fire.Douse(s.Pc), new[] { ForkBurning.Failed, ForkBurning.Done });   // only a natural 20 passes
        fire.Extinguish(s.Pc);
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == ForkBurning.EffectTag);
        Assert.True(fire.Ignite(foe, 3, s.Pc));
        for (int i = 0; i < 80 && fire.IsBurning(foe); i++) s.F.Server.Tick(.1f);
        Assert.False(fire.IsBurning(foe));   // its move action put it out before the first round burned
        Assert.Equal(100, foe.CurrentHitPoints);
    }

    /// <summary>695: a voice heard can be borrowed; each listener saves once, and it goes when the power does.</summary>
    [Fact]
    public void AVoiceHeardCanBeImitated()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var other = s.Foe(2, 0);
        var voices = s.W.System<ForkVoiceMimicry>();
        voices.Spoke(s.Pc, 0);
        Assert.Equal(s.Pc.Id, Assert.Single(voices.Heard(foe)).Id);
        Assert.False(voices.Wear(foe, s.Pc.Id));   // no power yet
        foe.Locals.Ints[ForkVoiceMimicry.OwnLocal] = 1;
        Assert.False(voices.Wear(foe, other.Id));   // never heard
        Assert.True(voices.Wear(foe, s.Pc.Id));
        string real = foe.Name.Resolve(s.W.Resources.Talk), borrowed = s.Pc.Name.Resolve(s.W.Resources.Talk);
        string through = $"{real}（模仿{borrowed}）";
        Assert.Equal(through, voices.NameFor(foe, other, knows: true));
        var seen = voices.NameFor(foe, other);
        Assert.Contains(seen, new[] { through, borrowed });
        for (int i = 0; i < 5; i++) Assert.Equal(seen, voices.NameFor(foe, other));
        foe.Locals.Ints[ForkVoiceMimicry.OwnLocal] = 0;
        Assert.Null(voices.NameFor(foe, other));
        Assert.Equal(0u, voices.Wearing(foe));
    }

    /// <summary>689: a kept roll is rolled again; the damage it did is taken back or dealt.</summary>
    [Fact]
    public void ARollIsRolledAgainAndItsDamageFollows()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        var log = s.W.System<ForkRollLog>();
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var sword = s.Make(1);
        s.Give(s.Pc, EquipSlot.RightHand, sword);
        CreatureRules.EnsureInit(s.W, foe);
        foe.HitPointOffset += 500;
        CreatureRules.SyncHitPoints(s.W, foe);
        foe.CurrentHitPoints = HitPoints.Maximum(foe);
        int before = HitPoints.Current(foe);
        var a = rules.Context(s.Pc, foe, sword, false, new HighDice());
        a.FixedRoll = 15;
        var o = ((CombatSystem)s.Combat).Resolve(a);
        s.F.Server.Tick(.1f);
        var entry = log.Recent().First(e => e.Kind == ForkRollLog.Attack);
        log.Dice = _ => 1;
        log.Again(entry.Id);
        Assert.False(o.Hit);
        Assert.Equal(before, HitPoints.Current(foe));
        log.Dice = _ => 20;
        Assert.Equal(ForkRollLog.Applied, log.Again(entry.Id));
        Assert.True(HitPoints.Current(foe) < before);

        // a save for half: the failure that follows a success brings the other half
        s.Pc.CurrentHitPoints = 100;
        CreatureRules.RollSave(s.W, foe, NwRules.SaveReflex, -100, 0, s.Pc, random: _ => 18);
        var save = log.Recent().First(e => e.Kind == ForkRollLog.Save);
        int hp = HitPoints.Current(foe);
        HitPoints.Damage(s.W, foe, s.Pc.Id, new Dictionary<int, int> { [CombatK.DamageMagical] = 7 }, 20, ignoreReductions: true);
        save.Dc = 100;
        log.Dice = _ => 2;
        Assert.Equal(ForkRollLog.Applied, log.Again(save.Id));
        Assert.Equal(hp - 14, HitPoints.Current(foe));
        Assert.Equal(ForkRollLog.NoSuch, log.Again(9999));
    }
}
