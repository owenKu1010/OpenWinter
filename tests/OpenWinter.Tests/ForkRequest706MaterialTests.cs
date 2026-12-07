using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 706 items 8 and 19: wall material, and the destroyed-soul mark across a raising.</summary>
public class ForkRequest706MaterialTests
{
    [DataFact]
    public void SearchAmongWorkedStoneCountsTheBonus()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Mason").Item1.Creature!;
        var w = f.Server.World;
        var area = pc.Area!;
        area.Locals.Strings[ForkWallMaterial.MaterialLocal] = "rock";
        Assert.Equal(ForkWallMaterial.Rock, ForkWallMaterial.Material(w, area, pc.Position));
        int plain = CreatureRules.SkillRank(w, pc, SkillIds.Search);
        pc.Locals.Ints[ForkWallMaterial.StoneworkLocal] = 2;
        Assert.Equal(plain, CreatureRules.SkillRank(w, pc, SkillIds.Search));        // natural rock is no stonework
        area.Locals.Strings[ForkWallMaterial.MaterialLocal] = ForkWallMaterial.Worked;
        Assert.Equal(plain + 2, CreatureRules.SkillRank(w, pc, SkillIds.Search));
        pc.Locals.Ints[ForkWallMaterial.EarthOnlyLocal] = 1;
        Assert.False(ForkWallMaterial.Slips(w, pc));                                          // on the floor, not on a face
    }

    [DataFact]
    public void ARaisingTakesTheDestroyedSoulMarkOff()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Seed").Item1.Creature!;
        var w = f.Server.World;
        pc.Locals.Ints[ForkSoulBind.LocalDestroyed] = 1;
        pc.IsDead = true;
        pc.CurrentHitPoints = -10;
        Assert.True(ForkSoulBind.IsBound(w, pc));
        HitPoints.Resurrect(w, pc);                                                   // what a DM's revive calls
        Assert.False(pc.IsDead);
        Assert.False(ForkSoulBind.IsBound(w, pc));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkSoulBind.LocalDestroyed));
    }
}
