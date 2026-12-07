using System.Numerics;
using System.Text;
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

    [DataFact]
    public void APlantShrugsOffTheMindPoisonSleepParalysisStunCritsSneakAttacksAndAnothersPolymorph()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var foe = Foe(w, pc);
        Assert.False(ForkPlantTraits.Is(w, foe));
        Assert.False(EffectImmunity.Blocks(w, foe, Make(w, "SLEEP")));
        foe.Locals.Strings["OW_TYPE"] = "Plant";                                // the test data has no PRC race row 52
        Assert.True(ForkPlantTraits.Is(w, foe));
        foreach (var t in new[] { "SLEEP", "STUNNED", "PARALYZE", "CHARMED", "DOMINATED", "CONFUSED", "DAZED", "FRIGHTENED", "POISON" })
            Assert.True(EffectImmunity.Blocks(w, foe, Make(w, t)), t);
        Assert.False(EffectImmunity.Blocks(w, foe, Make(w, "KNOCKDOWN")));      // a plant still falls over
        Assert.False(EffectImmunity.Blocks(w, foe, Make(w, "DISEASE")));
        Assert.True(CreatureRules.IsImmune(w, foe, NwRules.ImmunityCriticalHit, pc));
        Assert.True(CreatureRules.IsImmune(w, foe, NwRules.ImmunitySneakAttack, pc));

        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        Effect Poly(Creature by)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = k.Magical, ScriptId = fx.NextId(), Creator = by.Id };
            e.Ints[0] = 21;
            fx.Apply(e, k.Permanent, foe, 0);
            return e;
        }
        Poly(pc);
        Assert.Null(foe.PolymorphForm);                                         // another's polymorph doesn't take
        Poly(foe);
        Assert.NotNull(foe.PolymorphForm);                                      // its own does
        fx.EndPolymorphNow(foe);

        foe.Locals.Ints[ForkPlantTraits.OffLocal] = -1;                         // the module can take them away
        Assert.False(EffectImmunity.Blocks(w, foe, Make(w, "SLEEP")));
        foe.Locals.Ints.Remove(ForkPlantTraits.OffLocal);
        Classic(w, true);                                                       // the classic rules do not know them
        Assert.False(EffectImmunity.Blocks(w, foe, Make(w, "STUNNED")));
        Assert.False(CreatureRules.IsImmune(w, foe, NwRules.ImmunityCriticalHit, pc));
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

    [DataFact]
    public void ADouseBlowDispelsTheMagicalFireOnTheTarget()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("douse");
        src.Set(ResKey.Of("prc_spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Descriptor\n0 Plain ****\n1 Burning 400\n2 Frosty 8\n"));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        var att = new Creature { RulesInitialised = true, BaseHitPoints = 20, CurrentHitPoints = 20, MaxHitPoints = 20 };
        var target = new Creature { RulesInitialised = true, BaseHitPoints = 20, CurrentHitPoints = 20, MaxHitPoints = 20 };
        w.Register(att); w.Register(target);
        var k = EffectConstants.Of(w);
        Effect Spell(int id, int level) => new() { Type = k["EFFECT_TYPE_ATTACK_INCREASE"], SubType = k.Magical, SpellId = id, CasterLevel = level, Creator = att.Id, Ints = { [0] = 1 } };
        var fx = w.System<EffectSystem>();
        fx.Apply(Spell(1, 1), k.Temporary, target, 60);
        fx.Apply(Spell(2, 1), k.Temporary, target, 60);
        Assert.Equal(0, fx.DispelSpells(target, 0, _ => false));
        Assert.Equal(1, fx.DispelSpells(target, 40, id => id == 1));          // d20 + 40 beats 11 + 1
        Assert.DoesNotContain(target.Effects, e => e.SpellId == 1);
        Assert.Contains(target.Effects, e => e.SpellId == 2);
        fx.Apply(Spell(1, 30), k.Temporary, target, 60);
        Assert.Equal(0, ForkElementals.DouseMagicFire(w, att, target));      // its Hit Dice are too few for caster level 30
        Assert.Contains(target.Effects, e => e.SpellId == 1);
        att.Locals.Ints[ForkElementals.DouseLocal] = 1;
        target.Locals.Ints[EffectSystem.DispelDcLocal] = -100;               // as if it were easy
        Assert.Equal(1, ForkElementals.DouseMagicFire(w, att, target));
        Assert.DoesNotContain(target.Effects, e => e.SpellId == 1);
        Assert.Contains(target.Effects, e => e.SpellId == 2);                // frost is no fire
    }

    [DataFact]
    public void AWhirlwindCatchesSmallerCreaturesAndSetsThemDown()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elemental");
        var w = f.Server.World; var pc = session.Creature!;
        Classic(w, false);
        var whirl = w.System<ForkWhirlwind>();
        var carry = w.System<ForkCarrySystem>();
        var combat = w.System<CombatSystem>();
        pc.Size = 4;
        Assert.Equal(ForkWhirlwind.NotApplicable, whirl.Start(pc));                // no OW_WHIRLWIND
        pc.Locals.Ints[ForkWhirlwind.WhirlwindLocal] = 1;
        Classic(w, true);
        Assert.Equal(ForkWhirlwind.Classic, whirl.Start(pc));
        Classic(w, false);
        var foe = Foe(w, pc);
        CreatureRules.EnsureInit(w, foe);
        foe.BaseHitPoints = foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        combat.Dice = new ScriptedDice(1, Enumerable.Repeat(1, 500).ToArray());      // every roll is a 1: every save fails
        pc.Classes[0].Level = 8;                                                     // 4 rounds as a whirlwind
        Assert.True(CombatSystem.CanAttack(pc));
        Assert.Equal(ForkWhirlwind.Done, whirl.Start(pc));
        Assert.Equal(ForkWhirlwind.AlreadyOn, whirl.Start(pc));
        Assert.True(ForkWhirlwind.Whirling(pc));
        Assert.False(CombatSystem.CanAttack(pc));                                  // no slam attacks meanwhile
        Assert.Equal((16, 2, 6), whirl.Strength(pc));                              // Large
        w.Step(0.3f);
        Assert.Same(pc, carry.CarrierOf(foe));
        Assert.True(foe.CurrentHitPoints < 500);                                   // the first save failed: damage
        int hp = foe.CurrentHitPoints;
        w.Step(6.5f);
        Assert.True(foe.CurrentHitPoints < hp);                                    // and every round
        // On the ground it raises dust: concealment round it, none far off or for the whirlwind itself; and the creature it caught is caught up (Concentration to cast).
        Assert.True(ForkWhirlwind.Caught(foe));
        Assert.Equal(40f, ForkWhirlwind.HeightFeet(pc));                           // Large: 40 feet tall
        Assert.Equal(0, whirl.Dust(pc));
        foe.Position = pc.Position + new System.Numerics.Vector3(1f, 0, 0);
        Assert.True(whirl.Dust(foe) is 20 or 50);
        foe.Position = pc.Position + new System.Numerics.Vector3(30f, 0, 0);
        Assert.Equal(0, whirl.Dust(foe));
        Assert.True(whirl.End(pc));
        Assert.Null(carry.CarrierOf(foe));
        Assert.False(ForkWhirlwind.Whirling(pc));
        Assert.True(CombatSystem.CanAttack(pc));
        Assert.Equal(ForkWhirlwind.NotReady, whirl.Start(pc));                     // once every 10 minutes
        Assert.False(whirl.End(pc));
    }
}
