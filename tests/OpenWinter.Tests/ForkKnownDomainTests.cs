using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkKnownDomainTests
{
    [DataFact]
    public void TheDomainsSpellsHaveTheDomainsLevels()                                      // request 717
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mystic");
        var w = f.Server.World;
        var pc = session.Creature!;
        int cls = pc.Classes[0].Class;
        pc.Classes[0].Domain1 = 0;
        ForkBeholderTests.Table(w, "domains", "  Label Level_1 Level_2\n0 Water 501 502\n");
        Assert.Equal(-1, ForkSpellLists.KnownDomainSpell(w, pc, cls, 1));   // no ForkKnownDomain column
        var rows = string.Concat(Enumerable.Range(0, cls + 1).Select(r => r + " C" + r + " " + (r == cls ? 1 : 0) + "\n"));
        ForkBeholderTests.Table(w, "classes", "  Label ForkKnownDomain\n" + rows);
        Assert.Equal(502, ForkSpellLists.KnownDomainSpell(w, pc, cls, 2));
        Assert.Equal(1, ForkSpellLists.KnownDomainLevel(w, pc, cls, 501));
        Assert.Equal(-1, ForkSpellLists.KnownDomainLevel(w, pc, cls, 503));
    }
}
