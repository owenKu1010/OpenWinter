using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

public class SpellAnimationTests
{
    [Theory]
    [InlineData("touch", "casttouch")]
    [InlineData("point", "castpoint")]
    [InlineData("out", "castout")]
    public void TouchAndPointUseDifferentCastClips(string column, string clip) =>
        Assert.Equal(clip, SpellTable.CastClip(column));
}
