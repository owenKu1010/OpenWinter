using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Spells kept up by concentration (PHB 3.5 p.69-70, p.170): each round's action, breaking it, lingering, taking it over.</summary>
public class ForkConcentrationTests
{
    const int Spell = 102;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc, EffectConstants K) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Caster");
        var w = f.Server.World;
        return (f, w, session.Creature!, EffectConstants.Of(w));
    }

    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    static void Mark(World w, EffectConstants k, Creature on, Creature by, string tag) =>
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Ints = { [0] = 2 }, Creator = by.Id, Tag = tag }, k.Permanent, on, 0);

    [DataFact]
    public void EachRoundCostsTheStandardActionAndEndingRemovesTheSpell()
    {
        var (f, w, pc, k) = Setup(); using var _ = f;
        Mark(w, k, pc, pc, "detect");
        Mark(w, k, pc, pc, "other");
        Assert.True(ForkConcentration.Begin(w, pc, "detect", Spell, 1));
        Assert.Equal("detect", ForkConcentration.Current(pc)!.Tag);
        Run(f, 6.5f);
        Assert.Equal(1, pc.Locals.Ints[ForkConcentration.RoundLocal]);
        Assert.True(TurnEconomy.Used(pc, TurnEconomy.Standard));
        Assert.True(ForkConcentration.End(w, pc));
        Assert.Null(ForkConcentration.Current(pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == "detect");
        Assert.Contains(pc.Effects, e => e.Tag == "other");
        Assert.False(ForkConcentration.End(w, pc));
    }

    [DataFact]
    public void AHitTheCheckFailsBreaksItAndLingeringKeepsTheSpellAWhile()
    {
        var (f, w, pc, k) = Setup(); using var _ = f;
        pc.CurrentHitPoints = pc.MaxHitPoints = 500;
        Mark(w, k, pc, pc, "song");
        Assert.True(ForkConcentration.Begin(w, pc, "song", Spell, 9, lingerRounds: 1));
        HitPoints.Damage(w, pc, GameObject.InvalidId, 200, k["DAMAGE_TYPE_MAGICAL"]);   // DC 219: no one makes it
        Assert.Null(ForkConcentration.Current(pc));
        Assert.Contains(pc.Effects, e => e.Tag == "song");                              // one lingering round
        Run(f, 6.5f);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == "song");
    }

    [DataFact]
    public void BeingStunnedEndsItAndANewSpellReplacesTheOld()
    {
        var (f, w, pc, k) = Setup(); using var _ = f;
        Mark(w, k, pc, pc, "a");
        Assert.True(ForkConcentration.Begin(w, pc, "a", Spell));
        Assert.True(ForkConcentration.Begin(w, pc, "b", Spell));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == "a");
        Assert.Equal("b", ForkConcentration.Current(pc)!.Tag);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"] }, k.Temporary, pc, 30);
        Run(f, 1.5f);
        Assert.Null(ForkConcentration.Current(pc));
    }

    [DataFact]
    public void TheOneItWasWrestedFromTakesItBack()
    {
        var (f, w, pc, k) = Setup(); using var _ = f;
        var (other, _) = f.Join("Mind");
        var taker = other.Creature!;
        // a caster level check against 15 can fail: try until the dice give one
        for (int i = 0; i < 200 && ForkConcentration.Current(pc) == null; i++)
        {
            Mark(w, k, taker, pc, "dance");
            Assert.True(ForkConcentration.Begin(w, pc, "dance", Spell, 0));
            Assert.True(ForkConcentration.TakeOver(w, taker, pc, reclaimable: true));
            Assert.True(ForkConcentration.End(w, taker));
        }
        Assert.Equal("dance", ForkConcentration.Current(pc)!.Tag);
        Assert.Contains(taker.Effects, e => e.Tag == "dance");                          // nothing ended
    }

    [DataFact]
    public void AnotherCanTakeItOverAndTheClassicRulesKeepNothingUp()
    {
        var (f, w, pc, k) = Setup(); using var _ = f;
        var (other, _) = f.Join("Mind");
        var taker = other.Creature!;
        Mark(w, k, taker, pc, "dance");
        Assert.True(ForkConcentration.Begin(w, pc, "dance", Spell));
        Assert.True(ForkConcentration.TakeOver(w, taker, pc));
        Assert.Null(ForkConcentration.Current(pc));
        Assert.Equal("dance", ForkConcentration.Current(taker)!.Tag);
        Assert.True(ForkConcentration.End(w, taker));
        Assert.DoesNotContain(taker.Effects, e => e.Tag == "dance");                    // the caster's effects go

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkConcentration.Begin(w, pc, "dance", Spell));
    }
}
