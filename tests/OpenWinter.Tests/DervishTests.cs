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
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Dervish: her armour class, speed, the dance's bonuses and steps, and A Thousand Cuts.</summary>
public class DervishTests
{
    const int Scimitar = 53, Club = 28, Fighter = 4;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Dervish");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork dervish");
        int[] scaled = { DervishRules.FeatDance, DervishRules.FeatArmor, DervishRules.FeatFast };
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Class\r\n" + string.Concat(scaled.Select((x, i) => $"{i} {x} {Fighter}\r\n"))));
        source.Set(ResKey.Of("fork_levelUses", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Class Mult Add Div\r\n0 {DervishRules.FeatDance} {Fighter} 1 1 2\r\n"));
        w.Resources.AddFirst(source);
        foreach (int x in scaled) pc.Feats.Add(x);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Weapon(World w, int baseItem)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem));
        w.Register(item);
        return item;
    }

    static void Dance(Creature c) => c.Effects.Add(new Effect { Type = 1, Tag = DervishRules.DanceTag });

    static Creature Foe(World w, Creature pc, Vector3 offset)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + offset, 0);
        return foe;
    }

    [DataTheory]
    [InlineData(1, 1), InlineData(4, 1), InlineData(5, 2), InlineData(8, 2), InlineData(9, 3), InlineData(10, 3)]
    public void TheArmorBonusFollowsTheLevelAndCountsAgainstTouchAttacks(int level, int bonus)
    {
        var (f, pc, w, rules) = Setup(level); using var _ = f;
        Assert.Equal(bonus, DervishRules.ArmorBonus(w, pc));
        var foe = Foe(w, pc, new(2, 0, 0));
        var touch = rules.Context(foe, pc, null, false, new ScriptedDice());
        touch.Touch = true;
        int with = rules.ArmorClass(touch);
        pc.Feats.Remove(DervishRules.FeatArmor);
        Assert.Equal(with - bonus, rules.ArmorClass(touch));
    }

    [DataFact]
    public void AShieldOrALoadTakesTheArmorBonusAway()
    {
        var (f, pc, w, _) = Setup(5); using var __ = f;
        pc.LoadStage = 1;
        Assert.Equal(0, DervishRules.ArmorBonus(w, pc));
        Assert.Equal(1f, DervishRules.SpeedFactor(w, pc));
        pc.LoadStage = 0;
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, 14);                // a small shield
        Assert.Equal(0, DervishRules.ArmorBonus(w, pc));
        Assert.True(DervishRules.SpeedFactor(w, pc) > 1f);               // a shield doesn't slow her
    }

    [DataFact]
    public void FastMovementGrowsByFiveFeetAtSecondFifthAndEighthLevel()
    {
        foreach (var (level, feet) in new[] { (1, 0), (2, 5), (4, 5), (5, 10), (7, 10), (8, 15), (10, 15) })
        {
            var (f, pc, w, _) = Setup(level); using var __ = f;
            Assert.Equal(1f + feet / 30f, DervishRules.SpeedFactor(w, pc), 3);
        }
    }

    [DataFact]
    public void ElaborateParryNeedsTheFeatAndADefensiveMode()
    {
        var (f, pc, w, _) = Setup(7); using var __ = f;
        int plain = DervishRules.ArmorBonus(w, pc);
        pc.ActionModes.Add(CombatK.ModeExpertise);
        Assert.Equal(plain, DervishRules.ArmorBonus(w, pc));
        pc.Feats.Add(DervishRules.FeatParry);
        Assert.Equal(plain + 4, DervishRules.ArmorBonus(w, pc));
    }

    [DataFact]
    public void UsesADayAreOneAndOneMoreAtEachOddLevel()
    {
        foreach (var (level, uses) in new[] { (1, 1), (2, 1), (3, 2), (5, 3), (7, 4), (9, 5), (10, 5) })
        {
            var (f, pc, w, _) = Setup(level); using var __ = f;
            Assert.Equal(uses, ForkClassRules.LevelUses(w, pc, DervishRules.FeatDance, 1));
        }
    }

    [DataFact]
    public void TheDanceAddsToAttackAndDamageWithASlashingWeaponOnly()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var foe = Foe(w, pc, new(2, 0, 0));
        var blade = Weapon(w, Scimitar);
        var a = rules.Context(pc, foe, blade, false, new ScriptedDice());
        int plain = rules.AttackBonus(a);
        Assert.Equal(0, DervishRules.DanceBonus(w, a, rules.Stats(blade)));
        Dance(pc);
        Assert.Equal(plain + 3, rules.AttackBonus(a));                   // 1st, 3rd and 5th level
        var b = rules.Context(pc, foe, Weapon(w, Club), false, new ScriptedDice());
        Assert.Equal(0, DervishRules.DanceBonus(w, b, rules.Stats(b.Weapon)));
    }

    [DataFact]
    public void AnOffHandScimitarIsLightForADervish()
    {
        var (f, pc, w, rules) = Setup(1); using var _ = f;
        pc.Equipment[EquipSlot.RightHand] = Weapon(w, Scimitar);
        pc.Equipment[EquipSlot.LeftHand] = Weapon(w, Scimitar);
        var a = rules.Context(pc, Foe(w, pc, new(2, 0, 0)), pc.Equipment[EquipSlot.RightHand], false, new ScriptedDice());
        int heavy = rules.TwoWeaponModifier(a);
        pc.Feats.Add(DervishRules.FeatSlashing);
        Assert.Equal(heavy + 2, rules.TwoWeaponModifier(a));
        Assert.True(rules.Finessable(pc, rules.Stats(Scimitar)));
    }

    [DataFact]
    public void ADancerMovesFiveFeetBeforeEachAttackWithoutGoingStraightBack()
    {
        var (f, pc, w, _) = Setup(1); using var __ = f;
        pc.Position = new Vector3(10, 10, pc.Position.Z);
        var foe = Foe(w, pc, new(1.5f, 0, 0));
        var planned = new PlannedAttack();
        Assert.True(DervishRules.StepToStrike(w, pc, foe, planned, 2));   // not dancing: no step
        Assert.Equal(0, pc.DanceMoved);
        Dance(pc);
        var combat = w.System<CombatSystem>();
        var spots = new List<Vector2> { new(pc.Position.X, pc.Position.Y) };
        for (int i = 0; i < 6; i++)
        {
            Assert.True(DervishRules.StepToStrike(w, pc, foe, planned, 6 - i));
            var here = new Vector2(pc.Position.X, pc.Position.Y);
            Assert.Equal(FiveFootStep.Reach, Vector2.Distance(spots[^1], here), 2);
            if (spots.Count > 1) Assert.True(Vector2.Distance(spots[^2], here) > FiveFootStep.Reach / 2);
            Assert.True(Vector2.Distance(here, new(foe.Position.X, foe.Position.Y)) <= combat.MeleeReach(pc, foe));
            spots.Add(here);
        }
        Assert.False(DervishRules.StepToStrike(w, pc, foe, planned, 1));   // thirty feet are danced
        DervishRules.StartRound(w, pc, new());
        Assert.True(DervishRules.StepToStrike(w, pc, foe, planned, 1));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var at = pc.Position;
        Assert.True(DervishRules.StepToStrike(w, pc, foe, planned, 1));    // classic rules: no step
        Assert.Equal(at, pc.Position);
    }

    [DataFact]
    public void ATumbleOfFifteenIsTakenWithoutARollByMovementMastery()
    {
        var (f, pc, w, _) = Setup(1); using var __ = f;
        var skills = w.System<SkillSystem>();
        pc.Skills[SkillIds.Tumble] = 10;
        pc.Feats.Add(DervishRules.FeatMastery);
        int dc = 10 + skills.Bonus(pc, SkillIds.Tumble);
        for (int i = 0; i < 40; i++)
        {
            var r = skills.Check(pc, SkillIds.Tumble, dc, feedback: false);
            Assert.True(r.Success);
            Assert.Equal(10, r.Roll);
        }
    }

    [DataFact]
    public void AThousandCutsDoublesOneRoundOfOrdinaryAttacks()
    {
        var (f, pc, w, _) = Setup(10); using var __ = f;
        List<PlannedAttack> Plan() => new() { new(), new() { Penalty = 5 }, new() { Extra = true }, new() { OffHand = true } };
        Assert.Equal(4, DervishRules.StartRound(w, pc, Plan()).Count);
        pc.Effects.Add(new Effect { Type = 1, Tag = DervishRules.CutsTag });
        var round = DervishRules.StartRound(w, pc, Plan());
        Assert.Equal(7, round.Count);                                     // all but the extra attack
        Assert.Equal(new[] { 0, 0, 5, 5, 0, 0, 0 }, round.Select(p => p.Penalty));
        Assert.Equal(3, round.Count(p => p.NoStep));
        Assert.Equal(4, DervishRules.StartRound(w, pc, Plan()).Count);    // over with the next round
        Assert.DoesNotContain(pc.Effects, e => e.Tag == DervishRules.CutsTag);
    }
}
