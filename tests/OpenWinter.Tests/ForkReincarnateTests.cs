using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkReincarnateTests
{
    [DataFact]
    public void ANewBodyAndBackAgain()                                      // request 711
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Reborn");
        var w = f.Server.World;
        var pc = session.Creature!;
        const int elf = 1, halfling = 3;
        pc.Race = elf;
        var elven = ProgressionRules.RaceFeats(w, elf);
        var small = ProgressionRules.RaceFeats(w, halfling);
        foreach (int feat in elven) if (!pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        int dex = CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex), str = CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr);
        int own = pc.Abilities[NwRules.AbilityDex], size = pc.Size;

        Assert.Equal(ForkReincarnate.NoSuchRow, ForkReincarnate.Apply(w, pc, 9999, 0, 0, 0));
        Assert.Equal(ForkReincarnate.NotApplicable, ForkReincarnate.Undo(w, pc));
        Assert.Equal(ForkReincarnate.Done, ForkReincarnate.Apply(w, pc, halfling, 4, -2, 0));
        Assert.Equal(halfling, pc.Race);
        Assert.Equal(elf, ForkReincarnate.Born(pc));
        Assert.Equal(own - 2, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));
        Assert.All(small, feat => Assert.Contains(feat, pc.Feats));
        Assert.All(elven.Except(small), feat => Assert.DoesNotContain(feat, pc.Feats));
        Assert.True(pc.Size < size);

        Assert.Equal(ForkReincarnate.Done, ForkReincarnate.Undo(w, pc));
        Assert.Equal(elf, pc.Race);
        Assert.Equal(dex, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));
        Assert.Equal(str, CreatureRules.AbilityScore(w, pc, NwRules.AbilityStr));
        Assert.Equal(size, pc.Size);
        Assert.All(elven, feat => Assert.Contains(feat, pc.Feats));

        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new OpenWinter.Game.Scripting.Effect { Type = k.Death }, k.Instant, pc, 0f);
        Assert.True(pc.IsDead);
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault(ForkReincarnate.DeathLocal));
        HitPoints.Resurrect(w, pc);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkReincarnate.DeathLocal));
    }
}
