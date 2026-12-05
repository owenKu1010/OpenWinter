using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 424: sleep and stun immunity, the masteries and the push by creature locals, setting on fire and putting out.</summary>
public class ForkElementalTests
{
    static void Classic(World w, bool on) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        return foe;
    }

    static Effect Make(World w, string type) => new() { Type = EffectConstants.Of(w)["EFFECT_TYPE_" + type] };

    [DataFact]
    public void SleepAndStunImmunityComeFromTheLocals()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        Assert.False(EffectImmunity.Blocks(w, pc, Make(w, "SLEEP")));
        Assert.False(EffectImmunity.Blocks(w, pc, Make(w, "STUNNED")));
        pc.Locals.Ints[ForkElementals.ImmuneSleepLocal] = 1;
        Assert.True(EffectImmunity.Blocks(w, pc, Make(w, "SLEEP")));
        Assert.False(EffectImmunity.Blocks(w, pc, Make(w, "STUNNED")));        // each has its own
        pc.Locals.Ints[ForkElementals.ImmuneStunLocal] = 1;
        Assert.True(EffectImmunity.Blocks(w, pc, Make(w, "STUNNED")));
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunitySleep, null));
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityPoison, null));
        Classic(w, true);                                                       // the classic rules do not know them
        Assert.False(EffectImmunity.Blocks(w, pc, Make(w, "SLEEP")));
        Assert.False(EffectImmunity.Blocks(w, pc, Make(w, "STUNNED")));
    }

    static int Mastery(World w, Creature who, Creature at) =>
        SavantForm.Mastery(new AttackContext { World = w, Attacker = who, Target = at, Dice = new ScriptedDice() });

    [DataFact]
    public void TheMasteryStringGivesTheMasteries()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = Foe(w, pc);

        pc.Locals.Strings[SavantForm.MasteryLocal] = "Earth";
        Assert.Equal(1, Mastery(w, pc, foe));                                   // both on the ground
        Assert.Equal(1, SavantForm.Shove(w, pc, foe));                          // and on the bull rush check
        foe.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(-4, Mastery(w, pc, foe));
        foe.Locals.Ints.Remove(CreatureRules.FlyLocal);

        pc.Locals.Strings[SavantForm.MasteryLocal] = "water";
        Assert.Equal(-4, Mastery(w, pc, foe));                                  // on dry land

        pc.Locals.Strings[SavantForm.MasteryLocal] = "AIR";
        Assert.Equal(0, Mastery(w, foe, pc));
        foe.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(-1, Mastery(w, foe, pc));                                  // the flier hits it at -1
        Assert.Equal(0, Mastery(w, pc, foe));

        pc.Locals.Strings[SavantForm.MasteryLocal] = "Earth";
        Classic(w, true);
        Assert.Equal(0, Mastery(w, pc, foe));
        Assert.Equal(0, SavantForm.MasteryOf(w, pc));
    }

    [DataFact]
    public void TheBullRushLocalMakesThePush()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        Assert.False(SavantForm.Pushes(w, pc));
        pc.Locals.Ints[SavantForm.BullRushNoAooLocal] = 1;
        Assert.True(SavantForm.Pushes(w, pc));
        Classic(w, true);
        Assert.False(SavantForm.Pushes(w, pc));
    }

    [DataFact]
    public void FireBurnsPerRoundAndGoesOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var fire = w.System<ForkBurning>();
        pc.CurrentHitPoints = pc.MaxHitPoints;
        Assert.True(fire.Ignite(pc, 2, null));
        Assert.Equal(1, pc.Locals.Ints[ForkBurning.BurningLocal]);
        Assert.True(fire.IsBurning(pc));
        int hp = pc.CurrentHitPoints;
        w.Step(6.5f);
        Assert.True(pc.CurrentHitPoints < hp);                                  // one round of 1d6
        w.Step(6.5f);
        Assert.False(fire.IsBurning(pc));                                       // two rounds, out
        Assert.False(pc.Locals.Ints.ContainsKey(ForkBurning.BurningLocal));

        Assert.True(fire.Ignite(pc, 5, null));
        Assert.True(fire.Extinguish(pc));
        Assert.False(fire.Extinguish(pc));
        Assert.Equal(ForkBurning.NotBurning, fire.Douse(pc));

        Assert.True(fire.Ignite(pc, 5, null));
        Assert.Equal(ForkBurning.Done, fire.Douse(pc));                         // a move action puts it out
        Classic(w, true);
        Assert.False(fire.Ignite(pc, 5, null));
        Assert.Equal(ForkBurning.Classic, fire.Douse(pc));
    }

    [DataFact]
    public void ABlowIgnitesUnlessTheTargetSaves()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = Foe(w, pc);
        var fire = w.System<ForkBurning>();
        var combat = w.System<CombatSystem>();
        var ctx = new AttackContext { World = w, Attacker = foe, Target = pc, Dice = new ScriptedDice() };

        ForkElementals.OnHit(w, ctx, 5);
        Assert.False(fire.IsBurning(pc));                                       // no OW_ONHIT_IGNITE
        foe.Locals.Ints[ForkElementals.IgniteLocal] = 99;
        combat.Dice = new ScriptedDice(1, 5);                                   // a 5 on the save cannot reach DC 99
        ForkElementals.OnHit(w, ctx, 0);
        Assert.False(fire.IsBurning(pc));                                       // a blow that did no damage
        ForkElementals.OnHit(w, ctx, 5);
        Assert.True(fire.IsBurning(pc));

        foe.Locals.Ints[ForkElementals.DouseLocal] = 1;
        foe.Locals.Ints.Remove(ForkElementals.IgniteLocal);
        ForkElementals.OnHit(w, ctx, 5);
        Assert.False(fire.IsBurning(pc));                                       // a drenching blow

        foe.Locals.Ints[ForkElementals.IgniteLocal] = 99;
        combat.Dice = new ScriptedDice(1, 20);                                  // a natural 20 saves
        foe.Locals.Ints.Remove(ForkElementals.DouseLocal);
        ForkElementals.OnHit(w, ctx, 5);
        Assert.False(fire.IsBurning(pc));
    }
}
