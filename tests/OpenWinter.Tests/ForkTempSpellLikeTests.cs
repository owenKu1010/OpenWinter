using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Spell-like abilities for a while (OpenWinter.TempSpellLike): they join the list ready and go when the time is up.</summary>
public class ForkTempSpellLikeTests
{
    const int Darkness = 36, Own = 0;   // spells.2da: darkness (a half-fiend's), acid fog (a stand-in for its own ability)

    [DataFact]
    public void GrantedSpellLikeAbilitiesAreTakenBackWhenTheTimeIsUp()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var world = new World(rm);
        var area = new Area(); world.Register(area); world.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        world.AddToArea(c, area, Vector3.Zero, 0, exact: true, enterEvent: false);
        c.SpellAbilities.Add(new SpellAbility { Spell = Own, CasterLevel = 5 });   // its own, kept
        string before = SpellbookRequests.Signature(world, c);

        Assert.Equal(ForkTempSpellLike.NotApplicable, ForkTempSpellLike.Give(world, c, Darkness, 0, 60));
        Assert.Equal(ForkTempSpellLike.NotApplicable, ForkTempSpellLike.Give(world, c, -5, 3, 60));
        Assert.Equal(ForkTempSpellLike.Granted, ForkTempSpellLike.Give(world, c, Darkness, 3, 2f, casterLevel: 6, source: "embrace"));
        Assert.Equal(ForkTempSpellLike.Granted, ForkTempSpellLike.Give(world, c, Darkness, 1, 10f));
        Assert.Equal(5, c.SpellAbilities.Count);
        Assert.All(c.SpellAbilities.Where(a => a.Spell == Darkness), a => Assert.True(a.Ready));
        Assert.Equal(6, c.SpellAbilities.First(a => a.Spell == Darkness).CasterLevel);
        Assert.Equal(4, ForkTempSpellLike.Count(world, c, Darkness));
        Assert.NotEqual(before, SpellbookRequests.Signature(world, c));          // the special abilities tab is sent again

        c.SpellAbilities.First(a => a.Spell == Darkness).Ready = false;           // one spent: still taken back with the rest
        for (int i = 0; i < 30; i++) world.Step(0.1f);
        Assert.Equal(1, ForkTempSpellLike.Count(world, c));                       // the 2-second grant is gone, spent or not
        Assert.Equal(2, c.SpellAbilities.Count);
        Assert.Contains(c.SpellAbilities, a => a.Spell == Own);
        Assert.InRange(ForkTempSpellLike.Remaining(world, c), 6f, 8f);

        Assert.Equal(ForkTempSpellLike.Granted, ForkTempSpellLike.Give(world, c, Darkness, 2, 60f, source: "embrace"));
        Assert.Equal(2, ForkTempSpellLike.End(world, c, "embrace"));              // dispelled: only that source goes
        Assert.Equal(1, ForkTempSpellLike.End(world, c, ""));
        Assert.Equal(0, ForkTempSpellLike.Count(world, c));
        Assert.Single(c.SpellAbilities);
    }
}
