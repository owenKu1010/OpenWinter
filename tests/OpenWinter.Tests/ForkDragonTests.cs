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
}
