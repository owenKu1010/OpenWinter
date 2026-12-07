using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 597 item 13: Shadow Walk's dim-light condition and its landing (1d10 x 100 feet off, 1d10 x 1000 more, else the nearest open ground and fatigue).</summary>
public class ForkShadowWalkTests
{
    sealed class Fixed(int value) : IDice { public int Roll(int sides) => Math.Min(value, sides); }

    [DataFact]
    public void TheSpellNeedsDimLightOrDarker()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Walker").Session.Creature!;
        var w = f.Server.World;
        pc.Area!.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        Assert.False(ForkShadowWalk.Ready(w, pc));
        pc.Area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dim;
        Assert.True(ForkShadowWalk.Ready(w, pc));
        pc.Area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dark;
        Assert.True(ForkShadowWalk.Ready(w, pc));
    }

    [DataFact]
    public void AMissedLandingFallsBackToTheNearestOpenGroundAndTiresTheTravellers()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Walker").Session.Creature!;
        var area = pc.Area!;
        var target = pc.Position;
        // a die that rolls 1 everywhere: 1d10 x 100 feet = 100 feet (30 m), far past this little area; so is the 1000 feet after it
        var (where, tired) = ForkShadowWalk.Land(area, target, new Fixed(1));
        Assert.True(tired);
        Assert.NotNull(area.Walkmesh.GroundHeight(where.X, where.Y, where.Z));            // an open place, near the aimed one
        Assert.True(Vector3.Distance(where, target) < 25f);
    }

    [DataFact]
    public void AStrayingTravellerWandersOrFallsBackHalfTheTimeEach()
    {
        Assert.Equal(1, ForkShadowWalk.Stray(new Fixed(1)));
        Assert.Equal(2, ForkShadowWalk.Stray(new Fixed(2)));
    }
}
