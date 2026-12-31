using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A looping pose a script holds (Drogan laid out by PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 9999) for a cutscene)
/// lives only in the client's animator: the server sends the animation once. A player who leaves the area and comes
/// back gets a fresh view, so the spawn has to carry the pose again or the creature stands up.
/// </summary>
public sealed class HeldPoseTests
{
    sealed class Fixture
    {
        public readonly World World;
        public readonly Area Area;
        public readonly Area Other;
        public readonly GameServer Server;
        public readonly IConnection Client;
        public readonly Creature Pc;

        public Fixture()
        {
            var resources = new ResMan(TestData.Paths);
            resources.AddBaseGame();
            World = new World(resources);
            World.Register(World.Module);
            Area = new Area { ResRef = "pose_area", Width = 4, Height = 4 };
            Other = new Area { ResRef = "pose_other", Width = 4, Height = 4 };
            foreach (var a in new[] { Area, Other })
            {
                World.Register(a);
                World.Areas.Add(a);
                a.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
                a.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
            }
            Server = new GameServer(World, new ServerOptions { StartArea = Area.ResRef, DefaultAppearance = 6, Vault = VaultMode.Local });
            var pair = LoopbackConnection.CreatePair();
            Client = pair.Client;
            Server.Accept(pair.Server);
            Client.Send(new HelloMessage { PlayerName = "Pose tester" }.Write());
            Server.Tick(1f / 30);
            Pc = Server.Sessions.Single().Creature!;
        }

        public Creature Npc()
        {
            var npc = new Creature { AppearanceType = 6, CurrentHitPoints = 50, MaxHitPoints = 50, Plot = true, Faction = FactionTable.Commoner };
            World.AddToArea(npc, Area, new Vector3(10, 10, 0), 0, exact: true, enterEvent: false);
            return npc;
        }

        public void Drain() { while (Client.TryReceive(out _)) { } }

        /// <summary>Leaves the area and comes back; returns the PlayAnimation messages the returning spawn carried.</summary>
        public List<PlayAnimationMessage> AnimationsAfterGoingAndComing(Creature who)
        {
            Server.EnterArea(Pc.Player!, Other, new Vector3(10, 10, 0), 0);
            Server.Tick(1f / 30);
            Drain();
            Server.EnterArea(Pc.Player!, Area, new Vector3(10, 10, 0), 0);
            Server.Tick(1f / 30);
            var result = new List<PlayAnimationMessage>();
            while (Client.TryReceive(out var bytes))
            {
                var r = new MessageReader(bytes);
                if (r.Type != MessageType.PlayAnimation) continue;
                var m = PlayAnimationMessage.Read(r);
                if (m.ObjectId == who.Id) result.Add(m);
            }
            return result;
        }
    }

    [DataFact]
    public void APoseHeldByScriptIsShownAgainToAPlayerWhoComesBackToTheArea()
    {
        var f = new Fixture();
        var npc = f.Npc();
        f.World.Output!.PlayAnimation(npc, 17, 1, 9999);   // ANIMATION_LOOPING_DEAD_BACK
        f.Drain();
        var pose = Assert.Single(f.AnimationsAfterGoingAndComing(npc));
        Assert.Equal("deadbck", pose.Animation);
        Assert.True(pose.Duration > 9000, $"remaining {pose.Duration}");
        Assert.False(pose.Gesture);
    }

    [DataFact]
    public void AStoppedPoseIsNotShownAgain()
    {
        var f = new Fixture();
        var npc = f.Npc();
        f.World.Output!.PlayAnimation(npc, 17, 1, 9999);
        f.World.Output!.PlayAnimation(npc, 0, 1, 0);   // ANIMATION_LOOPING_PAUSE ends the pose
        f.Drain();
        Assert.Empty(f.AnimationsAfterGoingAndComing(npc));
    }
}
