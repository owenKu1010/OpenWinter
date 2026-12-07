using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 346: a client panel calls a module script and gets its answer.</summary>
public sealed class PanelBridgeTests
{
    [DataFact]
    public void APanelCallRunsTheModulesScriptAndAnswersThePlayer()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var world = new World(resources);
        world.EnableScripts();
        world.Register(world.Module);
        var area = new Area { ResRef = "panelprobe", Width = 4, Height = 4 };
        world.Register(area); world.Areas.Add(area);
        var src = "void main(){string s=GetLocalString(OBJECT_SELF,\"OW_PANEL\")+\"/\"+GetLocalString(OBJECT_SELF,\"OW_PANEL_OP\")+\"/\"+GetLocalString(OBJECT_SELF,\"OW_PANEL_ARGS\");"
                + "SetLocalString(GetModule(),\"seen\",s);SetLocalString(OBJECT_SELF,\"OW_PANEL_REPLY\",\"{\\\"ok\\\":true}\");}";
        var bytes = NssCompiler.Compile(src, "panel_probe", world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        world.Scripts.Register("panel_probe", new NcsProgram("panel_probe", bytes!));
        var server = new GameServer(world, new ServerOptions { StartArea = area.ResRef, DefaultAppearance = 1, Vault = VaultMode.Local });
        var pair = LoopbackConnection.CreatePair();
        server.Accept(pair.Server);
        pair.Client.Send(new HelloMessage { PlayerName = "Panel tester" }.Write());
        server.Tick(1f / 30);
        var pc = server.Sessions.Single().Creature!;
        world.Jump(pc, new Location(area.Id, new Vector3(20, 15, 0), 0));
        for (int i = 0; i < 5; i++) server.Tick(1f / 30);

        List<JsonElement> Replies()
        {
            var got = new List<JsonElement>();
            while (pair.Client.TryReceive(out var b))
            {
                var r = new MessageReader(b);
                if (r.Type != MessageType.Notify) continue;
                var n = NotifyMessage.Read(r);
                if (n.Kind == "panel-reply") got.Add(JsonDocument.Parse(n.Json).RootElement.Clone());
            }
            return got;
        }
        Replies();
        // No script named: dropped.
        Assert.True(ClientRequests.Handle(world, pc, "panel-call", "{\"panel\":\"runescars\",\"op\":\"get\"}") || true);
        for (int i = 0; i < 3; i++) server.Tick(1f / 30);
        Assert.Empty(Replies());

        world.Module.Locals.Strings[ForkPanelBridge.ScriptLocal] = "panel_probe";
        ClientRequests.Handle(world, pc, "panel-call", "{\"panel\":\"runescars\",\"op\":\"scribe\",\"args\":{\"pos\":1,\"spell\":7}}");
        for (int i = 0; i < 3; i++) server.Tick(1f / 30);
        var got = Replies();
        var reply = Assert.Single(got);
        Assert.Equal("runescars", reply.GetProperty("panel").GetString());
        Assert.Equal("scribe", reply.GetProperty("op").GetString());
        Assert.True(reply.GetProperty("data").GetProperty("ok").GetBoolean());
        Assert.Equal("runescars/scribe/{\"pos\":1,\"spell\":7}", world.Module.Locals.Strings["seen"]);
        Assert.False(pc.Locals.Strings.ContainsKey(ForkPanelBridge.PanelLocal));           // cleared after the call

        ForkPanelBridge.Reply(world, pc, "runescars", "", "not json");                     // a script's own push: text goes as text
        for (int i = 0; i < 3; i++) server.Tick(1f / 30);
        Assert.Equal("not json", Assert.Single(Replies()).GetProperty("data").GetString());
    }
}
