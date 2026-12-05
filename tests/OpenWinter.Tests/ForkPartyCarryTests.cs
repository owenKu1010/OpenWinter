using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>W011: with the opt-in option PartyCarry, a player's carrying capacity counts a share of each henchman's.</summary>
public class ForkPartyCarryTests
{
    [Fact]
    public void ItIsLeftOutUntilChosen()
    {
        Assert.True(World.PnpLeftOut(0, 0, PnpRule.PartyCarry));
        var (off, off2) = World.PnpWith(0, 0, PnpRule.PartyCarry, leftOut: false);
        Assert.Equal((0, 1 << (60 - 32)), (off, off2));
        Assert.False(World.PnpLeftOut(off, off2, PnpRule.PartyCarry));
    }

    [DataFact]
    public void AHenchmansStrengthRaisesThePlayersCapacityOnlyWhenChosen()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Bearer");
        var w = f.Server.World; w.EnableScripts();
        var pc = session.Creature!;
        var h = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(h, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        CreatureRules.EnsureInit(w, h);
        AssociateService.Add(w, pc, h, AssociateService.Henchman);
        h.Abilities[NwRules.AbilityStr] = 18;

        Assert.Equal((0, 0), ForkPartyCarry.Extra(w, pc));                         // off: as the book

        var (offNow, off2Now) = World.PnpWith(w.PnpOff, w.PnpOff2, PnpRule.PartyCarry, leftOut: false);
        w.PnpOffChoice = offNow; w.PnpOff2Choice = off2Now;
        var (normal, heavy) = ForkPartyCarry.Extra(w, pc);
        Assert.True(normal > 0 && heavy > normal);
        var t = w.Resources.TwoDA("encumbrance");
        int str = CreatureRules.AbilityScore(w, h, 0);
        Assert.Equal(t.GetInt(str, "Normal", 0) / 2, normal);                      // half of what it carries for its Strength

        Assert.Equal((0, 0), ForkPartyCarry.Extra(w, h));                          // a henchman gains nothing
        h.IsDead = true;
        Assert.Equal((0, 0), ForkPartyCarry.Extra(w, pc));                         // a dead one carries nothing
    }
}
