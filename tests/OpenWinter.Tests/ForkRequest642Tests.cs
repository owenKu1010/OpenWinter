using OpenWinter.Game;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 642: a polymorph into a blueprint, the silver cord, a creature's noises taken away.</summary>
public class ForkRequest642Tests
{
    [DataFact]
    public void ABlueprintFormGivesItsBodyAndGivesItBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Shifter").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        var form = ForkPolymorphAs.Row(w, "nw_ogre01")!;
        int str = CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr), looks = pc.AppearanceType, intelligence = CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt);
        Assert.Equal(ForkPolymorphAs.NoSuchForm, ForkPolymorphAs.Take(w, pc, "no_such_thing", 15, 0));
        Assert.Equal(ForkPolymorphAs.TooBig, ForkPolymorphAs.Take(w, pc, "nw_ogre01", 1, 0));
        Assert.Equal(ForkPolymorphAs.Done, ForkPolymorphAs.Take(w, pc, "nw_ogre01", 15, 0));
        Assert.Equal(form.GetInt(0, "AppearanceType", -1), pc.AppearanceType);
        Assert.NotEqual(str, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
        Assert.Equal(intelligence, CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt));
        foreach (var e in pc.Effects.ToList()) w.System<EffectSystem>().Remove(pc, e);
        for (int i = 0; i < 40; i++) f.Server.Tick(1f / 30);
        Assert.Equal(looks, pc.AppearanceType);
        Assert.Equal(str, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
    }

    [DataFact]
    public void ASilverCordTakesHardnessThenDamageAndIsSevered()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Traveller").Item1.Creature!;
        var w = f.Server.World;
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(ForkSilverCord.NoCord, ForkSilverCord.Hit(w, null, pc, 30));
        pc.Locals.Ints[ForkAstralJourney.CordLocal] = 1;
        Assert.Equal(ForkSilverCord.Held, ForkSilverCord.Hit(w, null, pc, ForkSilverCord.Hardness));
        Assert.Equal(ForkSilverCord.Severed, ForkSilverCord.Hit(w, null, pc, ForkSilverCord.Hardness + ForkSilverCord.HitPointsOfCord));
        Assert.True(pc.IsDead);
        Assert.Equal("severed", pc.Locals.Strings[ForkSilverCord.ResultLocal]);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkAstralJourney.CordLocal));
    }

    [DataFact]
    public void TheMuteEffectIsSeenByWhatPlaysAVoice()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Quiet").Item1.Creature!;
        var w = f.Server.World;
        Assert.False(ForkMuteSounds.Has(pc));
        w.System<EffectSystem>().Apply(ForkMuteSounds.Make(w), EffectConstants.Of(w).Permanent, pc, 0);
        Assert.True(ForkMuteSounds.Has(pc));
    }
}
