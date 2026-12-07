using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The AI for maneuvers and powers (a fork addition). The maneuver tables are PRC8's, so only the choosing of
/// whom it serves and of powers is tried here.</summary>
public class ForkAbilityAiTests
{
    [Fact]
    public void AnUnaugmentedPowerCostsTwiceItsLevelLessOne() =>
        Assert.Equal([1, 3, 5, 17], new[] { 1, 2, 3, 9 }.Select(ForkAbilityAi.Cost).ToArray());

    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static (World, Creature Pc, Creature Ally, Creature Foe) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.Factions.Load(rm);
        var area = new Area { ResRef = "ai_test", Tag = "ai_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        Creature Add(int faction, float x)
        {
            var c = new Creature { Faction = faction, CurrentHitPoints = 20, MaxHitPoints = 20 };
            w.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            return c;
        }
        var pc = Add(FactionTable.PlayerFaction, 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var ally = Add(FactionTable.PlayerFaction, 12);
        AssociateService.Add(w, pc, ally, AssociateService.Henchman);
        var foe = Add(w.Factions.StandardFaction(0), 14);
        return (w, pc, ally, foe);
    }

    [DataFact]
    public void ItServesWhatAPlayersSideOwnsThroughAnyMaster()
    {
        var (w, pc, ally, foe) = Make();
        Assert.True(ForkAbilityAi.Serves(w, ally));
        Assert.False(ForkAbilityAi.Serves(w, pc));
        Assert.False(ForkAbilityAi.Serves(w, foe));
        AssociateService.Add(w, ally, foe, AssociateService.Familiar);
        Assert.True(ForkAbilityAi.Serves(w, foe));
        ally.InCombat = false;
        Assert.False(ForkAbilityAi.Ready(w, ally));
        ally.InCombat = true;
        Assert.True(ForkAbilityAi.Ready(w, ally));
        Assert.False(ForkAbilityAi.On(w));
    }

    [DataFact]
    public void AHurtMasterIsHealedElseTheNearestEnemyIsStruckWithTheBestItCanPayFor()
    {
        var (w, pc, ally, foe) = Make();
        const int magicMissile = 107, fireball = 58, cureLight = 32;
        var powers = new[] { (1, magicMissile, 1), (1, fireball, 3), (1, cureLight, 1) };
        var strike = ForkAbilityAi.ChoosePower(w, ally, powers, 10);
        Assert.Equal((1, fireball, foe), strike);
        // Three points do not pay for a third-level power (five).
        Assert.Equal((1, magicMissile, foe), ForkAbilityAi.ChoosePower(w, ally, powers, 3));
        pc.CurrentHitPoints = 5;
        Assert.Equal((1, cureLight, pc), ForkAbilityAi.ChoosePower(w, ally, powers, 10));
        Assert.Null(ForkAbilityAi.ChoosePower(w, ally, powers, 0));
    }
}
