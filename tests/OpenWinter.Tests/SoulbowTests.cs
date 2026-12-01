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
    const int Bane = 1 << 0, Flaming = 1 << 1, Seeking = 1 << 2, FlamingBurst = 1 << 3, Collision = 1 << 4, Wounding = 1 << 5, Speed = 1 << 6;
    const int Fire = 256, Magical = 8;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int soulbow, int soulknife = 0)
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
            + "6 Speed 3 0 **** **** **** **** 1\n");
        w.Resources.AddFirst(source);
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
        Assert.Equal(SoulbowRules.NoSuchAbility, SoulbowRules.Plan(w, pc, 1 << 7));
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
}
