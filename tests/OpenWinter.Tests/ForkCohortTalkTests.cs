using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using System.Numerics;
using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The cohort window's rules (a fork addition).</summary>
public class ForkCohortTalkTests
{
    [DataFact]
    public void TheDefendSwitchIsTheAssociateAisNumber()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = System.Text.Encoding.Latin1.GetString(rm.Read("x0_i0_assoc", ResType.Nss)!);
        var m = Regex.Match(source, @"NW_ASC_MODE_DEFEND_MASTER\s*=\s*0x([0-9A-Fa-f]+)");
        Assert.True(m.Success);
        Assert.Equal(ForkCohortTalk.DefendMaster, Convert.ToInt32(m.Groups[1].Value, 16));
    }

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
        public readonly List<(string Kind, JsonElement Data)> Notes = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Notes.Add((kind, JsonSerializer.SerializeToElement(data)));
    }

    static (World, Output, Creature Pc, Creature Cohort) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.Factions.Load(rm);
        var output = new Output();
        w.Output = output;
        var area = new Area { ResRef = "cohort_test", Tag = "cohort_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        Creature Add(string tag, float x)
        {
            var c = new Creature { Tag = tag, Faction = FactionTable.PlayerFaction, CurrentHitPoints = 20, MaxHitPoints = 20 };
            w.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            return c;
        }
        var pc = Add("pc", 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var cohort = Add("prc_cohort", 12);
        cohort.Scripts["ScriptDialogue"] = ForkCohortTalk.Script;
        AssociateService.Add(w, pc, cohort, AssociateService.Henchman);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkCohortTalk.System)] = ForkSystems.New;
        return (w, output, pc, cohort);
    }

    [DataFact]
    public void TheWindowTakesTheConversationsPlaceOnlyWhenTheSystemIsOn()
    {
        var (w, output, pc, cohort) = Make();
        Assert.True(ForkCohortTalk.Talk(w, pc, cohort));
        Assert.Single(output.Notes, n => n.Kind == "cohort");
        w.Module.Locals.Ints[ForkSystems.Variable(ForkCohortTalk.System)] = ForkSystems.Prc;
        Assert.False(ForkCohortTalk.Talk(w, pc, cohort));
    }

    [DataFact]
    public void TacticsAreSetAndPartingSendsItAway()
    {
        var (w, output, pc, cohort) = Make();
        void Ask(string kind, object data) { output.Notes.Clear(); ClientRequests.Handle(w, pc, kind, JsonSerializer.Serialize(data)); }
        Ask("cohort-tactics", new { target = cohort.Id, stealth = 2, defend = true });
        var told = output.Notes.Single(n => n.Kind == "cohort").Data;
        Assert.Equal(2, told.GetProperty("stealth").GetInt32());
        Assert.True(told.GetProperty("defend").GetBoolean());
        Ask("cohort-dismiss", new { target = cohort.Id });
        Assert.Contains(output.Notes, n => n.Kind == "cohort-gone");
        Assert.NotEqual(pc.Id, cohort.Master);
    }
}
