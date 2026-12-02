using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Ultimate Ranger: favored enemy by class level, Grace, the totem and sneak attack choices and the companion.</summary>
public class UltimateRangerTests
{
    const int Longsword = 1, UltimateRanger = 541;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("UltimateRanger");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork ultimate ranger");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {UltimateRangerRules.FeatTrack} {UltimateRanger}\n" +
            $"1 {UltimateRangerRules.FeatGrace} {UltimateRanger}\n2 {UltimateRangerRules.FeatFavored} {UltimateRanger}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = UltimateRanger, Level = level });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1f, 0, 0), 0);
        return foe;
    }

    static int FoeFeat(Creature foe) => CombatK.FavoredEnemies.First(p => p.Race == foe.Race).Feat;

    static int Damage(CreatureCombatRules rules, Creature c, GameObject target, Item weapon) =>
        rules.Damage(rules.Context(c, target, weapon, false, new ScriptedDice(1, Enumerable.Repeat(1, 40).ToArray())), false).ByType.Values.Sum();

    static Item Wield(World w, Creature c)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Longsword).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    [DataTheory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(6, 1)]
    [InlineData(7, 2)]
    [InlineData(12, 3)]
    [InlineData(22, 5)]
    public void TheFavoredEnemyBonusGrowsEveryFiveLevels(int level, int bonus)
    {
        var (f, pc, w, _) = Setup(level); using var _f = f;
        pc.Feats.Add(UltimateRangerRules.FeatFavored);
        Assert.Equal(bonus, UltimateRangerRules.FoeBonus(w, pc));
    }

    [DataFact]
    public void FavoredEnemyDamageImprovedFoeAndFoePowerAttack()
    {
        var (f, pc, w, rules) = Setup(12); using var _f = f;
        var foe = Foe(w, pc);
        var sword = Wield(w, pc);
        pc.Feats.Add(UltimateRangerRules.FeatFavored);
        int plain = Damage(rules, pc, foe, sword);
        pc.Feats.Add(FoeFeat(foe));
        Assert.Equal(plain + 3, Damage(rules, pc, foe, sword));
        pc.Feats.Add(UltimateRangerRules.FeatImprovedFoe);
        Assert.Equal(plain + 6, Damage(rules, pc, foe, sword));
        // Favored Power Attack: the penalty once more, on top of what Power Attack itself adds.
        pc.Feats.Add(CombatK.FeatPowerAttack);
        pc.ActionModes.Add(CombatK.ModePowerAttack);
        int attacking = Damage(rules, pc, foe, sword);
        pc.Feats.Add(UltimateRangerRules.FeatFoePower);
        Assert.True(Damage(rules, pc, foe, sword) > attacking);
    }

    [DataTheory]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(8, 2)]
    [InlineData(13, 3)]
    [InlineData(18, 4)]
    [InlineData(40, 4)]
    public void GraceAddsToReflexSavesOutOfHeavyArmor(int level, int bonus)
    {
        var (f, pc, w, _) = Setup(level); using var _f = f;
        int reflex = CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex);
        pc.Feats.Add(UltimateRangerRules.FeatGrace);
        Assert.Equal(bonus, UltimateRangerRules.Grace(w, pc));
        Assert.Equal(reflex + bonus, CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex));
    }

    [DataFact]
    public void ArmoredGraceLetsGraceWorkInMediumArmorOnly()
    {
        var (f, pc, w, _) = Setup(8); using var _f = f;
        pc.Feats.Add(UltimateRangerRules.FeatGrace);
        var armor = w.Items.FromBlueprint("nw_aarcl004")!;        // base AC 5: medium
        pc.Equipment[EquipSlot.Chest] = armor;
        Assert.Equal(5, CreatureRules.ArmourBaseAC(w, pc));
        Assert.Equal(0, UltimateRangerRules.Grace(w, pc));
        pc.Feats.Add(UltimateRangerRules.FeatArmoredGrace);
        Assert.Equal(2, UltimateRangerRules.Grace(w, pc));
    }

    [DataFact]
    public void DodgeAndResistWorkOnlyAgainstTheFavoredEnemy()
    {
        var (f, pc, w, _) = Setup(12); using var _f = f;
        var foe = Foe(w, pc);
        pc.Feats.Add(UltimateRangerRules.FeatFavored);
        pc.Feats.Add(UltimateRangerRules.FeatDodgeFoe);
        pc.Feats.Add(UltimateRangerRules.FeatResistFoe);
        Assert.Equal(0, UltimateRangerRules.DodgeAgainst(w, pc, foe));
        int dodge = CreatureRules.ArmorClass(w, pc, foe).Dodge, save = CreatureRules.SpellSaveBonus(w, pc, 0, foe);
        pc.Feats.Add(FoeFeat(foe));
        Assert.Equal(dodge + 3, CreatureRules.ArmorClass(w, pc, foe).Dodge);
        Assert.Equal(save + 3, CreatureRules.SpellSaveBonus(w, pc, 0, foe));
        Assert.Equal(0, UltimateRangerRules.DodgeAgainst(w, pc, null));
        Assert.Equal(0, UltimateRangerRules.SaveAgainst(w, pc, pc));
    }

    [DataFact]
    public void SneakAttackAndHideInPlainSight()
    {
        var (f, pc, w, _) = Setup(11); using var _f = f;
        Assert.Equal(0, UltimateRangerRules.SneakDice(w, pc));
        pc.Feats.Add(UltimateRangerRules.FeatSneak);
        Assert.Equal(3, UltimateRangerRules.SneakDice(w, pc));
        pc.Feats.Add(UltimateRangerRules.FeatHide);
        pc.Area!.Are.SetInt("Flags", 4);
        Assert.True(UltimateRangerRules.HidesInPlainSight(w, pc));
        pc.Area!.Are.SetInt("Flags", 5);        // natural but indoors
        Assert.False(UltimateRangerRules.HidesInPlainSight(w, pc));
        pc.Area!.Are.SetInt("Flags", 0);
        Assert.False(UltimateRangerRules.HidesInPlainSight(w, pc));
    }

    [DataTheory]
    [InlineData(4, 0)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    public void TheAnimalCompanionCountsEveryUltimateRangerLevel(int level, int companion)
    {
        var (f, pc, w, _) = Setup(level); using var _f = f;
        int before = CreatureRules.AssociateLevel(w, pc, NwRules.AssociateCompanion);
        pc.Feats.Add(UltimateRangerRules.FeatTrack);
        Assert.Equal(before + companion, CreatureRules.AssociateLevel(w, pc, NwRules.AssociateCompanion));
    }
}
