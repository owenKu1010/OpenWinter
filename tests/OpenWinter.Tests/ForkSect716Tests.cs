using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

public class ForkSect716Tests
{
    [DataFact]
    public void ASectSpellHasTheSectsLevelAndTheElementAddsToTheDc()                                      // request 716
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Shugenja");
        var w = f.Server.World;
        var pc = session.Creature!;
        const int cls = 9;
        ForkBeholderTests.Table(w, "fork_elemcaster", "  Class Elements Opposed\n0 9 **** fire:water\n");
        ForkBeholderTests.Table(w, "fork_sect", "  Class Label Name Elements S0 S1 S2\n0 9 flame Flame **** -1 99999 -1\n");
        Assert.Equal(ForkElementCaster.Done, ForkElementCaster.Choose(w, pc, cls, "flame", "fire"));
        Assert.Equal(1, CreatureRules.SpellLevelFor(w, pc, cls, 99999));
        ForkBeholderTests.Table(w, "fork_spellelem", "  Spell Element\n0 30 fire\n");
        Assert.Equal(1, ForkElementCaster.SaveDc(w, pc, cls, 30));
        Assert.Equal(0, ForkElementCaster.SaveDc(w, pc, cls, 31));
    }
}
