using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Burrowers at blows under the ground, and spider climbers on the ceiling.</summary>
public class ForkBurrowFightTests
{
    static (World W, Creature Pc, Creature Dragon, Creature Foe) Setup(ModuleTransitionTests.Fixture f, bool classic, float apart)
    {
        var (session, _) = f.Join("Digger");
        var w = f.Server.World; var pc = session.Creature!;
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        CreatureRules.EnsureInit(w, pc);
        pc.Area!.Are.SetInt("Flags", 4);                       // natural ground
        var dragon = Add(w, pc, "x0_wyrmling_red", 2);
        var foe = Add(w, pc, "x0_wyrmling_blu", 2 + apart);
        w.Factions.SetTemporary(foe, dragon, 0, false, 0);
        w.Factions.SetTemporary(dragon, foe, 0, false, 0);
        Assert.True(w.Factions.IsEnemyOf(dragon, foe));
        return (w, pc, dragon, foe);
    }

    static Creature Add(World w, Creature pc, string blueprint, float away)
    {
        var c = w.Creatures.FromBlueprint(blueprint)!;
        w.AddToArea(c, pc.Area!, pc.Position + new Vector3(away, 0, 0), 0);
        CreatureRules.EnsureInit(w, c);
        c.MaxHitPoints = c.CurrentHitPoints = 1000;
        c.Locals.Ints[CreatureRules.BurrowSpeedLocal] = 20;
        return c;
    }

