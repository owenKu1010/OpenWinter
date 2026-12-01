using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The original's single-player debug chat: "##DebugMode 1" turns it on and "##dm_runscript name" runs that script as the
/// player. Mods such as Party Size Penalty Manager (dpa_pspm) start themselves this way.
/// </summary>
public sealed class DebugCommandTests : IDisposable
{
    readonly World _world;
    readonly GameServer _server;
    readonly LoopbackConnection _client;

    public DebugCommandTests() : this(singlePlayer: true) { }

    DebugCommandTests(bool singlePlayer)
    {
        var resources = new ResMan(TestData.Paths); resources.AddBaseGame(includeUserOverride: false);
        _world = new World(resources); _world.Register(_world.Module); _world.EnableScripts();
        var area = new Area { ResRef = "debug", Width = 1, Height = 1 };
        _world.Register(area); _world.Areas.Add(area);
        _server = new GameServer(_world, new ServerOptions { StartArea = "debug", Vault = VaultMode.Local, SaveGames = singlePlayer });
        var pair = LoopbackConnection.CreatePair(); _client = pair.Client; _server.Accept(pair.Server);
        _client.Send(new HelloMessage { PlayerName = "Debug tester" }.Write()); _server.Tick(.01f);
        var code = NssCompiler.Compile("void main(){ SetLocalInt(OBJECT_SELF, \"ran\", GetLocalInt(OBJECT_SELF, \"ran\") + 1); }", "dbg_probe", _world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        _world.Scripts.Register("dbg_probe", new NcsProgram("dbg_probe", code!));
    }

    public void Dispose() { }

    int Say(string text)
    {
        _client.Send(new ChatSendMessage { Channel = ChatChannel.Talk, Text = text }.Write());
        _server.Tick(.01f);
        return _world.Get<OpenWinter.Game.Objects.Creature>(_server.Sessions.Single().Creature!.Id)!.Locals.Ints.GetValueOrDefault("ran");
    }

    [DataFact]
    public void ARunscriptNeedsDebugModeAndThenRunsAsThePlayer()
    {
        Assert.Equal(0, Say("##dm_runscript dbg_probe"));
        Assert.Equal(0, Say("##DebugMode 1"));
        Assert.Equal(1, Say("##dm_runscript dbg_probe"));
        Assert.Equal(1, Say("##dm_runscript no_such_script"));
        Assert.Equal(1, Say("##DebugMode 0"));
        Assert.Equal(1, Say("##dm_runscript dbg_probe"));
    }

    [DataFact]
    public void AMultiplayerServerTakesNoDebugCommands()
    {
        using var test = new DebugCommandTests(singlePlayer: false);
        Assert.Equal(0, test.Say("##DebugMode 1"));
        Assert.Equal(0, test.Say("##dm_runscript dbg_probe"));
    }
}
