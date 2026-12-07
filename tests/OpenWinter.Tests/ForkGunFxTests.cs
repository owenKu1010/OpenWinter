using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 631: fork_gunfx rows and the stance a firearm gets from one.</summary>
public class ForkGunFxTests
{
    static TwoDA Parse(string body) => TwoDA.Parse(Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + body));

    static readonly TwoDA Guns = Parse(
        "   BaseItem Ready Shot Idle Walk Muzzle Sound Projectile Speed Path Beam Delay Barrel\r\n" +
        "0  1 1hreadyr 1hstab **** walk_swordr fx_flash cb_sh_gun pellet 60 **** **** **** ****\r\n" +
        "1  2 **** **** **** **** **** **** **** **** **** FF3030 0.1 0.8\r\n");

    [Fact]
    public void ARowSaysHowItsWeaponLooksAndOneWithoutARowSaysNothing()
    {
        var pistol = ForkGunFx.Find(Guns, 1)!;
        Assert.Equal(("1hreadyr", "1hstab", "fx_flash", "cb_sh_gun", 60f, 0.25f), (pistol.Ready, pistol.Shot, pistol.Muzzle, pistol.Sound, pistol.Speed, pistol.Delay));
        var laser = ForkGunFx.Find(Guns, 2)!;
        Assert.Equal(("FF3030", 40f, 0.1f, 0.8f, ""), (laser.Beam, laser.Speed, laser.Delay, laser.Barrel, laser.Projectile));
        Assert.Null(ForkGunFx.Find(Guns, 3));
        Assert.Null(ForkGunFx.Find(Guns, -1));
    }

    [Fact]
    public void AFirearmStandsAndShootsByItsRowAndOtherWeaponsAreAsBefore()
    {
        var items = Parse("   WeaponType WeaponWield WeaponSize BaseAC\r\n" +
            "0  **** **** **** ****\r\n1  1 6 2 0\r\n2  1 6 3 0\r\n3  1 6 3 0\r\n");
        var pistol = WeaponStances.For(items, 3, 1, -1, gun: row => ForkGunFx.Find(Guns, row));
        Assert.Equal(("1hreadyr", "1hstab"), (pistol.Ready, pistol.Shot));
        Assert.Contains("walk_swordr", pistol.Walk);
        Assert.Contains("run_swordr", pistol.Run);
        // a row with no clips of its own (the laser) keeps the base item's crossbow stance, and so does a weapon with no row
        foreach (int row in new[] { 2, 3 })
        {
            var other = WeaponStances.For(items, 3, row, -1, gun: r => ForkGunFx.Find(Guns, r));
            Assert.Equal(("xbowrdy", "xbowshot"), (other.Ready, other.Shot));
        }
    }
}
