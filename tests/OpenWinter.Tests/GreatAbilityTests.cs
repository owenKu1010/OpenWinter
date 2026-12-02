using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Epic Great Strength … Great Charisma raise the score itself (a player's seven ranks of Great Wisdom left Wisdom at
/// 36, so the dragon wild shape never opened).
/// </summary>
public class GreatAbilityTests
{
    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    [Theory]
    [InlineData(764, 5)] // Great Charisma I
    [InlineData(774, 2)] // Great Constitution I
    [InlineData(784, 1)] // Great Dexterity I
    [InlineData(794, 3)] // Great Intelligence I
    [InlineData(804, 4)] // Great Wisdom I
    [InlineData(810, 4)] // Great Wisdom VII
    [InlineData(823, 0)] // Great Strength X
    [InlineData(763, -1)]
    [InlineData(824, -1)]
    public void FeatRaisesItsAbility(int feat, int ability) => Assert.Equal(ability, GreatAbility.AbilityOf(feat));

    [Fact]
    public void GainAndLoseMoveTheScore()
    {
        var c = new Creature();
        c.Abilities[4] = 36;
        Assert.True(GreatAbility.Gain(c, [804, 805, 806]));
        Assert.Equal(39, c.Abilities[4]);
        GreatAbility.Lose(c, [806]);
        Assert.Equal(38, c.Abilities[4]);
        Assert.False(GreatAbility.Gain(c, [1, 2]));
    }

    [Fact]
    public void RepairCountsOldRanksOnceForPlayers()
    {
        var w = VitalRecoveryTests.World();
        var pc = new Creature { Race = 6, RulesInitialised = true };
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        pc.Abilities[4] = 36;
        pc.Feats.AddRange(Enumerable.Range(804, 7));

        Assert.True(GreatAbility.Repair(w, pc));
        Assert.Equal(43, pc.Abilities[4]);
        Assert.False(GreatAbility.Repair(w, pc));
        Assert.Equal(43, pc.Abilities[4]);

        // 非玩家（蓝图怪物）的属性本来就算好了，不补。
        var npc = new Creature { Race = 6, RulesInitialised = true };
        npc.Abilities[4] = 20;
        npc.Feats.Add(804);
        Assert.False(GreatAbility.Repair(w, npc));
        Assert.Equal(20, npc.Abilities[4]);
    }

    [Fact]
    public void RepairLeavesCharactersFromTheOriginalAlone()
    {
        // 原版升的角色：分数里已经含超凡属性。扣掉升级记录后起始感知 25，超过点数购买上限 → 不补。
        var w = VitalRecoveryTests.World();
        var pc = new Creature { Race = 6, RulesInitialised = true };
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        pc.Template.SetList("LvlStatList", [new Aurora.Formats.GffStruct().SetRowId("LvlStatClass", 4)]);
        for (int a = 0; a < 6; a++) pc.Abilities[a] = 10;
        pc.Abilities[4] = 25;
        pc.Feats.AddRange(Enumerable.Range(804, 7));

        Assert.False(GreatAbility.Repair(w, pc));
        Assert.Equal(25, pc.Abilities[4]);

        // 新版升的角色（起始分数合法）照補。
        var mine = new Creature { Race = 6, RulesInitialised = true };
        mine.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc2" };
        mine.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        mine.Template.SetList("LvlStatList", [new Aurora.Formats.GffStruct().SetRowId("LvlStatClass", 4)]);
        for (int a = 0; a < 6; a++) mine.Abilities[a] = 10;
        mine.Abilities[4] = 18;
        mine.Feats.AddRange(Enumerable.Range(804, 2));
        Assert.True(GreatAbility.Repair(w, mine));
        Assert.Equal(20, mine.Abilities[4]);
    }
}
