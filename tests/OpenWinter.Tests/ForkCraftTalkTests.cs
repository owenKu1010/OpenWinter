using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>U line: PRC8's crafting power opens the game's own windows (docs/CRAFTING-NATIVE.md).</summary>
public class ForkCraftTalkTests
{
    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    sealed class Output : IWorldOutput
    {
        public readonly List<string> Kinds = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) => Kinds.Add(kind);
    }

    [DataFact]
    public void OnYourselfItOpensTheCraftsmansWindowUnlessPrcIsChosen()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        var output = new Output();
        w.Output = output;
        var pc = new Creature { Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" } };
        w.Register(pc);
        var self = new SpellCastInfo { SpellId = 2255, Target = pc.Id };

        Assert.True(ForkCraftTalk.Take(w, pc, self, "prc_craft"));
        Assert.Equal(["mcraft-show"], output.Kinds);
        Assert.False(ForkCraftTalk.Take(w, pc, self, "nw_s0_light"));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkCraftTalk.System)] = ForkSystems.Prc;
        Assert.False(ForkCraftTalk.Take(w, pc, self, "prc_craft"));
    }
}