    static void Bury(params Creature[] all)
    {
        foreach (var c in all)
        {
            c.Locals.Ints[CreatureRules.BurrowingLocal] = 1;
            c.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
        }
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHuntingDragonGoesUnderAfterAFoeItFeels(bool classic)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, _, dragon, foe) = Setup(f, classic, 3);
        Bury(foe);
        dragon.Locals.Ints["OW_BLINDSENSE"] = 60;
        CreatureRules.StepBurrow(w, dragon);
        Assert.False(CreatureRules.IsBurrowing(dragon));       // not told to hunt
        dragon.Locals.Ints[ForkBurrow.HuntsLocal] = 2;
        CreatureRules.StepBurrow(w, dragon);
        Assert.True(CreatureRules.IsBurrowing(dragon));
        CreatureRules.StepBurrow(w, dragon);
        Assert.Equal(foe.Id, Assert.IsType<AttackAction>(dragon.Actions[0]).Target);
        Assert.True(ForkBurrow.FightingBelow(dragon));
        Assert.True(CombatSystem.CanAttack(dragon));
    }

    [DataFact]
    public void WithoutASenseForItTheFoeIsNotFound()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, _, dragon, foe) = Setup(f, false, 6);
        Bury(foe);
        dragon.Locals.Ints[ForkBurrow.HuntsLocal] = 2;
        CreatureRules.StepBurrow(w, dragon);
        Assert.False(CreatureRules.IsBurrowing(dragon));
    }

    [DataFact]
    public void TheySwingAtEachOtherUnderTheGroundAndNobodyAboveIsTouched()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, dragon, foe) = Setup(f, false, 1.5f);
        pc.Plot = false;
        Bury(dragon, foe);
        dragon.Locals.Ints["OW_BLINDSENSE"] = 60;
        dragon.Locals.Ints[ForkBurrow.HuntsLocal] = 2;
        var combat = w.System<CombatSystem>();
        for (int i = 0; i < 60 * 30 && (foe.CurrentHitPoints == 1000 || dragon.CurrentHitPoints == 1000); i++) w.Step(1f / 30);
        Assert.True(CreatureRules.IsBurrowing(dragon) && CreatureRules.IsBurrowing(foe));
        Assert.True(foe.CurrentHitPoints < 1000, "the dragon never hit");
        Assert.True(dragon.CurrentHitPoints < 1000, "the foe never bit back");
        Assert.Equal(pc.MaxHitPoints, pc.CurrentHitPoints);
        Assert.Equal(dragon.Id, combat.TargetOf(foe));
    }

    [DataFact]
    public void AboveAndBelowAreOutOfEachOthersReach()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, _, dragon, foe) = Setup(f, false, 1.5f);
        Assert.False(ForkBurrow.Apart(dragon, foe));
        Bury(foe);
        Assert.True(ForkBurrow.Apart(dragon, foe));
        Assert.False(ForkBurrow.EngageBelow(w, dragon, foe));  // from above
        Bury(dragon);
        Assert.False(ForkBurrow.Apart(dragon, foe));
        Assert.True(ForkBurrow.EngageBelow(w, dragon, foe));
        foe.Locals.Ints.Remove(CreatureRules.BurrowingLocal);
        Assert.False(ForkBurrow.FightingBelow(dragon));
        Assert.False(CombatSystem.CanAttack(dragon));
    }

    [DataFact]
    public void SentDownByHandItStaysDownThoughToldToHunt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, _, dragon, foe) = Setup(f, false, 6);
        w.Destroy(foe);
        dragon.Locals.Ints[ForkBurrow.HuntsLocal] = 2;
        dragon.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
        for (int i = 0; i < 3; i++) CreatureRules.StepBurrow(w, dragon);
        Assert.True(CreatureRules.IsBurrowing(dragon));
    }

    // ------------------------------------------------------------------ The ceiling
    static (World W, Creature C) Climber(ModuleTransitionTests.Fixture f, int flags, bool classic = false)
    {
        var (w, pc, dragon, foe) = Setup(f, classic, 1.5f);
        w.Destroy(foe);
        pc.Area!.Are.SetInt("Flags", flags);
        dragon.Locals.Ints[CreatureRules.ClimbLocal] = 1;
        dragon.Locals.Ints[CreatureRules.CeilingLocal] = 1;
        return (w, dragon);
    }

    static void Rise(World w, Creature c)
    {
        for (int i = 0; i < 100; i++) { CreatureRules.StepCling(w, c); CreatureRules.StepAltitude(c, 0.05f); }
    }

    [DataTheory]
    [InlineData(1, true)]          // indoors
    [InlineData(2, true)]          // underground
    [InlineData(4, false)]         // under the sky
    public void OnlyUnderARoofIsThereACeilingToClingTo(int flags, bool clings)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Climber(f, flags);
        Rise(w, c);
        Assert.Equal(clings, CreatureRules.IsClinging(c));
        Assert.Equal(clings ? CreatureRules.CeilingHeight : 0, c.FlightAltitude);
        Assert.Equal(clings ? 180f : 0f, c.VisualTransforms?.GetValueOrDefault((0, 21))?.To ?? 0f);
        if (!clings) { Assert.DoesNotContain(CreatureRules.CeilingLocal, c.Locals.Ints.Keys); return; }
        c.Locals.Ints.Remove(CreatureRules.CeilingLocal);
        Rise(w, c);
        Assert.False(CreatureRules.IsClinging(c));
        Assert.Equal(0, c.FlightAltitude);
        Assert.Equal(0f, c.VisualTransforms![(0, 21)].To);
        Assert.Equal(1000, c.CurrentHitPoints);                // climbed down, not fallen
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHelplessClimberFalls(bool classic)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Climber(f, 1, classic);
        Rise(w, c);
        c.Effects.Add(new Effect { Type = CombatK.EffectParalyze });
        CreatureRules.StepCling(w, c);
        Assert.False(CreatureRules.IsClinging(c));
        Assert.Equal(0, c.FlightAltitude);
        if (classic) Assert.Equal(1000, c.CurrentHitPoints);
        else Assert.InRange(c.CurrentHitPoints, 994, 999);
    }

    [DataFact]
    public void ItClimbsDownToAFoeItCanReachOnFoot()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Climber(f, 1);
        Rise(w, c);
        var foe = Add(w, c, "nw_ogre01", 10);
        w.System<CombatSystem>().State(c).Target = foe.Id;
        CreatureRules.StepCling(w, c);
        Assert.True(CreatureRules.IsClinging(c));
        foe.Position = c.Position + new Vector3(1, 0, 0);
        CreatureRules.StepCling(w, c);
        Assert.False(CreatureRules.IsClinging(c));
    }
}
