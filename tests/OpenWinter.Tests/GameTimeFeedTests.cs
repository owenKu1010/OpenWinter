using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 364: the game date, time and moon reach the client's HUD.</summary>
public sealed class GameTimeFeedTests
{
    [DataFact]
    public void ThePlayerGetsTheTimeAndMoonOnJoiningAndWhenTheyChange()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var world = new World(resources);
        world.Register(world.Module);
        var area = new Area { ResRef = "timeprobe", Width = 4, Height = 4 };
        world.Register(area); world.Areas.Add(area);
        var server = new GameServer(world, new ServerOptions { StartArea = area.ResRef, DefaultAppearance = 1, Vault = VaultMode.Local });
        var pair = LoopbackConnection.CreatePair();
        server.Accept(pair.Server);
        pair.Client.Send(new HelloMessage { PlayerName = "Time tester" }.Write());
        server.Tick(1f / 30);
        var pc = server.Sessions.Single().Creature!;
        world.Jump(pc, new Location(area.Id, new Vector3(20, 15, 0), 0));
        world.Clock.Year = 1372; world.Clock.Month = 1; world.Clock.Day = 15; world.Clock.Hour = 9;   // day 14 of the cycle: full moon

        List<JsonElement> Received()
        {
            var got = new List<JsonElement>();
            while (pair.Client.TryReceive(out var bytes))
            {
                var r = new MessageReader(bytes);
                if (r.Type != MessageType.Notify) continue;
                var n = NotifyMessage.Read(r);
                if (n.Kind == "game-time") got.Add(JsonDocument.Parse(n.Json).RootElement.Clone());
            }
            return got;
        }
        for (int i = 0; i < 40; i++) server.Tick(1f / 30);
        var first = Received();
        Assert.NotEmpty(first);
        var t = first[^1];
        Assert.Equal(world.Clock.DayNumber, t.GetProperty("day").GetInt64());
        Assert.Equal(9, t.GetProperty("hour").GetInt32());
        Assert.Equal(ForkMoon.Full, t.GetProperty("moonPhase").GetInt32());
        Assert.True(t.GetProperty("fullMoon").GetBoolean());
        Assert.Equal(0, t.GetProperty("daysToFullMoon").GetInt32());
        Assert.Equal(28, t.GetProperty("moonCycle").GetInt32());

        for (int i = 0; i < 40; i++) server.Tick(1f / 30);
        Assert.Empty(Received());                                                          // nothing changed: nothing sent

        world.Clock.Day = 17;                                                              // past the full days
        for (int i = 0; i < 40; i++) server.Tick(1f / 30);
        var later = Received();
        Assert.NotEmpty(later);
        Assert.False(later[^1].GetProperty("fullMoon").GetBoolean());
        Assert.Equal(ForkMoon.DaysToFull(world), later[^1].GetProperty("daysToFullMoon").GetInt32());
        Assert.True(later[^1].GetProperty("daysToFullMoon").GetInt32() > 0);
    }

    [DataFact]
    public void DaysToTheNextFullMoonCountDownToTheFirstFullDay()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var w = new World(resources);
        w.Register(w.Module);
        w.Clock.Year = 1372; w.Clock.Month = 1;
        var days = new List<int>();
        for (int d = 1; d <= 28; d++) { w.Clock.Day = d; days.Add(ForkMoon.DaysToFull(w)); }
        // Day 1 of the cycle = DayNumber 0 mod 28: full days are cycle days 13-15, i.e. calendar days 14-16.
        Assert.Equal(13, days[0]);
        Assert.Equal(new[] { 0, 0, 0 }, days.Skip(13).Take(3));
        Assert.Equal(25, days[16]);
        Assert.Equal(14, days[27]);
        w.Module.Locals.Ints[ForkMoon.FullDaysLocal] = 0;
        Assert.Equal(-1, ForkMoon.DaysToFull(w));
    }
}
