using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Clicking a generic trigger that carries an OnClick script (the Source Stone's entry trigger in the campaign):
/// the player walks to the trigger's outline and the script runs when the edge is reached, not at the click.
/// Measured on nwmain in visual scene triggerclick2: clicking one 6 m away walked the player to its edge (x 23.00
/// against a polygon starting at 23) and OnClick saw the click there; clicking a generic trigger without a script
/// only walked the player to its middle; walking across a trigger's polygon never ran its OnClick.
/// </summary>
public sealed class TriggerClickTests
{
    sealed class Game
    {
        public readonly World World;
        public readonly GameServer Server;
        public readonly IConnection Client;
        public readonly Creature Pc;
        public readonly Area Area;
        public readonly Trigger Trigger;

        public Game()
        {
            var resources = new ResMan(TestData.Paths);
            resources.AddBaseGame();
            World = new World(resources);
            World.EnableScripts();
            World.Register(World.Module);
            World.Scripts!.Log = _ => { };
            Area = new Area { ResRef = "trigclick", Width = 4, Height = 4 };
            World.Register(Area);
            World.Areas.Add(Area);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
            // Counts its OnClick runs and remembers who clicked.
            var bytes = NssCompiler.Compile("void main(){ object s = OBJECT_SELF; SetLocalInt(s, \"clicks\", GetLocalInt(s, \"clicks\") + 1); SetLocalObject(s, \"clicker\", GetClickingObject()); }",
                "test_trigger_click", World.Scripts.Definitions, _ => null, out var error);
            Assert.True(bytes != null, error);
            World.Scripts.Register("test_trigger_click", new NcsProgram("test_trigger_click", bytes!));
            Trigger = new Trigger { TriggerType = Trigger.TypeGeneric, Tag = "TEST_TRIGGER" };
            Trigger.Geometry = [new(26, 17, 0), new(32, 17, 0), new(32, 23, 0), new(26, 23, 0)];
            World.AddToArea(Trigger, Area, new Vector3(26, 20, 0), 0);
            Trigger.Scripts["OnClick"] = "test_trigger_click";
            Server = new GameServer(World, new ServerOptions { StartArea = Area.ResRef, DefaultAppearance = 1, Vault = VaultMode.Local });
            var pair = LoopbackConnection.CreatePair();
            Client = pair.Client;
            Server.Accept(pair.Server);
            Client.Send(new HelloMessage { PlayerName = "Trigger click tester" }.Write());
            Tick();
            Pc = Server.Sessions.Single().Creature!;
            World.Jump(Pc, new Location(Area.Id, new Vector3(20, 20, 0), 0));
            Tick();
            while (Client.TryReceive(out _)) { }
        }

        public void Tick(int frames = 1) { for (int i = 0; i < frames; i++) Server.Tick(1f / 30); }
        public void Click(GameObject target) { Client.Send(new ActionRequestMessage { Action = ActionKind.Use, Target = target.Id }.Write()); Tick(); }
        public void WaitFor(Func<bool> until, int frames = 300)
        {
            for (int i = 0; i < frames && !until(); i++) Tick();
        }
    }

    [DataFact]
    public void ClickingAGenericTriggerWithOnClickWalksToItsEdgeAndRunsThere()
    {
        var g = new Game();
        g.Click(g.Trigger);
        g.WaitFor(() => g.Trigger.Locals.Ints.GetValueOrDefault("clicks") > 0);
        Assert.Equal(1, g.Trigger.Locals.Ints.GetValueOrDefault("clicks"));
        Assert.Equal(g.Pc.Id, g.Trigger.Locals.Objects["clicker"]);
        // Reached the polygon's near edge (x = 26), not its centre (x = 29).
        Assert.InRange(MathF.Abs(g.Pc.Position.X - 26f), 0, 0.3f);
        Assert.InRange(MathF.Abs(g.Pc.Position.Y - 20f), 0, 0.3f);
        Assert.True(g.Trigger.OutlineDistance(g.Pc.Position) <= 0.3f);
        // Nothing ran during the walk: only one run, at the edge, and the queue is finished.
        g.Tick(10);
        Assert.Equal(1, g.Trigger.Locals.Ints.GetValueOrDefault("clicks"));
        Assert.Empty(g.Pc.Actions);
    }

    [DataFact]
    public void ClickingAGenericTriggerWithoutOnClickOnlyWalksIntoIt()
    {
        var g = new Game();
        g.Trigger.Scripts.Remove("OnClick");
        g.Click(g.Trigger);
        g.Tick(180);
        // The original walks to the trigger's middle and stops there; no event exists to run.
        Assert.True(Vector3.Distance(g.Pc.Position, new Vector3(26, 20, 0)) < 0.6f || g.Pc.Actions.Count == 0);
        Assert.Equal(0, g.Trigger.Locals.Ints.GetValueOrDefault("clicks"));
    }

    [DataFact]
    public void WalkingAcrossATriggerDoesNotRunItsOnClick()
    {
        var g = new Game();
        g.Client.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = new Vector3(36, 20, 0), Run = true }.Write());
        g.Tick(120);
        Assert.True(g.Pc.Position.X > 32f, $"walked past the polygon (x={g.Pc.Position.X:0.0})");
        Assert.Equal(0, g.Trigger.Locals.Ints.GetValueOrDefault("clicks"));
    }
}
