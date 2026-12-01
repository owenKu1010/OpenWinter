using System.Numerics;
using OpenWinter.Game.Combat;
using Xunit;
using static OpenWinter.Game.Combat.ForkCover;

namespace OpenWinter.Tests;

/// <summary>Positional flanking and cover: geometry only, the combat rules don't use it yet.</summary>
public class ForkFlankCoverTests
{
    static Vector2 At(float degrees, float distance = 1.5f) => new(MathF.Cos(degrees * MathF.PI / 180) * distance, MathF.Sin(degrees * MathF.PI / 180) * distance);

    [Theory]
    [InlineData(180, true)]
    [InlineData(150, true)]
    [InlineData(135, true)]
    [InlineData(225, true)]
    [InlineData(130, false)]
    [InlineData(90, false)]
    [InlineData(0, false)]
    public void AFriendHasToStandOnTheOtherSide(float degrees, bool flanks)
    {
        Assert.Equal(flanks, ForkFlanking.Flanks(At(0), 2, Vector2.Zero, [new(At(degrees), 2, true)]));
        Assert.Equal(flanks, ForkFlanking.Flanks(At(degrees, 3), 4, Vector2.Zero, [new(At(0), 2, true)]));     // either way round, at any distance
    }

    [Fact]
    public void AFlankerHasToThreatenAndHaveReach()
    {
        Assert.False(ForkFlanking.Flanks(At(0), 2, Vector2.Zero, []));
        Assert.False(ForkFlanking.Flanks(At(0), 2, Vector2.Zero, [new(At(180), 2, false)]));
        Assert.False(ForkFlanking.Flanks(At(0), 2, Vector2.Zero, [new(At(180), 0, true)]));
        Assert.False(ForkFlanking.Flanks(At(0), 0, Vector2.Zero, [new(At(180), 2, true)]));
        Assert.True(ForkFlanking.Flanks(At(0), 2, Vector2.Zero, [new(At(90), 2, true), new(At(180), 2, true)]));
        Assert.False(ForkFlanking.Flanks(Vector2.Zero, 2, Vector2.Zero, [new(At(180), 2, true)]));              // standing on the target
    }

    static readonly Space Archer = new(new(0, 0), 1.5f), Target = new(new(10, 0), 1.5f);

    static Wall Upright(float x, float from, float to, bool low = false) => new(new(x, from), new(x, to), low);

    [Fact]
    public void OpenGroundGivesNoCoverAndACornerDoes()
    {
        Assert.Equal(Degree.None, Ranged(Archer, Target, [], []));
        Assert.Equal(Degree.Cover, Ranged(Archer, Target, [Upright(8.5f, 0, 5)], []));       // half the target is behind the corner
        Assert.Equal(Degree.None, Ranged(Archer, Target, [Upright(8.5f, 1, 5)], []));        // the wall ends beside it
        Assert.Equal(Degree.Total, Ranged(Archer, Target, [Upright(8.5f, -9, 9)], []));
        Assert.Equal(4, ArmorBonus(Degree.Cover));
        Assert.Equal(2, ReflexBonus(Degree.Cover));
        Assert.True(StopsOpportunity(Degree.Cover));
    }

    [Fact]
    public void TheAttackerPicksTheBestCorner()
    {
        // A wall beside the archer hides the target from one of its corners only.
        Assert.Equal(Degree.None, Ranged(Archer, Target, [Upright(1.2f, 0.7f, 5)], []));
    }

    [Fact]
    public void CreaturesInTheWayGiveSoftCoverAgainstShotsOnly()
    {
        var between = new Space(new(5, 0), 1.5f);
        Assert.Equal(Degree.Soft, Ranged(Archer, Target, [], [between]));
        Assert.Equal(Degree.None, Ranged(Archer, Target, [], [new(new(5, 3), 1.5f)]));
        Assert.Equal(Degree.None, Ranged(Archer, Target, [], [new(new(13, 0), 1.5f)]));      // behind the target
        Assert.Equal(4, ArmorBonus(Degree.Soft));
        Assert.Equal(0, ReflexBonus(Degree.Soft));
        Assert.Equal(Degree.None, Melee(new(new(8.3f, 0), 1.5f), Target, []));
    }

    [Fact]
    public void ALowWallCoversOnlyWhoIsNearerToIt()
    {
        Assert.Equal(Degree.Cover, Ranged(Archer, Target, [Upright(8.5f, -9, 9, low: true)], []));   // never total
        Assert.Equal(Degree.None, Ranged(Archer, Target, [Upright(1.5f, -9, 9, low: true)], []));    // the archer shoots over it
        var far = new Space(new(40, 0), 1.5f);
        Assert.Equal(Degree.None, Ranged(Archer, far, [Upright(28, -9, 9, low: true)], []));         // more than 30 feet from it
    }

    [Fact]
    public void InMeleeAnyWallBetweenGivesCover()
    {
        var fighter = new Space(new(8.3f, 0), 1.5f);
        Assert.Equal(Degree.Cover, Melee(fighter, Target, [Upright(9.15f, 0.5f, 5)]));
        Assert.Equal(Degree.Cover, Melee(fighter, Target, [Upright(9.15f, -9, 9, low: true)]));
        Assert.Equal(Degree.Total, Melee(fighter, Target, [Upright(9.15f, -9, 9)]));
        Assert.Equal(Degree.None, Melee(fighter, Target, [Upright(9.15f, 2, 5)]));
    }

    [Fact]
    public void LinesAlongAWallAreNotBlockedByIt() =>
        Assert.Equal(Degree.None, Ranged(Archer, Target, [new(new(2, 0.75f), new(8, 0.75f))], []));
}
