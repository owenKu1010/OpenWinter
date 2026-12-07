using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 733: a spell-like ability of a few rounds; free Energy Substitution keeps its energy; metamagic without the longer cast.</summary>
public class ForkRequest733Tests
{
    [DataFact]
    public void RoundsMayGrowWithLevelAndTheFastUsesComeBackWithARest()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("r733");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table(ForkSpellLikeTable.Table, "  Spell Rounds\n0 107 1;HD:11=2;HD:20=3\n1 107 ****\n");
        Table(ForkMetaMagic.FastTable, "  Feat Uses\n0 408 2\n");
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Stunt").Item1.Creature!;
        void Level(int n) { pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = 0, Level = n }); }

        foreach (var (level, rounds) in new[] { (1, 1), (11, 2), (20, 3) })
        {
            Level(level);
            Assert.Equal(rounds, ForkSpellLikeTable.Rounds(w, pc, 0));
        }
        Assert.Equal(0, ForkSpellLikeTable.Rounds(w, pc, 1));
        ForkSpellLikeTable.LimitRounds(w, pc, new SpellAbility { Spell = 107, TableRow = 0 });
        Assert.Equal(18f, ForkCastAs.Cap(w, pc.Id, 107));

        Assert.False(ForkMetaMagic.TakeFast(w, pc));
        pc.Feats.Add(408);
        Assert.True(ForkMetaMagic.TakeFast(w, pc));
        Assert.True(ForkMetaMagic.TakeFast(w, pc));
        Assert.False(ForkMetaMagic.TakeFast(w, pc));
        ForkSpellLikeTable.Rested(w, pc);
        Assert.True(ForkMetaMagic.TakeFast(w, pc));
    }
}
