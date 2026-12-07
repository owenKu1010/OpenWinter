using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 564 item 6: fork_scryspell lists the old spells that raise OW_ON_SCRY.</summary>
public class ForkScrySpellTests
{
    [DataFact]
    public void OnlyTheListedOldSpellsCountAsScrying()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Seer").Session.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r564s");
        source.Set(ResKey.Of(ForkScry.SpellTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Spell\r\n0  9001\r\n1  9002\r\n"));
        w.Resources.AddFirst(source);
        Assert.True(ForkScry.IsScrySpell(w, 9001));
        Assert.False(ForkScry.IsScrySpell(w, 9003));
        Assert.False(ForkScry.OldSpell(w, pc, 9003, null, pc.Location));      // not listed: nothing happens
        Assert.False(ForkScry.OldSpell(w, pc, 9001, null, pc.Location));      // listed, nobody listening: goes through
    }
}
