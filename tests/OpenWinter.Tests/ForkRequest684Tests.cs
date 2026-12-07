using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 684: what an energy blade's item string says it deals.</summary>
public class ForkRequest684Tests
{
    [Fact]
    public void TheDamageStringIsReadAndNonsenseIsNot()
    {
        var blade = new Item();
        blade.Locals.Strings[ForkTouchWeapon.DamageLocal] = "fire:1d8+5;cold:3;electric:2d6;slime:1d4;fire:";
        Assert.Equal(new[]
        {
            (CombatK.DamageFire, 1, 8, 5), (CombatK.DamageCold, 0, 0, 3), (CombatK.DamageElectrical, 2, 6, 0),
        }, ForkTouchWeapon.Damage(blade));
        Assert.Empty(ForkTouchWeapon.Damage(new Item()));
    }
}
