using System.Numerics;
using System.Text.Json.Nodes;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Time Stop by the 3.5 text: only the caster acts, and nothing she does touches anyone until it ends.</summary>
public class ForkTimeStopTests
{
    const int TimeStop = 185;

    static (ModuleTransitionTests.Fixture F, Creature Pc, Creature Goblin, World W) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Stopper");
        var w = f.Server.World;
        w.Module.Locals.Ints[ForkRandomWeather.HoursVariable] = -1;   // no random weather: a rolled storm keeps the goblin from walking
        var pc = session.Creature!;
        var goblin = Goblin(w, pc, 6);
        w.Module.Locals.Objects["zz_t"] = goblin.Id;
        w.Module.Locals.Objects["zz_pc"] = pc.Id;
        return (f, pc, goblin, w);
    }

    static Creature Goblin(World w, Creature pc, float east)
    {
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(east, 0, 0), 0);
        goblin.Scripts.Clear();
        Tough(w, goblin);
        return goblin;
    }

    static void Tough(World w, Creature c)
    {
        CreatureRules.EnsureInit(w, c);
        c.BaseHitPoints = c.MaxHitPoints = 500;
        CreatureRules.SyncHitPoints(w, c);
        c.CurrentHitPoints = 500;
    }

    static void Run(ModuleTransitionTests.Fixture f, double seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate); }

    static void Script(World w, uint self, string body, World? also = null)
    {
        string name = "zz_" + Guid.NewGuid().ToString("N")[..8];
        var code = NssCompiler.Compile("void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); object pc = GetLocalObject(GetModule(), \"zz_pc\"); " + body + " }",
            name, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
        also?.Scripts!.Register(name, new NcsProgram(name, code!));      // a world the game is loaded into
        w.Scripts.Run(name, self);
    }

    static void Stop(World w, Creature c, float seconds = 18) =>
        Script(w, c.Id, $"ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectTimeStop(), OBJECT_SELF, {seconds:0.0});");

    [DataTheory]
    [InlineData("EffectTimeStop()")]
    [InlineData("EffectAreaOfEffect(140)")]
    public void OnlyTheCasterActsWhileItLasts(string effect)
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Script(w, pc.Id, $"ApplyEffectToObject(DURATION_TYPE_TEMPORARY, {effect}, OBJECT_SELF, 12.0);");
        Assert.True(goblin.OutOfTime);
        Assert.False(pc.OutOfTime);
        Assert.False(CombatVision.Helpless(pc));
        Assert.True(CombatVision.Helpless(goblin));
        Assert.Empty(w.AllObjects.OfType<AreaOfEffect>());
        var at = goblin.Position;
        goblin.Actions.Add(new MoveAction { Target = at + new Vector3(5, 0, 0), Run = true });
        Run(fx, 11);
        Assert.Equal(at, goblin.Position);
        Run(fx, 8);
        Assert.False(goblin.OutOfTime);
        Assert.NotEqual(at, goblin.Position);
        Assert.Equal(0, w.ActGates.Count);
    }

    [DataFact]
    public void ImmunityAndOnesOwnTimeStopKeepACreatureFree()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        var immune = Goblin(w, pc, 9);
        Script(w, immune.Id, "ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectTimeStopImmunity(), OBJECT_SELF);");
        Stop(w, pc, 6);
        Stop(w, immune, 12);
        Assert.Equal((true, false, false), (goblin.OutOfTime, immune.OutOfTime, pc.OutOfTime));
        Run(fx, 8);
        Assert.Equal((true, true), (goblin.OutOfTime, pc.OutOfTime));       // the other's lasts longer
        Run(fx, 6);
        Assert.Equal((false, false), (goblin.OutOfTime, pc.OutOfTime));
    }

    [DataFact]
    public void ClassicRulesHaveNone()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Stop(w, pc);
        Assert.False(goblin.OutOfTime);
        Assert.DoesNotContain(pc.Effects, e => e.Type == CombatK.EffectTimeStop);
        Script(w, pc.Id, "ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(140), OBJECT_SELF, 12.0);");
        Assert.False(goblin.OutOfTime);
    }

    [DataFact]
    public void WhatSheDoesTouchesNobodyAndHerDelayedSpellsComeAfterwards()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Stop(w, pc, 6);
        Script(w, pc.Id, "ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(50), t); ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectBlindness(), t, 60.0); "
            + "DelayCommand(9.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(30), t));");
        HitPoints.Damage(w, goblin, pc.Id, new Dictionary<int, int> { [1] = 40 });
        Assert.Equal(500, goblin.CurrentHitPoints);
        pc.Actions.Add(new AttackAction { Target = goblin.Id });
        Run(fx, 4);
        Assert.Equal(500, goblin.CurrentHitPoints);
        Assert.Empty(pc.Actions);
        Run(fx, 8);
        Assert.Equal(470, goblin.CurrentHitPoints);
        Assert.DoesNotContain(goblin.Effects, e => e.Type == CombatK.EffectBlindness);
        Script(w, pc.Id, "ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(20), t);");
        Assert.Equal(450, goblin.CurrentHitPoints);
    }

    [DataFact]
    public void NoTimePassesForTheOthersEffects()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Script(w, goblin.Id, "ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectBlindness(), OBJECT_SELF, 8.0);");
        Run(fx, 2);
        Stop(w, pc, 12);
        Run(fx, 11);
        Assert.Contains(goblin.Effects, e => e.Type == CombatK.EffectBlindness);
        Run(fx, 5);                                                        // 1 s of it and 4 s of its own time
        Assert.Contains(goblin.Effects, e => e.Type == CombatK.EffectBlindness);
        Run(fx, 4);
        Assert.DoesNotContain(goblin.Effects, e => e.Type == CombatK.EffectBlindness);
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatWasUnderWayWaitsForTheEnd(bool saved)
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        using var gx = new ModuleTransitionTests.Fixture();
        Tough(w, pc);
        Script(w, goblin.Id, "DelayCommand(2.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(30), pc)); DelayCommand(2.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(25), OBJECT_SELF));", gx.Server.World);
        Stop(w, pc, 9);
        Run(fx, 5);
        Assert.Equal((500, 500), (pc.CurrentHitPoints, goblin.CurrentHitPoints));
        var (at, last) = (fx, w);
        if (saved)
        {
            var text = WorldSnapshot.Capture(w, out var lost).ToJsonString();
            var restored = WorldSnapshot.Apply(gx.Server.World, (JsonObject)JsonNode.Parse(text)!);
            Assert.Empty(lost);
            Assert.Empty(restored.Warnings);
            (at, last) = (gx, gx.Server.World);
            Run(at, 1);
            Assert.True(((Creature)last.Get(goblin.Id)!).OutOfTime);
            Assert.Equal(1, last.ActGates.Count);
            Assert.Equal(500, ((Creature)last.Get(pc.Id)!).CurrentHitPoints);
        }
        Run(at, saved ? 6 : 7);                                          // its own 2 s come after the 9 s it was held
        Assert.Equal((470, 475), (((Creature)last.Get(pc.Id)!).CurrentHitPoints, ((Creature)last.Get(goblin.Id)!).CurrentHitPoints));
    }

    /// <summary>What a stopped creature had queued for itself waits too (ActHold.Commands).</summary>
    [DataFact]
    public void TheirOwnDelayedCommandsWait()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Tough(w, pc);
        Script(w, goblin.Id, "DelayCommand(2.0, SetLocalInt(OBJECT_SELF, \"zz_n\", 1));");
        Stop(w, pc, 9);
        Run(fx, 5);
        Assert.Equal(0, goblin.Locals.Ints.GetValueOrDefault("zz_n"));
        Run(fx, 8);
        Assert.Equal(1, goblin.Locals.Ints.GetValueOrDefault("zz_n"));
    }

    [DataFact]
    public void HerCloudWorksOnThemOnlyAfterwardsAndOneAlreadyThereOnlyOnHer()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Tough(w, pc);
        pc.Scripts.Clear();
        const string loop = "void main() { object o = GetFirstInPersistentObject(); while (GetIsObjectValid(o)) { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(10), o); o = GetNextInPersistentObject(); } }";
        var code = NssCompiler.Compile(loop, "zz_hb", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("zz_hb", new NcsProgram("zz_hb", code!));
        // a fog 5 m across between the two, in it both
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        Script(w, goblin.Id, "ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"****\", \"zz_hb\", \"****\"), GetLocation(OBJECT_SELF), 60.0);");
        Run(fx, 1);
        Assert.Equal(2, w.AllObjects.OfType<AreaOfEffect>().Single().Inside.Count);
        Stop(w, pc, 10);
        Run(fx, 9);
        Assert.True(pc.CurrentHitPoints < 500);
        Assert.Equal(500, goblin.CurrentHitPoints);
        foreach (var aoe in w.AllObjects.OfType<AreaOfEffect>().ToList()) w.Destroy(aoe);
        Run(fx, 2);
        Stop(w, pc, 10);
        Script(w, pc.Id, "ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"****\", \"zz_hb\", \"****\"), GetLocation(OBJECT_SELF), 60.0);");
        Run(fx, 9);
        Assert.Equal(500, goblin.CurrentHitPoints);
        Run(fx, 10);
        Assert.True(goblin.CurrentHitPoints < 500);
    }

    [DataFact]
    public void ASpellAtSomeoneOutOfTimeIsRefused()
    {
        var (fx, pc, goblin, w) = Setup(); using var _ = fx;
        Stop(w, pc, 12);
        foreach (var (target, starts) in new[] { (goblin.Id, false), (pc.Id, true) })
        {
            pc.Actions.Clear();
            pc.Actions.Add(new CastSpellAction { Spell = 102, Target = target, TargetLocation = pc.Location, Cheat = true });
            Run(fx, 0.5);
            Assert.Equal(starts, pc.Actions.Count > 0);
        }
    }
}
