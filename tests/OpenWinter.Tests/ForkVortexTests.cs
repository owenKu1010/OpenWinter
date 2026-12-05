using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 424 item 6: the water elemental's whirlpool (MM 3.5).</summary>
public class ForkVortexTests
{
    static void Classic(World w, bool on) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = on ? 1 : 0;

    [DataFact]
    public void AnElementalBecomesAWhirlpoolUnderWaterOnceInTenMinutes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var v = w.System<ForkVortex>();
        Assert.Equal(ForkVortex.NotApplicable, v.Become(pc));                    // no OW_VORTEX
        pc.Locals.Ints[ForkVortex.Local] = 1;
        Assert.Equal(ForkVortex.NotUnderwater, v.Become(pc));
        var old = ForkVortex.Underwater;
        ForkVortex.Underwater = (_, _) => true;
        try
        {
            Assert.Equal(ForkVortex.Done, v.Become(pc));
            Assert.Equal(1, pc.Locals.Ints[ForkVortex.FormLocal]);
            Assert.False(CombatSystem.CanAttack(pc));                           // no slam in the whirlpool
            Assert.Equal(ForkVortex.Already, v.Become(pc));
            Assert.True(v.Leave(pc));
            Assert.False(pc.Locals.Ints.ContainsKey(ForkVortex.FormLocal));
            Assert.True(CombatSystem.CanAttack(pc));
            Assert.Equal(ForkVortex.NotReady, v.Become(pc));                    // once in 10 minutes
            pc.Locals.Ints[ForkVortex.ReadyLocal] = 0;
            Assert.Equal(ForkVortex.Done, v.Become(pc));
            v.Leave(pc);
            Classic(w, true);
            Assert.Equal(ForkVortex.Classic, v.Become(pc));
        }
        finally { ForkVortex.Underwater = old; }
    }

    [DataFact]
    public void ASmallerCreatureIsHurtCaughtCarriedAndMayGetOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        CreatureRules.CreatureSize(w, pc); CreatureRules.CreatureSize(w, foe);  // the rules set a creature up the first time they are asked
        pc.Classes[0].Level = 20;                                               // 10 rounds
        pc.Size = 4; foe.Size = 2;
        pc.Locals.Ints[ForkVortex.Local] = 1;
        pc.Locals.Ints[ForkVortex.DcLocal] = 99;
        pc.Locals.Strings[ForkVortex.DamageLocal] = "1";
        var combat = w.System<CombatSystem>();
        var v = w.System<ForkVortex>();
        var old = ForkVortex.Underwater;
        ForkVortex.Underwater = (_, _) => true;
        try
        {
            combat.Dice = new ScriptedDice(1, 5, 5);                            // both Reflex saves fail
            Assert.Equal(ForkVortex.Done, v.Become(pc));
            int start = foe.CurrentHitPoints;
            w.Step(0.3f);
            Assert.True(ForkVortex.Held(foe));
            Assert.Same(pc, v.HolderOf(foe));
            Assert.Equal(start - 1, foe.CurrentHitPoints);                      // the damage of the first touch
            Assert.Equal(0f, Movement.MaxSpeed(w, foe, out _));                 // it can't walk by itself
            Assert.Equal(pc.Position, foe.Position);
            Assert.Contains(foe.Effects, e => e.Tag == ForkVortex.Tag);

            combat.Dice = new ScriptedDice(1, 5);
            w.Step(6.5f);
            Assert.Equal(start - 2, foe.CurrentHitPoints);                            // hurt again each round, failed its save
            Assert.True(ForkVortex.Held(foe));

            combat.Dice = new ScriptedDice(1, 20);                              // a natural 20 gets out
            w.Step(6.5f);
            Assert.Equal(start - 3, foe.CurrentHitPoints);                            // hurt that round all the same
            Assert.False(ForkVortex.Held(foe));
            Assert.DoesNotContain(foe.Effects, e => e.Tag == ForkVortex.Tag);
            Assert.True(Movement.MaxSpeed(w, foe, out _) > 0);
            w.Step(0.3f);
            Assert.False(ForkVortex.Held(foe));                                 // not tried again while it stays in it
        }
        finally { ForkVortex.Underwater = old; }
    }

    [DataFact]
    public void ATooBigCreatureIsLeftAloneAndTheElementalMayLetGo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        CreatureRules.CreatureSize(w, pc); CreatureRules.CreatureSize(w, foe);
        pc.Classes[0].Level = 20;
        pc.Size = 4; foe.Size = 4;
        pc.Locals.Ints[ForkVortex.Local] = 1;
        pc.Locals.Ints[ForkVortex.DcLocal] = 99;
        pc.Locals.Strings[ForkVortex.DamageLocal] = "1";
        var combat = w.System<CombatSystem>();
        var v = w.System<ForkVortex>();
        var old = ForkVortex.Underwater;
        ForkVortex.Underwater = (_, _) => true;
        try
        {
            combat.Dice = new ScriptedDice(1, 5, 5, 5, 5);
            v.Become(pc);
            w.Step(0.3f);
            Assert.False(ForkVortex.Held(foe));                                 // as big as it is
            foe.Size = 3;
            pc.Position += new Vector3(5, 0, 0); w.Step(0.3f);                  // moved away: tried again on the next touch
            pc.Position -= new Vector3(5, 0, 0); w.Step(0.3f);
            Assert.True(ForkVortex.Held(foe));
            Assert.Equal(1, v.Release(pc, null));
            Assert.False(ForkVortex.Held(foe));
            Assert.Null(v.HolderOf(foe));
        }
        finally { ForkVortex.Underwater = old; }
    }

    [DataFact]
    public void ABottomWhirlpoolRaisesACloudOfSand()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        CreatureRules.CreatureSize(w, pc); CreatureRules.CreatureSize(w, foe);
        pc.Size = 4;
        pc.Locals.Ints[ForkVortex.Local] = 1;
        var v = w.System<ForkVortex>();
        var old = ForkVortex.Underwater;
        ForkVortex.Underwater = (_, _) => true;
        try
        {
            Assert.Equal(0, v.Sand(foe));
            v.Become(pc);
            Assert.Equal(0, v.Sand(foe));                                       // it does not touch the bottom
            pc.Locals.Ints[ForkVortex.SandLocal] = 1;
            Assert.Equal(20, v.Sand(foe));                                      // within 5 feet
            foe.Position = pc.Position + new Vector3(2.5f, 0, 0);
            Assert.Equal(50, v.Sand(foe));                                      // farther in
            foe.Position = pc.Position + new Vector3(4f, 0, 0);
            Assert.Equal(0, v.Sand(foe));                                       // beyond 40 ft / 4
            Assert.Equal(0, v.Sand(pc));                                        // the elemental sees out
        }
        finally { ForkVortex.Underwater = old; }
    }
}
