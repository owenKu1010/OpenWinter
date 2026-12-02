using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The soulknife's mind blade (the fork's own): its bonus, magic, size, feats, proficiency, durability, dissipating and the swap from PRC8's feats.</summary>
public class SoulknifeTests
{
    const int ShortSword = 0, Longsword = 1, Rogue = 8, Magical = 8;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Soulknife");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork soulknife");
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Class\r\n0 {SoulknifeRules.FeatMindBlade} {Rogue}\r\n"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(SoulknifeRules.FeatMindBlade);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Rogue, Level = level });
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
        return item;
    }

    static Item Blade(World w, Creature c) => Wield(w, c, ShortSword, SoulknifeRules.BladeTag);

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        return foe;
    }

    static AttackContext Hit(CreatureCombatRules rules, Creature c, GameObject target, Item? weapon) =>
        rules.Context(c, target, weapon, false, new ScriptedDice(1, 10));

    [DataFact]
    public void TheBladeGainsOnePerFourLevelsAndOnePerFiveInEpic()
    {
        var (f, pc, w, rules) = Setup(3); using var _ = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Assert.True(SoulknifeRules.IsStrike(Hit(rules, pc, foe, blade)));
        Assert.Equal(0, rules.Enhancement(Hit(rules, pc, foe, blade)));
        pc.Classes[0].Level = 8;
        Assert.Equal(2, rules.Enhancement(Hit(rules, pc, foe, blade)));
        pc.Classes[0].Level = 20;
        Assert.Equal(5, rules.Enhancement(Hit(rules, pc, foe, blade)));
        pc.Classes[0].Level = 30;
        Assert.Equal(7, rules.Enhancement(Hit(rules, pc, foe, blade)));
    }

    [DataFact]
    public void TheBladeIsMagicOnlyForItsMaker()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        Assert.Equal(1, rules.DamagePower(Hit(rules, pc, foe, blade), rules.Stats(blade)));
        pc.Feats.Remove(SoulknifeRules.FeatMindBlade);
        Assert.False(SoulknifeRules.IsStrike(Hit(rules, pc, foe, blade)));
        Assert.Equal(0, rules.DamagePower(Hit(rules, pc, foe, blade), rules.Stats(blade)));
        pc.Feats.Add(SoulknifeRules.FeatMindBlade);
        var plain = Wield(w, pc, ShortSword, "nw_wswss001");
        Assert.False(SoulknifeRules.IsStrike(Hit(rules, pc, foe, plain)));
    }

    [DataFact]
    public void MindBladeFeatsCountForTheBladeOnly()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var blade = Blade(w, pc);
        Assert.False(rules.HasWeaponFeat(pc, rules.Stats(blade), WeaponFeat.Focus));
        pc.Feats.Add(SoulknifeRules.FeatFocus);
        Assert.True(rules.HasWeaponFeat(pc, rules.Stats(blade), WeaponFeat.Focus));
        Assert.False(rules.HasWeaponFeat(pc, rules.Stats(blade), WeaponFeat.Specialization));
        var plain = Wield(w, pc, ShortSword, "nw_wswss001");
        Assert.False(rules.HasWeaponFeat(pc, rules.Stats(plain), WeaponFeat.Focus));
    }

    [DataFact]
    public void TheBladeIsItsWieldersSizeOnTabletopRules()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        (int, int) Dice() { var d = ForkWeaponEnds.Of(Hit(rules, pc, foe, blade), rules.Stats(blade)); return (d.NumDice, d.Die); }
        pc.Size = 2;
        Assert.Equal((1, 4), Dice());
        pc.Size = 3;
        Assert.Equal((1, 6), Dice());
        pc.Size = 4;
        Assert.Equal((1, 8), Dice());
        var longsword = Wield(w, pc, Longsword, SoulknifeRules.BladeTag);
        var d = ForkWeaponEnds.Of(Hit(rules, pc, foe, longsword), rules.Stats(longsword));
        Assert.Equal((2, 6), (d.NumDice, d.Die));
        blade = Blade(w, pc);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal((1, 6), Dice());                                  // classic: the short sword's own die
    }

    [DataFact]
    public void TheMakerIsProficientAndTheBladeHasItsOwnDurability()
    {
        var (f, pc, w, rules) = Setup(8); using var _ = f;
        var blade = Blade(w, pc);
        Assert.True(SoulknifeRules.Proficient(w, pc, blade));
        var plain = Wield(w, pc, ShortSword, "nw_wswss001");
        Assert.False(SoulknifeRules.Proficient(w, pc, plain));
        var d = ForkSunder.Of(w, blade)!.Value;
        Assert.True(d.Hardness >= SoulknifeRules.BladeHardness);
        Assert.True(d.HitPoints >= SoulknifeRules.BladeHitPoints);
        Assert.Equal(SoulknifeRules.BladeHardness, SoulknifeRules.Durability(blade)!.Value.Hardness);
        Assert.Null(SoulknifeRules.Durability(plain));
    }

    [DataFact]
    public void TheBladeIsGoneWhenItLeavesTheHand()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        var blade = Blade(w, pc);
        w.Inventory.Unequip(pc, blade);
        Assert.False(pc.Equipment.ContainsValue(blade));
        Assert.True(blade.IsDestroyed);
        Assert.DoesNotContain(blade, w.Inventory.AllItems(pc));
    }

    [DataFact]
    public void MigrateSwapsPrcFeatsThatTheForkHasMade()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        pc.Feats.Remove(SoulknifeRules.FeatMindBlade);
        pc.Feats.AddRange([3600, 3602, 3604, 3621]);
        SoulknifeRules.Migrate(w, pc, fork => fork is SoulknifeRules.FeatMindBlade or SoulknifeRules.FeatFocus);
        Assert.Contains(SoulknifeRules.FeatMindBlade, pc.Feats);
        Assert.Contains(SoulknifeRules.FeatFocus, pc.Feats);
        Assert.DoesNotContain(3600, pc.Feats);
        Assert.DoesNotContain(3602, pc.Feats);
        Assert.DoesNotContain(3621, pc.Feats);                         // PRC8's change-hand convenience goes
        Assert.Contains(3604, pc.Feats);                               // the fork's throw isn't made yet
        // Knife to the Soul made: PRC8's goes, and its die radials with it
        pc.Feats.AddRange([3610, 3611, 3612]);
        SoulknifeRules.Migrate(w, pc, fork => fork == SoulknifeRules.FeatKnifeToTheSoul);
        Assert.Contains(SoulknifeRules.FeatKnifeToTheSoul, pc.Feats);
        Assert.DoesNotContain(3610, pc.Feats);
        Assert.DoesNotContain(3611, pc.Feats);
        Assert.DoesNotContain(3612, pc.Feats);
        Assert.Equal(1, pc.Feats.Count(x => x == SoulknifeRules.FeatMindBlade));
        // nothing made yet: PRC8's stay
        pc.Feats.Add(3603);
        SoulknifeRules.Migrate(w, pc, _ => false);
        Assert.Contains(3603, pc.Feats);
        // no soulknife levels: left alone
        pc.Classes[0].Class = 4;
        SoulknifeRules.Migrate(w, pc, _ => true);
        Assert.Contains(3603, pc.Feats);
    }

    [DataFact]
    public void SoulbowReadsTheNewMindBladeForSoulknifeLevels()
    {
        var (f, pc, w, rules) = Setup(8); using var _ = f;
        Assert.Equal(8, SoulbowRules.SoulknifeLevel(w, pc));
        Assert.Equal(2, SoulbowRules.SoulknifeBonus(w, pc));
        // and its arrows take feats taken for the new mind blade
        pc.Feats.Add(SoulbowRules.FeatMindArrow);
        pc.Feats.Add(SoulknifeRules.FeatFocus);
        var bow = Wield(w, pc, 8, SoulbowRules.BowTag);
        Assert.True(SoulbowRules.HasMindBladeFeat(w, pc, 8, WeaponFeat.Focus));
        Assert.False(SoulbowRules.HasMindBladeFeat(w, pc, 8, WeaponFeat.Specialization));
    }

    [DataFact]
    public void APsychicStrikeRidesTheBladeAgainstWhatHasAMind()
    {
        var (f, pc, w, rules) = Setup(13); using var _ = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        pc.Feats.Add(SoulknifeRules.FeatPsychicStrike);
        Assert.Equal(3, SoulknifeRules.StrikeDice(w, pc));
        Assert.Equal((0, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));          // not charged
        pc.Locals.Ints[SoulknifeRules.StrikeLocal] = 1;
        Assert.True(SoulknifeRules.Charged(w, pc));
        Assert.Equal((3, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        Assert.Contains(Magical, rules.Damage(Hit(rules, pc, foe, blade), critical: false).ByType.Keys);
        // Knife to the Soul is what was set when the blade was imbued, and needs its feat.
        pc.Locals.Ints[SoulknifeRules.StrikeLocal] = ((2 << 2) | 1) + 1;
        Assert.Equal((3, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        pc.Feats.Add(SoulknifeRules.FeatKnifeToTheSoul);
        Assert.Equal((1, NwRules.AbilityInt, 2), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        pc.Locals.Ints[SoulknifeRules.KnifeLocal] = (1 << 2) | 3;                       // set later: the next imbuing's
        Assert.Equal((1, NwRules.AbilityInt, 2), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        // the mindless feel nothing, and the strike stays charged
        foe.Race = 24;
        Assert.Equal((0, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        Assert.True(SoulknifeRules.Charged(w, pc));
        // another weapon doesn't carry it
        foe.Race = 12;
        Assert.Equal((0, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, Wield(w, pc, ShortSword, "nw_wswss001"))));
        blade = Blade(w, pc);
        SoulknifeRules.Spend(Hit(rules, pc, foe, blade));
        Assert.False(SoulknifeRules.Charged(w, pc));
    }

    [DataFact]
    public void PrcVariablesAreReadOnlyWithoutTheForksPsychicStrike()
    {
        var (f, pc, w, rules) = Setup(7); using var _ = f;
        var blade = Blade(w, pc);
        var foe = Foe(w, pc);
        pc.Locals.Ints[SoulknifeRules.PrcStrikeLocal] = 1;
        Assert.Equal((2, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));
        pc.Feats.Add(SoulknifeRules.FeatPsychicStrike);
        Assert.Equal((0, -1, 0), SoulknifeRules.Strike(Hit(rules, pc, foe, blade)));     // the fork's own isn't charged
        SoulknifeRules.Spend(Hit(rules, pc, foe, blade));
        Assert.Equal(1, pc.Locals.Ints[SoulknifeRules.PrcStrikeLocal]);                   // and spending it leaves PRC8's alone
    }

    [DataFact]
    public void AThrownBladeIsAShortSwordThatIsNotUsedUp()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var thrown = Wield(w, pc, SoulknifeRules.ThrownBlade, SoulknifeRules.BladeTag);
        var foe = Foe(w, pc);
        var a = Hit(rules, pc, foe, thrown);
        Assert.True(a.Thrown);
        Assert.True(SoulknifeRules.IsStrike(a));
        Assert.True(SoulknifeRules.KeptWhenThrown(a));
        Assert.True(SoulknifeRules.GoneWhenThrown(a));                     // tabletop: it dissipates once thrown
        Assert.Equal(30 * 0.3048f, ForkWeaponRange.Increment(w, pc, thrown), 3);   // range increment 30 feet, not a throwing axe's
        pc.Feats.Add(SoulknifeRules.FeatMultipleThrow);
        Assert.False(SoulknifeRules.GoneWhenThrown(Hit(rules, pc, foe, thrown)));
        pc.Feats.Remove(SoulknifeRules.FeatMultipleThrow);
        Assert.Equal(1, rules.Enhancement(a));
        var d = ForkWeaponEnds.Of(a, rules.Stats(thrown));
        Assert.Equal((1, 6, 2), (d.NumDice, d.Die, d.CritThreat));
        pc.Size = 2;
        d = ForkWeaponEnds.Of(Hit(rules, pc, foe, thrown), rules.Stats(thrown));
        Assert.Equal((1, 4), (d.NumDice, d.Die));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        d = ForkWeaponEnds.Of(Hit(rules, pc, foe, thrown), rules.Stats(thrown));
        Assert.Equal((1, 6, 2), (d.NumDice, d.Die, d.CritThreat));
        Assert.False(SoulknifeRules.GoneWhenThrown(Hit(rules, pc, foe, thrown)));   // classic: it stays in the hand
        Assert.Equal(0f, ForkWeaponRange.Increment(w, pc, thrown));
        // someone else's throwing axe is used up as ever
        pc.Feats.Remove(SoulknifeRules.FeatMindBlade);
        Assert.False(SoulknifeRules.KeptWhenThrown(Hit(rules, pc, foe, thrown)));
    }

    static Item WieldLeft(World w, Creature c, int baseItem, string tag)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        item.Tag = tag;
        w.Register(item);
        c.Equipment[EquipSlot.LeftHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    [DataFact]
    public void ABastardSwordBladeTakesBothHandsUntilTheExoticProficiency()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        const int BastardSword = 3;
        var blade = Wield(w, pc, BastardSword, SoulknifeRules.BladeTag);
        Assert.True(SoulknifeRules.TwoHanded(w, pc, blade));
        var bi = w.Resources.TwoDA("baseitems");
        int prof = Enumerable.Range(0, 5).Select(i => "ReqFeat" + i).Where(col => bi.ColumnIndex(col) >= 0 && !bi.IsEmpty(BastardSword, col))
            .Select(col => bi.GetInt(BastardSword, col)).First();
        pc.Feats.Add(prof);
        Assert.False(SoulknifeRules.TwoHanded(w, pc, blade));
        pc.Size = 2;                                                     // a small soulknife's longsword blade is its size: one hand
        Assert.False(SoulknifeRules.TwoHanded(w, pc, Wield(w, pc, Longsword, SoulknifeRules.BladeTag)));
        Assert.Null(SoulknifeRules.TwoHanded(w, pc, Wield(w, pc, Longsword, "plain")));
    }

    [DataFact]
    public void TwoBladesAreEachAPointLower()
    {
        var (f, pc, w, rules) = Setup(12); using var _ = f;
        var foe = Foe(w, pc);
        var right = Blade(w, pc);
        Assert.Equal(3, rules.Enhancement(Hit(rules, pc, foe, right)));
        var left = WieldLeft(w, pc, ShortSword, SoulknifeRules.BladeTag);
        Assert.Equal(2, rules.Enhancement(Hit(rules, pc, foe, right)));
        Assert.Equal(2, rules.Enhancement(rules.Context(pc, foe, left, true, new ScriptedDice(1, 10))));
    }

    [DataFact]
    public void BladesShapedAsTwoAreThrownFromBothHandsWithMultipleThrow()
    {
        var (f, pc, w, rules) = Setup(17); using var _ = f;
        var foe = Foe(w, pc);
        var thrown = Wield(w, pc, SoulknifeRules.ThrownBlade, SoulknifeRules.BladeTag);
        pc.Feats.Add(SoulknifeRules.FeatMultipleThrow);
        pc.Locals.Ints[SoulknifeRules.ShapeLocal] = SoulknifeRules.ShapePair;
        Assert.Equal(3, rules.PlanRound(pc).Count);                      // no Shape Mind Blade: one blade
        Assert.Equal(4, rules.Enhancement(Hit(rules, pc, foe, thrown)));
        pc.Feats.Add(SoulknifeRules.FeatShape);
        var round = rules.PlanRound(pc);
        Assert.Equal(4, round.Count);
        Assert.Single(round, p => p.OffHand);
        Assert.Equal(3, rules.Enhancement(Hit(rules, pc, foe, thrown)));
        Assert.NotEqual(0, rules.TwoWeaponModifier(Hit(rules, pc, foe, thrown)));
        pc.Feats.Remove(SoulknifeRules.FeatMultipleThrow);
        Assert.Single(rules.PlanRound(pc));                              // without Multiple Throw still one throw
    }

    [DataFact]
    public void BladewindIsOneBladeAttackAgainstEachFoeInReach()
    {
        var (f, pc, w, rules) = Setup(9); using var _ = f;
        Blade(w, pc);
        var near = Foe(w, pc);
        var other = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(other, pc.Area!, pc.Position + new Vector3(-1.5f, 0, 0), 0);
        var far = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(far, pc.Area!, pc.Position + new Vector3(0, 20, 0), 0);
        var results = w.System<CombatSystem>().Whirlwind(pc, false, false);
        Assert.Equal(2, results.Count);
        Assert.All(results, o => Assert.True(SoulknifeRules.IsStrike(o.Context)));
    }

    [DataFact]
    public void AThrownBladeIsGoneOnceItsThrowIsDone()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var thrown = Wield(w, pc, SoulknifeRules.ThrownBlade, SoulknifeRules.BladeTag);
        var foe = Foe(w, pc);
        w.System<CombatSystem>().Resolve(Hit(rules, pc, foe, thrown));
        Assert.True(thrown.IsDestroyed);
        Assert.Null(pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
        Assert.DoesNotContain(thrown, w.Inventory.AllItems(pc));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var kept = Wield(w, pc, SoulknifeRules.ThrownBlade, SoulknifeRules.BladeTag);
        w.System<CombatSystem>().Resolve(Hit(rules, pc, foe, kept));
        Assert.False(kept.IsDestroyed);
        Assert.Same(kept, pc.Equipment[EquipSlot.RightHand]);
    }

    [DataFact]
    public void OneThrowARoundUntilMultipleThrow()
    {
        var (f, pc, w, rules) = Setup(17); using var _ = f;
        Wield(w, pc, SoulknifeRules.ThrownBlade, SoulknifeRules.BladeTag);
        Assert.Single(rules.PlanRound(pc));
        pc.Feats.Add(SoulknifeRules.FeatMultipleThrow);
        Assert.Equal(3, rules.PlanRound(pc).Count);
        pc.Feats.Remove(SoulknifeRules.FeatMultipleThrow);
        Blade(w, pc);                                                    // in melee the blade attacks as often as ever
        Assert.Equal(3, rules.PlanRound(pc).Count);
    }
}
