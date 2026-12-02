using OpenWinter.Client.Gameplay;
using Xunit;

namespace OpenWinter.Tests;

public class QuickCastAutoCloseTests
{
    [Theory]
    [InlineData(QuickCastAutoClose.Click.Spell, true)]
    [InlineData(QuickCastAutoClose.Click.Buff, true)]
    [InlineData(QuickCastAutoClose.Click.Feat, false)]
    [InlineData(QuickCastAutoClose.Click.Recover, false)]
    [InlineData(QuickCastAutoClose.Click.Nothing, false)]
    public void Closes_only_after_a_spell_or_buff_cast(QuickCastAutoClose.Click click, bool expected) =>
        Assert.Equal(expected, QuickCastAutoClose.ShouldClose(true, click));

    [Fact]
    public void Option_off_never_closes() =>
        Assert.False(QuickCastAutoClose.ShouldClose(false, QuickCastAutoClose.Click.Spell));
}
