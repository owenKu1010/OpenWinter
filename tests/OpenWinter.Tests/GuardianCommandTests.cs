using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The shield guardian's orders go to the one whose amulet is worn, and only to that one.</summary>
public class GuardianCommandTests
{
    [Fact]
    public void Only_a_worn_amulet_commands_its_guardian()
    {
        using var s = new ForkManeuversTests.Scene(table: false);
        var pc = s.Pc;
        var golem = s.Spawn(1, 0);
        var amulet = s.W.Inventory.CreateOn(ConstructMaking.AmuletBlueprint, pc, 1, "")!;
        amulet.Locals.Ints[ForkShieldGuardian.GolemLocal] = (int)golem.Id;
        golem.Locals.Ints[ForkShieldGuardian.AmuletLocal] = (int)amulet.Id;

        Assert.Null(GuardianCommand.Of(s.W, pc));                       // carried, not worn
        Assert.Equal("Wear your shield guardian's amulet.", GuardianCommand.Shield(s.W, pc, true));

        Assert.True(s.W.Inventory.Equip(pc, amulet, 9 /* the neck */, force: true));
        Assert.Same(golem, GuardianCommand.Of(s.W, pc));
        Assert.Equal("The guardian holds no spell, or there is no such target.", GuardianCommand.Release(s.W, pc, null));
        if (!s.W.ClassicRules)
        {
            Assert.Equal("", GuardianCommand.Shield(s.W, pc, true));
            Assert.Equal(1, golem.Locals.Ints.GetValueOrDefault(ForkShieldGuardian.ShareLocal));
            Assert.Equal("", GuardianCommand.Shield(s.W, pc, false));
        }
    }
}
