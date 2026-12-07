using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Thrall of Grazzt: Spell Betrayal and Spell Strike.</summary>
public class ThrallGrazztTests
{
    const int Thrall = 540;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Thrall");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork thrall");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {ThrallGrazztRules.FeatBetrayal} {Thrall}\n1 {ThrallGrazztRules.FeatStrike} {Thrall}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Thrall, Level = level });
        pc.Feats.Add(ThrallGrazztRules.FeatBetrayal);
        pc.Feats.Add(ThrallGrazztRules.FeatStrike);
        return (f, pc, w);
    }

    static Creature Foe(World w, Creature pc)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(8f, 0, 0), 0);
        return foe;
    }

    [DataTheory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 1, 0)]
    [InlineData(5, 2, 0)]
    [InlineData(6, 3, 1)]
    [InlineData(10, 5, 2)]
    [InlineData(12, 6, 3)]
    public void DiceGrowWithTheLevel(int level, int betrayal, int strike)
    {
        var (f, pc, w) = Setup(level); using var _ = f;
        Assert.Equal(betrayal, ThrallGrazztRules.BetrayalDice(w, pc));
        Assert.Equal(strike, ThrallGrazztRules.StrikeDice(w, pc));
    }

    [DataFact]
    public void ExtraDamageGoesToAnIdleEnemyOnceAndNotToFriends()
    {
        var (f, pc, w) = Setup(8); using var _ = f;
        var foe = Foe(w, pc);
        Assert.True(ThrallGrazztRules.Unready(w, foe));
        int first = ThrallGrazztRules.Extra(w, pc.Id, 58, foe, 3, _ => 6);
        Assert.Equal(24, first);                                      // 4d6, every die a six
        Assert.Equal(0, ThrallGrazztRules.Extra(w, pc.Id, 58, foe, 3, _ => 6));            // once on each target of the spell
        Assert.Equal(0, ThrallGrazztRules.Extra(w, pc.Id, 58, pc, 3, _ => 6));             // never on oneself
    }

    [DataFact]
    public void WithoutTheClassThereIsNoExtra()
    {
        var (f, pc, w) = Setup(8); using var _ = f;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 8 });
        Assert.Equal(0, ThrallGrazztRules.Extra(w, pc.Id, 58, Foe(w, pc), 3, _ => 6));
    }
}
