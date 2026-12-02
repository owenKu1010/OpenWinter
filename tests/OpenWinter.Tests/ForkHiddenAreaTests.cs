using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 142: areas of effect found only by searching (ForkHiddenAreas).</summary>
[Collection("ForkHiddenAreas")]
public class ForkHiddenAreaTests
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
        public readonly List<(string Kind, uint To)> Notes = new();
        public readonly List<string> Lines = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Lines.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Notes.Add((kind, player?.Id ?? GameObject.InvalidId));
    }

    static (World W, OpenWinter.Game.Areas.Area A, Output O, Creature Druid, Creature Pc) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var o = new Output();
        w.Output = o;
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var druid = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = 6, Faction = 1, Name = new LocString("Druid") };
        w.AddToArea(druid, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = 6, Faction = FactionTable.PlayerFaction, Name = new LocString("Pc") };
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        w.AddToArea(pc, area, new(52, 15, 0), 0, exact: true, enterEvent: false);
        return (w, area, o, druid, pc);
    }

    /// <summary>The druid's spike stones: a 3 m circle at (40, 15), Search DC 25.</summary>
    static AreaOfEffect Lay(World w, OpenWinter.Game.Areas.Area area, Creature by)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.AreaOfEffect, SubType = k.Magical, Creator = by.Id };
        e.Ints[0] = 0;   // AOE_PER_FOGACID
        Assert.NotNull(ForkHiddenAreas.Hide(e, 25));
        Assert.NotNull(ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, 3, 0, ""));   // both marks together
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, new Location(area.Id, new Vector3(40, 15, 0), 0), 600);
        return area.Objects.OfType<AreaOfEffect>().Last();
    }

    static int Created(Output o, Creature to) => o.Notes.Count(n => n.Kind == "aoe-created" && n.To == to.Id);

    [DataFact]
    public void ASearchFindsItAndOnlyThenThePlayerSeesIt()
    {
        var (w, area, o, druid, pc) = Make();
        int tries = 0;
        bool pass = false;
        ForkHiddenAreas.Check = (_, dc) => { tries++; Assert.Equal(25, dc); return pass; };
        try
        {
            var stones = Lay(w, area, druid);
            Assert.Equal(25, stones.HideDC);
            Assert.Equal(3f, stones.Radius);
            Assert.True(ForkHiddenAreas.Known(w, stones, druid));
            Assert.False(ForkHiddenAreas.Known(w, stones, pc));
            Assert.Equal(0, o.Notes.Count(n => n.Kind == "aoe-created"));      // nobody who can see it is a player

            for (int i = 0; i < 10; i++) w.Step(.1f);
            Assert.Equal(0, tries);                                            // 9 m from the edge: out of reach
            pc.Position = new Vector3(45, 15, 0);                              // 2 m from the edge
            for (int i = 0; i < 10; i++) w.Step(.1f);
            Assert.Equal(1, tries);                                            // once a round
            Assert.Equal(0, Created(o, pc));
            pass = true;
            for (int i = 0; i < 70; i++) w.Step(.1f);
            Assert.Equal(2, tries);
            Assert.True(ForkHiddenAreas.Known(w, stones, pc));
            Assert.Equal(1, Created(o, pc));
            Assert.Contains("发现了一处隐藏的魔法区域。", o.Lines);
            Assert.False(ForkHiddenAreas.Found(w, stones, pc));                // already knew
            for (int i = 0; i < 70; i++) w.Step(.1f);
            Assert.Equal(2, tries);
        }
        finally { ForkHiddenAreas.Check = null; }
    }

    [DataFact]
    public void ItsMakersSideSeesItAndTheClassicRulesShowIt()
    {
        var (w, area, o, _, pc) = Make();
        var own = Lay(w, area, pc);
        Assert.True(ForkHiddenAreas.Known(w, own, pc));
        Assert.Equal(1, Created(o, pc));

        var (cw, carea, co, cdruid, cpc) = Make(classic: true);
        var plain = Lay(cw, carea, cdruid);
        Assert.Equal(0, plain.HideDC);
        Assert.True(ForkHiddenAreas.Known(cw, plain, cpc));
        Assert.Contains(co.Notes, n => n.Kind == "aoe-created" && n.To == GameObject.InvalidId);
    }
}
