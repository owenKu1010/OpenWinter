using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 177-179: a tired creature walks, a rest says how long it was, breath counts the Constitution it has now.</summary>
public class ForkTiredTests
{
    static (World W, Creature Pc) Start(ModuleTransitionTests.Fixture f)
    {
        var (session, _) = f.Join("Traveller");
        return (f.Server.World, session.Creature!);
    }

    [DataFact]
    public void AFatiguedCreatureWalks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        float run = Movement.MaxSpeed(w, c, out bool walking);
        Assert.False(walking);
        c.WalkRequested = true;
        float walk = Movement.MaxSpeed(w, c, out _);
        c.WalkRequested = false;
        Assert.True(walk < run);
        ForkFatigue.Tire(w, c);
        Assert.Equal(walk, Movement.MaxSpeed(w, c, out walking), 3);
        Assert.True(walking);
        ForkFatigue.Cure(w, c);
        Assert.Equal(run, Movement.MaxSpeed(w, c, out walking), 3);
        Assert.False(walking);
    }

    [DataFact]
    public void ClassicRulesLetItRun()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        ForkFatigue.Tire(w, c);
        Assert.True(ForkRunGate.Walks(w, c));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkRunGate.Walks(w, c));
        Assert.Equal(0, ForkRestTime.Length(w));
    }

    [DataFact]
    public void ARestSaysHowLongItWas()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        Assert.Equal(0, ForkRestTime.LastHours(c));
        CreatureRules.Rest(w, c);
        Assert.Equal(8, ForkRestTime.LastHours(c));
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 1;
        CreatureRules.Rest(w, c);
        Assert.Equal(1, ForkRestTime.LastHours(c));
    }

    [DataFact]
    public void BreathCountsTheConstitutionItHasNow()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, c) = Start(f);
        int con = CreatureRules.AbilityScore(w, c, NwRules.AbilityCon);
        int per = CreatureRules.BreathRounds(w, c) / con;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"], Creator = c.Id };
        e.Ints[0] = NwRules.AbilityCon; e.Ints[1] = 4;
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        Assert.Equal(con + 4, CreatureRules.AbilityScore(w, c, NwRules.AbilityCon));
        Assert.Equal(per * (con + 4), CreatureRules.BreathRounds(w, c));
    }
}
