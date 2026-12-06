using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Soulbow: mind arrows, their enhancement bonus and abilities, the psychic strike they carry, close combat shot and the phase arrow.</summary>
public class SoulbowTests
{
    const int Longsword = 1, Longbow = 8, Arrow = 20, Fighter = 4, Rogue = 8, Goblinoid = 12;
    // rows of the table below, as bits
    const int Bane = 1 << 0, Flaming = 1 << 1, Seeking = 1 << 2, FlamingBurst = 1 << 3, Collision = 1 << 4, Wounding = 1 << 5, Speed = 1 << 6,
        Lucky = 1 << 7, Merciful = 1 << 8, Psibane = 1 << 9, Suppression = 1 << 10, Dislocator = 1 << 11, Anarchic = 1 << 12;
    const int Fire = 256, Magical = 8;

    const int Power = 2000;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int soulbow, int soulknife = 0, string? shared = null)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Soulbow");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork soulbow");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\r", "").Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {SoulbowRules.FeatMindArrow} {Fighter}\n1 {SoulbowRules.FeatThrowMindBlade} {Rogue}\n");
        Table("fork_soulbow", "2DA V2.0\n\n   Label Cost Group Type SubType CostValue Param Flag\n"
            + "0 Bane 1 0 **** **** **** **** 7\n"
            + "1 Flaming 1 1 16 10 7 **** 0\n"
            + "2 Seeking 1 0 **** **** **** **** 6\n"
            + "3 FlamingBurst 2 1 16 10 7 **** 5\n"
            + "4 Collision 2 0 16 1 5 **** 0\n"
            + "5 Wounding 2 0 **** **** **** **** 3\n"
            + "6 Speed 3 0 **** **** **** **** 1\n"
            + "7 Lucky 1 0 **** **** **** **** 10\n"
            + "8 Merciful 1 0 16 1 7 **** 9\n"
            + "9 Psibane 2 0 **** **** **** **** 12\n"
            + "10 Suppression 2 0 **** **** **** **** 13\n"
            + "11 Dislocator 3 0 **** **** **** **** 14\n"
            + "12 Anarchic 2 0 17 2 10 8 0\n");
        // Class 250 manifests: spell 2000 is a power, and nobody here is a manifester.
        Table("fork_psionics", "2DA V2.0\n\n  Class Book Powers Ability\n0 250 t_sbbook t_sbpowers INT\n");
        Table("t_sbpowers", $"2DA V2.0\n\n  Label Level FeatID RealSpellID\n0 power 1 100 {Power}\n");
        if (shared != null) Table("fork_weaponability", shared);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();   // the world has read some tables already (a creature with no deity asks fork_psionics)
        pc.Feats.Add(SoulbowRules.FeatMindArrow);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = soulbow });
        if (soulknife > 0)
        {
            pc.Classes.Add(new CreatureClass { Class = Rogue, Level = soulknife });
            pc.Feats.Add(SoulbowRules.FeatThrowMindBlade);
        }
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem, string tag)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        item.Tag = tag;
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        if (baseItem == Longbow)
        {
            var arrows = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Arrow).SetInt("StackSize", 20));
            w.Register(arrows);
            c.Equipment[EquipSlot.Arrows] = arrows;
        }
        return item;
    }

    static Item Bow(World w, Creature c) => Wield(w, c, Longbow, SoulbowRules.BowTag);

    static Creature Foe(World w, Creature pc, string blueprint = "nw_goblina")
    {
        var foe = w.Creatures.FromBlueprint(blueprint)!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(8, 0, 0), 0);
        return foe;
    }

    static AttackContext Shot(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon, params int[] rolls) =>
        rules.Context(c, target, weapon, false, new ScriptedDice(1, rolls));

    [DataFact]
    public void AMindArrowAddsWisdomInPlaceOfStrengthAndItsBonusToAttackAndDamage()
    {
        var (f, pc, w, rules) = Setup(7, 8); using var _ = f;
        var bow = Bow(w, pc);
        var shot = Shot(rules, pc, Foe(w, pc), bow);
        Assert.True(SoulbowRules.IsShot(shot));
        Assert.Equal(4, rules.Enhancement(shot));                       // +2 of the Soulbow's and +2 of an 8th-level soulknife's
        int wisdom = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityWis);
        Assert.Equal(4 + wisdom, SoulbowRules.ArrowDamage(shot, 4, 0));
        Assert.Equal(4 + wisdom + 2, SoulbowRules.ArrowDamage(shot, 4, -2));   // a Strength penalty doesn't reach the arrow
    }

    [DataFact]
    public void AMindArrowCountsAsMagicEvenWithoutABonusAndOnlyForItsMaker()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        var shot = Shot(rules, pc, foe, bow);
        Assert.Equal(0, rules.Enhancement(shot));
        Assert.Equal(1, rules.DamagePower(shot, rules.Stats(bow)));
        pc.Feats.Remove(SoulbowRules.FeatMindArrow);
        shot = Shot(rules, pc, foe, bow);
        Assert.False(SoulbowRules.IsShot(shot));
        Assert.Equal(0, rules.DamagePower(shot, rules.Stats(bow)));
        pc.Feats.Add(SoulbowRules.FeatMindArrow);
        var plain = Wield(w, pc, Longbow, "longbow");
        Assert.False(SoulbowRules.IsShot(Shot(rules, pc, foe, plain)));
    }

    [DataFact]
    public void TheLevelSetsWhatTheAbilitiesMayCostAndAGroupHoldsOne()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        Assert.Equal(SoulbowRules.OverBudget, SoulbowRules.Plan(w, pc, Flaming));
        pc.Classes[0].Level = 2;
        Assert.Equal(0, SoulbowRules.Plan(w, pc, Flaming));
        Assert.Equal(SoulbowRules.OverBudget, SoulbowRules.Plan(w, pc, Flaming | Seeking));
        pc.Classes[0].Level = 6;
        Assert.Equal(0, SoulbowRules.Plan(w, pc, Flaming | Seeking));
        Assert.Equal(0, SoulbowRules.Plan(w, pc, Collision));
        pc.Classes[0].Level = 10;
        Assert.Equal(SoulbowRules.SameGroup, SoulbowRules.Plan(w, pc, Flaming | FlamingBurst));
        Assert.Equal(0, SoulbowRules.Plan(w, pc, Speed));
        Assert.Equal(0, SoulbowRules.Plan(w, pc, Flaming | Wounding));
        Assert.Equal(SoulbowRules.NoSuchAbility, SoulbowRules.Plan(w, pc, 1 << 13));
        pc.Feats.Remove(SoulbowRules.FeatMindArrow);
        Assert.Equal(SoulbowRules.NotSoulbow, SoulbowRules.Plan(w, pc, Flaming));
    }

    [DataFact]
    public void TheChosenAbilitiesReachTheArrowsDamage()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        Assert.DoesNotContain(Fire, rules.Damage(Shot(rules, pc, foe, bow), critical: false).ByType.Keys);
        Assert.Equal(1, SoulbowRules.Choose(w, pc, Flaming, -1));
        Assert.Contains(Fire, rules.Damage(Shot(rules, pc, foe, bow), critical: false).ByType.Keys);
        // The choice is kept on the skin too, and a lower level pays for less.
        pc.Locals.Ints.Remove(SoulbowRules.AbilLocal);
        if (pc.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) == null) pc.Locals.Ints[SoulbowRules.AbilLocal] = Flaming;
        Assert.Equal(Flaming, SoulbowRules.Chosen(w, pc));
        pc.Classes[0].Level = 1;
        Assert.Equal(0, SoulbowRules.Chosen(w, pc));
        // Another weapon carries none of it.
        pc.Classes[0].Level = 6;
        var plain = Wield(w, pc, Longbow, "longbow");
        Assert.DoesNotContain(Fire, rules.Damage(Shot(rules, pc, foe, plain), critical: false).ByType.Keys);
    }

    [DataFact]
    public void ABaneArrowIsTwoBetterAgainstItsCreatureType()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        Assert.Equal(1, rules.Enhancement(Shot(rules, pc, foe, bow)));
        SoulbowRules.Choose(w, pc, Bane, foe.Race);
        Assert.Equal(3, rules.Enhancement(Shot(rules, pc, foe, bow)));
        SoulbowRules.Choose(w, pc, Bane, foe.Race + 1);
        Assert.Equal(1, rules.Enhancement(Shot(rules, pc, foe, bow)));
    }

    [DataFact]
    public void SpeedArrowsGiveOneMoreShotAndAPhaseArrowIsTheRoundsOnlyOne()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        Bow(w, pc);
        int before = rules.PlanRound(pc).Count;
        SoulbowRules.Choose(w, pc, Speed, -1);
        Assert.Equal(before + 1, rules.PlanRound(pc).Count);
        pc.Feats.Add(SoulbowRules.FeatPhaseArrow);
        pc.Locals.Ints[SoulbowRules.PhaseLocal] = 1;
        Assert.Single(rules.PlanRound(pc));
    }

    [DataFact]
    public void APhaseArrowIgnoresArmourAndConcealmentAndASeekingArrowConcealment()
    {
        var (f, pc, w, rules) = Setup(8); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        var armour = w.Items.FromBlueprint("nw_aarcl004")!;   // chainmail
        w.Register(armour);
        foe.Equipment[EquipSlot.Chest] = armour;
        int usual = rules.ArmorClass(Shot(rules, pc, foe, bow));
        Assert.False(SoulbowRules.IgnoresConcealment(Shot(rules, pc, foe, bow)));
        pc.Feats.Add(SoulbowRules.FeatPhaseArrow);
        pc.Locals.Ints[SoulbowRules.PhaseLocal] = 1;
        var phase = Shot(rules, pc, foe, bow);
        Assert.True(SoulbowRules.PhaseShot(phase));
        Assert.True(rules.ArmorClass(phase) < usual);
        Assert.Equal(0, rules.Concealment(phase));
        pc.Locals.Ints.Remove(SoulbowRules.PhaseLocal);
        SoulbowRules.Choose(w, pc, Seeking, -1);
        Assert.True(SoulbowRules.IgnoresConcealment(Shot(rules, pc, foe, bow)));
    }

    [DataFact]
    public void APhaseArrowPassesWallsAndCoverAndADistanceArrowDoublesTheIncrement()
    {
        var (f, pc, w, rules) = Setup(10, shared: "2DA V2.0\n\n   Label Cost Group Type SubType CostValue Param Flag Soulbow\n"
            + "0 Seeking 1 0 **** **** **** **** 6 0\n"
            + "1 Distance 1 0 **** **** **** **** 15 1\n"); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        var shot = Shot(rules, pc, foe, bow);
        Assert.False(ForkShooting.Phases(w, shot));
        Assert.False(ForkShooting.IgnoresCover(w, shot));
        Assert.Equal(1f, ForkShooting.RangeMultiplier(w, shot));
        Assert.Equal(2, SoulbowRules.Choose(w, pc, 1 << 1, -1));                            // 3 to spend, Distance costs 1
        Assert.True(SoulbowRules.Distant(Shot(rules, pc, foe, bow)));
        Assert.Equal(2f, ForkShooting.RangeMultiplier(w, Shot(rules, pc, foe, bow)));
        Assert.Equal(2f, ForkShooting.RangeMultiplier(w, pc, bow, null, false));             // before any attack too: the farthest reach doubles
        Assert.Equal(1f, ForkShooting.RangeMultiplier(w, Shot(rules, pc, foe, Wield(w, pc, Longbow, "longbow"))));   // only the mind arrows
        bow = Bow(w, pc);
        pc.Feats.Add(SoulbowRules.FeatPhaseArrow);
        pc.Locals.Ints[SoulbowRules.PhaseLocal] = 1;
        var phase = Shot(rules, pc, foe, bow);
        Assert.True(ForkShooting.Phases(w, phase));
        Assert.True(ForkShooting.IgnoresCover(w, phase));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(1f, ForkShooting.RangeMultiplier(w, Shot(rules, pc, foe, bow)));        // classic rules have no range increment
    }

    [DataFact]
    public void InANullPsionicsFieldTheBowOfTheMindIsAPlainBow()
    {
        var (f, pc, w, rules) = Setup(10, 8); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        SoulbowRules.Choose(w, pc, Flaming, -1);
        pc.Feats.Add(SoulbowRules.FeatPhaseArrow);
        pc.Locals.Ints[SoulbowRules.PhaseLocal] = 1;
        var shot = Shot(rules, pc, foe, bow);
        Assert.Equal(4, rules.Enhancement(shot));
        Assert.Contains(Fire, rules.Damage(shot, critical: false).ByType.Keys);
        Assert.True(SoulbowRules.PhaseShot(shot));
        var marker = new Creature { Tag = "field", CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(marker);
        w.AddToArea(marker, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0, exact: true, enterEvent: false);
        NullField.Set(w, marker, NullField.KindPsionic, 10);
        Assert.True(SoulbowRules.Nulled(w, pc));
        shot = Shot(rules, pc, foe, bow);
        Assert.Equal(0, rules.Enhancement(shot));
        Assert.Equal(0, rules.DamagePower(shot, rules.Stats(bow)));
        Assert.DoesNotContain(Fire, rules.Damage(shot, critical: false).ByType.Keys);
        Assert.False(SoulbowRules.PhaseShot(shot));
        Assert.True(SoulbowRules.IsShot(shot));                                              // still a mind arrow: Wisdom, no quiver
        NullField.Set(w, marker, 0, 0);
        Assert.Equal(4, rules.Enhancement(Shot(rules, pc, foe, bow)));
    }

    [DataFact]
    public void ACloseCombatShotProvokesNothing()
    {
        var (f, pc, w, rules) = Setup(4); using var _ = f;
        var bow = Bow(w, pc);
        Assert.False(ForkClassRules.NoShotProvocation(w, pc, bow));
        pc.Feats.Add(SoulbowRules.FeatCloseShot);
        Assert.True(ForkClassRules.NoShotProvocation(w, pc, bow));
        Assert.False(ForkClassRules.NoShotProvocation(w, pc, Wield(w, pc, Longbow, "longbow")));
    }

    [DataFact]
    public void AChargedPsychicStrikeRidesTheArrowAgainstWhatHasAMind()
    {
        var (f, pc, w, rules) = Setup(1, 7); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        Assert.Equal(2, SoulbowRules.StrikeDice(w, pc));
        Assert.Equal((0, -1, 0), SoulbowRules.Strike(Shot(rules, pc, foe, bow)));          // not charged
        pc.Locals.Ints[SoulbowRules.StrikeLocal] = 1;
        Assert.Equal((2, -1, 0), SoulbowRules.Strike(Shot(rules, pc, foe, bow)));
        Assert.Contains(Magical, rules.Damage(Shot(rules, pc, foe, bow), critical: false).ByType.Keys);
        // Knife to the Soul: a die given up is a point of the ability.
        pc.Locals.Ints[SoulbowRules.KnifeLocal] = (1 << 2) | 2;
        Assert.Equal((1, NwRules.AbilityWis, 1), SoulbowRules.Strike(Shot(rules, pc, foe, bow)));
        pc.Locals.Ints[SoulbowRules.KnifeLocal] = (5 << 2) | 3;
        Assert.Equal((0, NwRules.AbilityCha, 2), SoulbowRules.Strike(Shot(rules, pc, foe, bow)));
        // The mindless feel nothing.
        foe.Race = 24;
        Assert.Equal((0, -1, 0), SoulbowRules.Strike(Shot(rules, pc, foe, bow)));
        // Nor does another bow carry it.
        foe.Race = Goblinoid;
        Assert.Equal((0, -1, 0), SoulbowRules.Strike(Shot(rules, pc, foe, Wield(w, pc, Longbow, "longbow"))));
    }

    [DataFact]
    public void TheSoulbowsBonusAddsToAMindBladesOwn()
    {
        var (f, pc, w, rules) = Setup(7); using var _ = f;
        var blade = Wield(w, pc, Longsword, SoulbowRules.BladeTag + "ls");
        blade.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTable = 2, CostTableValue = 1, DurationType = 2 });
        var foe = Foe(w, pc);
        Assert.Equal(3, rules.Enhancement(Shot(rules, pc, foe, blade)));
        Assert.Equal(0, rules.Enhancement(Shot(rules, pc, foe, Wield(w, pc, Longsword, "sword"))));
    }

    [DataFact]
    public void TheMakerNeedsNoProficiencyForTheBowOfTheMind()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var bow = Bow(w, pc);
        var plain = Wield(w, pc, Longbow, "longbow");
        var inventory = w.System<OpenWinter.Game.Inventory.InventorySystem>();
        foreach (int feat in rules.Stats(bow).ProficiencyFeats) pc.Feats.Remove(feat);
        Assert.False(inventory.HasProficiency(pc, plain));
        Assert.True(inventory.HasProficiency(pc, bow));
        pc.Feats.Remove(SoulbowRules.FeatMindArrow);
        Assert.False(inventory.HasProficiency(pc, bow));
    }

    /// <summary>Resolves the shot with the combat system's dice set to these rolls.</summary>
    static AttackOutcome Loose(World w, AttackContext shot, params int[] rolls)
    {
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, rolls);
        return combat.Resolve(shot);
    }

    [DataFact]
    public void ALuckyArrowRollsAgainOnceADay()
    {
        var (f, pc, w, rules) = Setup(2); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        Assert.False(SoulbowRules.TakeLucky(Shot(rules, pc, foe, bow)));           // not chosen
        SoulbowRules.Choose(w, pc, Lucky, -1);
        Assert.False(SoulbowRules.TakeLucky(Shot(rules, pc, foe, Wield(w, pc, Longbow, "longbow"))));
        bow = Bow(w, pc);
        // A miss (a natural 1) is rolled again: the 20 hits.
        var o = Loose(w, Shot(rules, pc, foe, bow), 1, 20);
        Assert.True(o.Hit);
        Assert.Contains("Lucky Arrow", o.Feedback);
        Assert.False(SoulbowRules.TakeLucky(Shot(rules, pc, foe, bow)));           // spent for the day
        CreatureRules.Rest(w, pc);
        Assert.True(SoulbowRules.TakeLucky(Shot(rules, pc, foe, bow)));
    }

    [DataFact]
    public void AMercifulArrowDealsNonlethalDamage()
    {
        var (f, pc, w, rules) = Setup(2); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        CreatureRules.EnsureInit(w, foe); foe.BaseHitPoints = 500; foe.MaxHitPoints = 500; foe.CurrentHitPoints = 500;
        SoulbowRules.Choose(w, pc, Merciful, -1);
        Assert.True(SoulbowRules.Merciful(Shot(rules, pc, foe, bow)));
        var o = Loose(w, Shot(rules, pc, foe, bow), 19);
        Assert.True(o.Hit);
        Assert.Equal(500, foe.CurrentHitPoints);
        Assert.True(Nonlethal.Of(foe) > 0);
    }

    [DataFact]
    public void APsibaneArrowIsTwoBetterAgainstThePsionic()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        SoulbowRules.Choose(w, pc, Psibane, -1);
        Assert.Equal(1, rules.Enhancement(Shot(rules, pc, foe, bow)));
        // a soulknife is a psionic creature
        foe.Classes.Add(new CreatureClass { Class = Rogue, Level = 1 });
        foe.Feats.Add(SoulbowRules.FeatThrowMindBlade);
        Assert.True(SoulbowRules.IsPsionic(w, foe));
        Assert.Equal(3, rules.Enhancement(Shot(rules, pc, foe, bow)));
        // a creature with psi-like abilities only, marked by the engine's OW_PSIONIC local (接口 18)
        var mind = Foe(w, pc);
        Assert.False(SoulbowRules.IsPsionic(w, mind));
        mind.Locals.Ints[ForkPsionics.LocalPsionic] = 1;
        Assert.True(SoulbowRules.IsPsionic(w, mind));
        Assert.Equal(3, rules.Enhancement(Shot(rules, pc, mind, bow)));
    }

    [DataFact]
    public void PsibaneAndAnarchicArrowsLayANegativeLevelOnTheirArcherWhileTheBowIsInHand()
    {
        var (f, pc, w, rules) = Setup(6, 4); using var _ = f;
        var sys = w.System<SoulbowWieldingSystem>();
        int Levels() => pc.Effects.Where(e => e.Tag == SoulbowWieldingSystem.Tag).Sum(e => e.Ints[0]);
        var bow = Bow(w, pc);
        pc.LawfulChaotic = 50;
        SoulbowRules.Choose(w, pc, Psibane, -1);
        sys.Sync(pc);
        Assert.Equal(1, Levels());                                      // every Soulbow is psionic
        SoulbowRules.Choose(w, pc, Anarchic, -1);
        sys.Sync(pc);
        Assert.Equal(0, Levels());                                      // a neutral archer holds anarchic arrows freely
        pc.LawfulChaotic = 100;
        sys.Sync(pc);
        Assert.Equal(1, Levels());                                      // a lawful one doesn't
        Assert.False(pc.Effects.Any(e => e.Tag.StartsWith(ForkNegativeLevelSystem.Tag + ":")));   // never a level lost
        pc.Equipment.Remove(EquipSlot.RightHand);
        sys.Sync(pc);
        Assert.Equal(0, Levels());                                      // gone with the bow
        Assert.Equal(0, SoulbowRules.WieldPenalty(w, pc));
        Bow(w, pc);
        Assert.Equal(1, SoulbowRules.WieldPenalty(w, pc));
    }

    [DataFact]
    public void ASuppressionArrowDispelsPowersThreeTimesADay()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        CreatureRules.EnsureInit(w, foe); foe.BaseHitPoints = 500; foe.MaxHitPoints = 500; foe.CurrentHitPoints = 500;
        SoulbowRules.Choose(w, pc, Suppression, -1);
        Assert.False(SoulbowRules.TakeSuppression(Shot(rules, pc, foe, bow)));     // nothing on the target to dispel
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        // a spell is not a power: dispel psionics leaves it alone, and no arrow is spent on it
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_HASTE"], SubType = k.Magical, Creator = foe.Id, SpellId = 78, CasterLevel = 1 }, k.Permanent, foe, 0);
        Assert.False(SoulbowRules.IsPower(w, 78));
        Assert.False(SoulbowRules.TakeSuppression(Shot(rules, pc, foe, bow)));
        Assert.True(SoulbowRules.IsPower(w, Power));
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], SubType = k.Magical, Creator = foe.Id, SpellId = Power, CasterLevel = 10 }, k.Permanent, foe, 0);
        for (int i = 0; i < 3; i++) Assert.True(SoulbowRules.TakeSuppression(Shot(rules, pc, foe, bow)));
        Assert.False(SoulbowRules.TakeSuppression(Shot(rules, pc, foe, bow)));
        CreatureRules.Rest(w, pc);
        // the power check is d20 + 15 against 11 + 10: a 5 falls short
        var o = Loose(w, Shot(rules, pc, foe, bow), 19, 5, 5, 5, 5, 5);
        Assert.True(o.Hit);
        Assert.Contains("Suppression", o.Feedback);
        Assert.Contains(foe.Effects, e => e.SpellId == Power);
        // and a 6 dispels the power; the spell stays
        o = Loose(w, Shot(rules, pc, foe, bow), 19, 6, 6, 6, 6, 6);
        Assert.True(o.Hit);
        Assert.DoesNotContain(foe.Effects, e => e.SpellId == Power);
        Assert.Contains(foe.Effects, e => e.SpellId == 78);
    }

    [DataFact]
    public void ADislocatingArrowSendsAwayWhatFailsItsWillSave()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        CreatureRules.EnsureInit(w, foe); foe.BaseHitPoints = 500; foe.MaxHitPoints = 500; foe.CurrentHitPoints = 500;
        Assert.Equal(0, SoulbowRules.DislocationsLeft(w, pc));
        SoulbowRules.Choose(w, pc, Dislocator, -1);
        Assert.Equal(3, SoulbowRules.DislocationsLeft(w, pc));
        // A miss wastes it.
        pc.Locals.Ints[SoulbowRules.DislocateLocal] = 1;
        var o = Loose(w, Shot(rules, pc, foe, bow), 1);
        Assert.False(o.Hit);
        Assert.Equal(2, SoulbowRules.DislocationsLeft(w, pc));
        Assert.False(pc.Locals.Ints.ContainsKey(SoulbowRules.DislocateLocal));
        // An arrow not named does nothing.
        o = Loose(w, Shot(rules, pc, foe, bow), 19);
        Assert.True(o.Hit);
        Assert.NotNull(foe.Area);
        Assert.Equal(2, SoulbowRules.DislocationsLeft(w, pc));
        // A hit: the save fails on a natural 1 and the target is sent away (request 93), a mile off: it stays where it
        // stood, out of play.
        var stood = foe.Area;
        pc.Locals.Ints[SoulbowRules.DislocateLocal] = 1;
        o = Loose(w, Shot(rules, pc, foe, bow), 19, 1, 1, 1, 1, 1, 1);
        Assert.True(o.Hit);
        Assert.Contains("Dislocator", o.Feedback);
        Assert.Equal(1, SoulbowRules.DislocationsLeft(w, pc));
        Assert.True(foe.SentAway);
        Assert.Equal(6f, ForkSendAwaySystem.Left(foe), 1);
        Assert.Same(stood, foe.Area);
        // It is back after a round a mile.
        for (int i = 0; i < 4; i++) w.Step(1f);
        Assert.True(foe.SentAway);
        for (int i = 0; i < 4; i++) w.Step(1f);
        Assert.False(foe.SentAway);
        Assert.Equal(0f, ForkSendAwaySystem.Left(foe));
        Assert.False(foe.Plot);
        Assert.Same(stood, foe.Area);
    }

    [DataFact]
    public void ADislocatedCreatureComesBackAfterALoad()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        CreatureRules.EnsureInit(w, foe); foe.BaseHitPoints = 500; foe.MaxHitPoints = 500; foe.CurrentHitPoints = 500;
        SoulbowRules.Choose(w, pc, Dislocator, -1);
        pc.Locals.Ints[SoulbowRules.DislocateLocal] = 1;
        var stood = foe.Position;
        Loose(w, Shot(rules, pc, foe, bow), 19, 1, 1, 1, 1, 1, 1);
        Assert.True(foe.SentAway);
        var saved = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out var warnings).ToJsonString();
        Assert.Empty(warnings);
        using var g = new ModuleTransitionTests.Fixture();
        var w2 = g.Server.World;
        var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(w2, System.Text.Json.Nodes.JsonNode.Parse(saved)!.AsObject());
        Assert.Empty(restored.Warnings);
        var foe2 = w2.Get<Creature>(foe.Id)!;
        Assert.True(ForkSendAwaySystem.Left(foe2) > 0);
        for (int i = 0; i < 8; i++) w2.Step(1f);
        Assert.False(foe2.SentAway);
        Assert.Equal("old_area", foe2.Area?.ResRef);
        Assert.True(Vector3.Distance(stood, foe2.Position) < 1f);
    }

    [DataFact]
    public void ABurstAddsItsOwnElementToACritical()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        int FireOf(bool critical) => rules.Damage(Shot(rules, pc, foe, bow, Enumerable.Repeat(1, 30).ToArray()), critical).ByType.GetValueOrDefault(Fire);
        SoulbowRules.Choose(w, pc, Flaming, -1);
        int plain = FireOf(false), plainCritical = FireOf(true);
        SoulbowRules.Choose(w, pc, FlamingBurst, -1);
        Assert.Equal(plain, FireOf(false));
        Assert.Equal(plainCritical + 2, FireOf(true));                             // x3: two d10, of fire
        int physical = rules.Damage(Shot(rules, pc, foe, bow, Enumerable.Repeat(1, 30).ToArray()), true).ByType.Where(p => p.Key != Fire).Sum(p => p.Value);
        SoulbowRules.Choose(w, pc, Flaming, -1);
        Assert.Equal(physical, rules.Damage(Shot(rules, pc, foe, bow, Enumerable.Repeat(1, 30).ToArray()), true).ByType.Where(p => p.Key != Fire).Sum(p => p.Value));
    }

    [DataFact]
    public void MercyAndLuckCanBeHeldBack()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var bow = Bow(w, pc);
        var foe = Foe(w, pc);
        Assert.Equal(0, SoulbowRules.LuckyLeft(w, pc));
        SoulbowRules.Choose(w, pc, Merciful | Lucky, -1);
        Assert.Equal(1, SoulbowRules.LuckyLeft(w, pc));
        int props = SoulbowRules.Properties(Shot(rules, pc, foe, bow), bow).Count();
        Assert.Equal(SoulbowRules.HeldMerciful, SoulbowRules.Switch(pc, SoulbowRules.HeldMerciful));
        Assert.False(SoulbowRules.Merciful(Shot(rules, pc, foe, bow)));
        Assert.Equal(props - 1, SoulbowRules.Properties(Shot(rules, pc, foe, bow), bow).Count());   // the extra die goes too
        Assert.Equal(SoulbowRules.HeldMerciful | SoulbowRules.HeldLucky, SoulbowRules.Switch(pc, SoulbowRules.HeldLucky));
        Assert.False(SoulbowRules.TakeLucky(Shot(rules, pc, foe, bow)));
        Assert.Equal(0, SoulbowRules.Switch(pc, 3));
        Assert.True(SoulbowRules.Merciful(Shot(rules, pc, foe, bow)));
        Assert.True(SoulbowRules.TakeLucky(Shot(rules, pc, foe, bow)));
        Assert.Equal(0, SoulbowRules.LuckyLeft(w, pc));
        CreatureRules.Rest(w, pc);
        Assert.Equal(1, SoulbowRules.LuckyLeft(w, pc));
        Assert.Equal(0, SoulbowRules.SuppressionsLeft(w, pc));
        SoulbowRules.Choose(w, pc, Suppression, -1);
        Assert.Equal(3, SoulbowRules.SuppressionsLeft(w, pc));
    }

    [DataFact]
    public void ASpellOfAPowerScriptIsAPower()
    {
        var (f, _, w, _) = Setup(6); using var __ = f;
        var source = new MemorySource("powers");
        source.Set(ResKey.Of("spells", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  Label ImpactScript\r\n0 a psi_pow_thick\r\n1 b nw_s0_aid\r\n2 c ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();   // the world has read some tables already (a creature with no deity asks fork_psionics)
        Assert.Equal((true, false, false), (SoulbowRules.IsPower(w, 0), SoulbowRules.IsPower(w, 1), SoulbowRules.IsPower(w, 2)));
    }

    [DataFact]
    public void AMindArrowNeedsOneHandAndIsItsMakersSize()
    {
        var (f, pc, w, rules) = Setup(2); using var _ = f;
        Item Give(int baseItem, string tag)
        {
            var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
            item.Tag = tag;
            w.Register(item);
            pc.Inventory.Add(item);
            item.Possessor = pc.Id;
            return item;
        }
        pc.Feats.Add(32);                                                   // shields
        var shield = Give(14, "shield");
        var bow = Give(Longbow, SoulbowRules.BowTag);
        Assert.True(w.Inventory.Equip(pc, bow, 4));
        Assert.True(w.Inventory.Equip(pc, shield, 5));
        Assert.Same(bow, pc.Equipment[EquipSlot.RightHand]);                // a shield beside it, put on after
        Assert.True(w.Inventory.Unequip(pc, bow));
        Assert.True(bow.IsDestroyed);                                       // let go of, it is gone
        Assert.DoesNotContain(bow, pc.Inventory);
        bow = Give(Longbow, SoulbowRules.BowTag);
        Assert.True(w.Inventory.Equip(pc, bow, 4));
        Assert.Same(shield, pc.Equipment[EquipSlot.LeftHand]);              // or before
        // feats for the mind blade go for its arrows, and for no other bow
        var plain = rules.FeatAttackBonus(Shot(rules, pc, Foe(w, pc), bow), rules.Stats(bow));
        pc.Feats.Add(3602);
        Assert.Equal(plain + 1, rules.FeatAttackBonus(Shot(rules, pc, Foe(w, pc), bow), rules.Stats(bow)));
        Assert.True(rules.HasWeaponFeat(pc, rules.Stats(bow), WeaponFeat.Focus));
        Assert.False(rules.HasWeaponFeat(pc, rules.Stats(bow), WeaponFeat.Specialization));
        // another longbow still takes both hands
        var longbow = Give(Longbow, "longbow");
        pc.Feats.Add(45); pc.Feats.Add(46);
        Assert.True(w.Inventory.Equip(pc, longbow, 4));
        Assert.False(pc.Equipment.ContainsKey(EquipSlot.LeftHand));
        Assert.False(rules.HasWeaponFeat(pc, rules.Stats(longbow), WeaponFeat.Focus));
        Assert.True(bow.IsDestroyed);                                       // swapped for the longbow: gone too
        Assert.False(longbow.IsDestroyed);
        // the arrow is its maker's size
        pc.Size = 2;
        bow = Give(Longbow, SoulbowRules.BowTag);
        Assert.True(w.Inventory.Equip(pc, bow, 4));
        var shot = Shot(rules, pc, Foe(w, pc), bow);
        (int, int) Dice() { var d = ForkWeaponEnds.Of(shot, rules.Stats(bow)); return (d.NumDice, d.Die); }
        Assert.Equal((1, 6), Dice());
        pc.Size = 3;
        Assert.Equal((1, 8), Dice());
        pc.Size = 4;
        Assert.Equal((2, 6), Dice());
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal((1, 8), Dice());
    }

    [DataFact]
    public void TheSharedTableIsReadByItsSoulbowColumn()
    {
        // Bit 0 is the table's second row (cost 2) and bit 1 its first (cost 1); the Kensai's row has no Soulbow bit.
        var (f, pc, w, _) = Setup(10, shared: "2DA V2.0\n\n   Label Cost Group Type SubType CostValue Param Flag Soulbow Kensai\n"
            + "0 Speed 1 0 **** **** **** **** 1 1 ****\n"
            + "1 Wounding 2 0 **** **** **** **** 3 0 ****\n"
            + "2 Vorpal 5 0 **** **** **** **** 2 **** 0\n");
        using var _f = f;
        int budget = SoulbowRules.Plan(w, pc, 0);
        Assert.True(budget >= 3);
        Assert.Equal(budget - 2, SoulbowRules.Plan(w, pc, 1 << 0));
        Assert.Equal(budget - 3, SoulbowRules.Plan(w, pc, (1 << 0) | (1 << 1)));
        Assert.Equal(SoulbowRules.NoSuchAbility, SoulbowRules.Plan(w, pc, 1 << 2));
    }
}
