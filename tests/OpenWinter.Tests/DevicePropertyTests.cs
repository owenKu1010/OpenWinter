using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// What the client advertises about itself (PLAYER_DEVICE_PROPERTY_*) reaches the scripts: modules size their windows
/// from GetPlayerDeviceProperty, and CCOH (Customize Character Override Hak) divides by the UI scale it reads there.
/// </summary>
public sealed class DevicePropertyTests
{
    [Fact]
    public void HelloCarriesTheDeviceProperties()
    {
        var hello = new HelloMessage { PlayerName = "P", Password = "pw", DeviceProperties = { ["gui_scale"] = 125, ["gui_width"] = 1920, ["ui.large-font"] = 0 } };
        var read = HelloMessage.Read(new MessageReader(hello.Write()));
        Assert.Equal("pw", read.Password);
        Assert.Equal(new Dictionary<string, int> { ["gui_scale"] = 125, ["gui_width"] = 1920, ["ui.large-font"] = 0 }, read.DeviceProperties);
        // A client that sends none (an older build) reads as having advertised nothing.
        var old = HelloMessage.Read(new MessageReader(new MessageWriter(MessageType.Hello).Str("P").Str("").Str("").Bool(false).Str("").Bool(true).Str("").Str("").ToArray()));
        Assert.Empty(old.DeviceProperties);
    }

    [DataFact]
    public void ThePlayersCreatureKnowsWhatItsClientAdvertised()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame();
        var world = new World(resources);
        world.Register(world.Module);
        var area = new Area { ResRef = "device", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        var server = new GameServer(world, new ServerOptions { StartArea = area.ResRef, DefaultAppearance = 6, Vault = VaultMode.Local });
        var (client, wire) = LoopbackConnection.CreatePair();
        server.Accept(wire);
        client.Send(new HelloMessage { PlayerName = "Device", DeviceProperties = { ["gui_scale"] = 150, ["ui.large-font"] = 1 } }.Write());
        for (int i = 0; i < 3; i++) server.Tick(1f / 30);
        var pc = server.Sessions.Single().Creature!;
        Assert.Equal(150, pc.Client.DeviceProperties["gui_scale"]);
        Assert.Equal(1, pc.Client.DeviceProperties["ui.large-font"]);
        Assert.False(pc.Client.DeviceProperties.ContainsKey("gui_width"));
    }
}
