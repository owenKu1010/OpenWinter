using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Crusader grants 2 at encounter start, one more at each round end, and when the whole readied pool is
/// granted it recovers everything and reshuffles. The reshuffle must not skip the next round's grant.
/// </summary>
public class CrusaderGrantTests
{
    static World World()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("crusader fixture");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label FeatsTable
0   **** ****
234 Crusader CLS_FEAT_CRUSDR
"""));
        src.Set(ResKey.Of("cls_move_crusdr", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Level FeatID IPFeatID SpellID RealSpellID Prereqs Discipline Type
0   ****  ****  **** **** **** **** **** ****
1   Crusader_Test 1 1 **** 101 101 0 2 2
"""));
        src.Set(ResKey.Of("cls_mvkn_crusdr", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Level ManeuverKnown ManeuversReadied StancesKnown ManeuversGranted
0   10    5             5                1            2
"""));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    static Creature Crusader()
    {
        var c = new Creature { InCombat = true };
        c.Classes.Add(new CreatureClass { Class = 234, Level = 10 });
        c.Locals.Ints["ManeuverReadied234"] = 5;
        for (int i = 1; i <= 5; i++) c.Locals.Ints[$"ManeuverReadied234{i}"] = 100 + i;
        return c;
    }

    static int Count(Creature c, string prefix)
    {
        int n = 0;
        for (int i = 1; i <= 16; i++) if (c.Locals.Ints.GetValueOrDefault(prefix + i) > 0) n++;
        return n;
    }

    [Fact]
    public void ReshuffleDoesNotSkipTheFollowingRoundsGrant()
    {
        var world = World();
        var c = Crusader();

        CrusaderGrant.BeginEncounter(world, c);
        Assert.Equal(2, Count(c, "ManeuverGranted"));
        Assert.Equal(3, Count(c, "ManeuverWithheld"));

        // 第 1 轮开始只记轮次；第 2 轮开始才是「第 1 轮结束」的那次授予。
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(2, Count(c, "ManeuverGranted"));
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(3, Count(c, "ManeuverGranted"));
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(4, Count(c, "ManeuverGranted"));
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(5, Count(c, "ManeuverGranted"));
        Assert.Equal(0, Count(c, "ManeuverWithheld"));

        // 所有招式都发完：恢复并重洗，重新给 2 个；下一轮还要正常再开 1 个。
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(2, Count(c, "ManeuverGranted"));
        Assert.Equal(3, Count(c, "ManeuverWithheld"));
        CrusaderGrant.NewRound(world, c);
        Assert.Equal(3, Count(c, "ManeuverGranted"));
    }
}
