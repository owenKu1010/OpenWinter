using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Conversations with no player in them, as measured on the original (parity suite convoself and convoself_time,
/// visual scene convoself): ActionStartConversation(OBJECT_SELF) runs the creature's own OnConversation with
/// itself as the last speaker and no PCSpeaker; its BeginConversation opens a dialog that no player takes part
/// in — the lines are spoken to the players around their speaker (bubble and chat, no dialog window) and a single
/// blank "Continue" answer is taken on its own after the line's time, while a line with a real answer waits.
/// The stock <c>2q6k_morag_d</c> Host Tower cutscene is written this way.
/// </summary>
public sealed class ConversationSelfTests
{
    sealed class Messages : IWorldOutput
    {
        public readonly List<(GameObject Speaker, string Text, int Volume)> Spoken = new();
        public void Speak(GameObject speaker, string text, int volume) => Spoken.Add((speaker, text, volume));
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    sealed class Fixture
    {
        public readonly World World;
        public readonly Area Area;
        public readonly Creature Pc, Npc, Other;
        public readonly ConversationService Convo;
        public readonly Messages Out = new();
        public readonly List<DialogView> Views = new();

        public Fixture(bool waypointBeforeNpc = false)
        {
            var memory = new MemorySource("authored self-conversation tests");
            memory.Set(ResKey.Of("selfarea", ResType.Are), Gff.Write(new GffStruct().SetString("Tag", "SELF").SetInt("Width", 1).SetInt("Height", 1), "ARE "));
            memory.Set(ResKey.Of("selfarea", ResType.Git), Gff.Write(new GffStruct(), "GIT "));
            GffStruct Link(int i) => new GffStruct().SetDWord("Index", (uint)i).SetResRef("Active", "");
            List<GffStruct> Links(int reply) => reply < 0 ? new List<GffStruct>() : new List<GffStruct> { Link(reply) };
            GffStruct Entry(string text, int reply = -1) => new GffStruct().SetLocString("Text", new LocString(text)).SetResRef("Script", "self_e0").SetList("RepliesList", Links(reply));
            GffStruct Blank(int entry) => new GffStruct().SetLocString("Text", new LocString("")).SetList("EntriesList", [Link(entry)]);
            // Three lines chained by blank answers: the third has no answer and ends the conversation.
            memory.Set(ResKey.Of("self_dlg", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "self_end").SetResRef("EndConverAbort", "self_abort")
                .SetList("StartingList", [Link(0)])
                .SetList("EntryList", [Entry("First line.", 0), Entry("Second line.", 1), Entry("Third line.")])
                .SetList("ReplyList", [Blank(1), Blank(2)]), "DLG "));
            // One line named by a Speaker tag (the creature's own tag, also carried by a waypoint), one without.
            memory.Set(ResKey.Of("self_named", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "self_end").SetResRef("EndConverAbort", "self_abort")
                .SetList("StartingList", [Link(0)])
                .SetList("EntryList", [
                    new GffStruct().SetString("Speaker", "NPC").SetLocString("Text", new LocString("Line named by tag.")).SetResRef("Script", "self_e0").SetList("RepliesList", Links(0)),
                    Entry("Line from the owner.")])
                .SetList("ReplyList", [Blank(1)]), "DLG "));
            // First line offers a real answer: nobody can pick it, so the dialog waits (as on the original).
            memory.Set(ResKey.Of("self_wait", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "self_end").SetResRef("EndConverAbort", "self_abort")
                .SetList("StartingList", [Link(0)])
                .SetList("EntryList", [Entry("Pick one.", 0), Entry("Second line.")])
                .SetList("ReplyList", [new GffStruct().SetLocString("Text", new LocString("Answer.")).SetList("EntriesList", [Link(1)])]), "DLG "));
            var resources = new ResMan(TestData.Paths); resources.Add(memory); resources.AddBaseGame(includeUserOverride: false);
            World = new World(resources) { Output = Out };
            World.Register(World.Module); World.EnableScripts();
            Area = new AreaLoader(World).Load("selfarea"); World.Areas.Add(Area);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 3, true);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 3, true);
            var (_, server) = LoopbackConnection.CreatePair();
            Pc = new Creature { Tag = "PC", Player = new PlayerSession { Connection = server } };
            Npc = new Creature { Tag = "NPC", Conversation = "self_dlg" };
            Other = new Creature { Tag = "OTHER", Conversation = "self_dlg" };
            World.AddToArea(Pc, Area, new Vector3(10, 10, 0), 0, exact: true);
            // The Host Tower's waypoint 2Q6K_MORAG is loaded before Morag herself: a waypoint sharing the
            // speaking creature's tag must not take its lines (visual scene convospeaker).
            if (waypointBeforeNpc) World.AddToArea(new Waypoint { Tag = "NPC" }, Area, new Vector3(11, 10, 0), 0, exact: true);
            World.AddToArea(Npc, Area, new Vector3(12, 10, 0), 0, exact: true);
            World.AddToArea(Other, Area, new Vector3(12, 12, 0), 0, exact: true);
            Convo = World.System<ConversationService>();
            Convo.Show += (_, v) => Views.Add(v);
            // nw_c2_default4 / 2q6_morag_4 shape: record who the OnConversation sees, then BeginConversation() with no partner.
            Script("self_conv", "void main(){SetLocalInt(OBJECT_SELF,\"onconv\",GetLocalInt(OBJECT_SELF,\"onconv\")+1);"
                + "SetLocalString(OBJECT_SELF,\"speaker\",GetTag(GetLastSpeaker()));"
                + "SetLocalInt(OBJECT_SELF,\"spkself\",GetLastSpeaker()==OBJECT_SELF);"
                + "SetLocalInt(OBJECT_SELF,\"listen\",GetListenPatternNumber());"
                + "SetLocalInt(OBJECT_SELF,\"psvalid\",GetIsObjectValid(GetPCSpeaker()));"
                + "SetLocalInt(OBJECT_SELF,\"began\",BeginConversation());}");
            Npc.Scripts["ScriptDialogue"] = "self_conv";
            Other.Scripts["ScriptDialogue"] = "self_conv";
            // Entry script: who does the dialog run on, and is a player part of it?
            Script("self_e0", "void main(){SetLocalInt(GetModule(),\"entries\",GetLocalInt(GetModule(),\"entries\")+1);"
                + "SetLocalString(GetModule(),\"lastEntrySelf\",GetTag(OBJECT_SELF));"
                + "SetLocalInt(GetModule(),\"entryPs\",GetIsObjectValid(GetPCSpeaker()));"
                + "SetLocalInt(GetModule(),\"entrySelfTalking\",IsInConversation(OBJECT_SELF));"
                + "SetLocalInt(GetModule(),\"entryPcTalking\",IsInConversation(GetFirstPC()));}");
            Script("self_end", "void main(){SetLocalInt(GetModule(),\"ended\",GetLocalInt(GetModule(),\"ended\")+1);}");
            Script("self_abort", "void main(){SetLocalInt(GetModule(),\"aborted\",GetLocalInt(GetModule(),\"aborted\")+1);}");
            Script("self_ask", "void main(){ActionStartConversation(GetObjectByTag(GetLocalString(OBJECT_SELF,\"to\")),GetLocalString(OBJECT_SELF,\"dlg\"),FALSE,FALSE);}");
        }

        public void Script(string name, string source)
        {
            var bytes = NssCompiler.Compile(source, name, World.Scripts!.Definitions, _ => null, out var error);
            Assert.True(bytes != null, error); World.Scripts.Register(name, new NcsProgram(name, bytes!));
        }

        /// <summary>The creature asks the tagged object (itself when <paramref name="to"/> is null).</summary>
        public void Ask(Creature who, Creature? to = null, string dialog = "")
        {
            who.Locals.Strings["to"] = (to ?? who).Tag;
            who.Locals.Strings["dlg"] = dialog;
            World.Scripts!.Run("self_ask", who.Id);
            for (int i = 0; i < 5; i++) World.Step(0.1f);
        }

        public void Step(float seconds)
        {
            for (float t = 0; t < seconds; t += 0.1f) World.Step(0.1f);
        }

        public int Module(string key) => World.Module.Locals.Ints.GetValueOrDefault(key);
    }

    [DataFact]
    public void ACreatureAskingItselfRunsItsOwnConversationAndItsDialogWithNoPlayerInIt()
    {
        var f = new Fixture();
        f.Ask(f.Npc);
        // Own OnConversation ran with itself as the last speaker, no listen pattern and no PC speaker.
        Assert.Equal(1, f.Npc.Locals.Ints.GetValueOrDefault("onconv"));
        Assert.Equal("NPC", f.Npc.Locals.Strings.GetValueOrDefault("speaker"));
        Assert.Equal(1, f.Npc.Locals.Ints.GetValueOrDefault("spkself"));
        Assert.Equal(-1, f.Npc.Locals.Ints.GetValueOrDefault("listen"));
        Assert.Equal(0, f.Npc.Locals.Ints.GetValueOrDefault("psvalid"));
        // BeginConversation() opened its default dialog: no window for the player, the line spoken around the NPC.
        Assert.Equal(1, f.Npc.Locals.Ints.GetValueOrDefault("began"));
        Assert.True(f.Convo.IsInConversation(f.Npc));
        Assert.False(f.Convo.IsInConversation(f.Pc));
        Assert.Empty(f.Views);
        Assert.Equal("NPC", f.Out.Spoken.Single().Speaker.Tag);
        Assert.Same(f.Npc, f.Out.Spoken.Single().Speaker);
        Assert.Equal(("First line.", 0), (f.Out.Spoken.Single().Text, f.Out.Spoken.Single().Volume));
        Assert.Equal(1, f.Module("entries"));
        // The dialog scripts run on the NPC, with no PC speaker.
        Assert.Equal(0, f.Module("entryPs"));
        Assert.Equal(1, f.Module("entrySelfTalking"));
        Assert.Equal(0, f.Module("entryPcTalking"));
        Assert.Equal("NPC", f.World.Module.Locals.Strings.GetValueOrDefault("lastEntrySelf"));

        // Blank answers are taken by themselves after each line's time; the last line ends the conversation.
        f.Step(12f);
        Assert.Equal(3, f.Module("entries"));
        Assert.Equal(1, f.Module("ended"));
        Assert.Equal(0, f.Module("aborted"));
        Assert.False(f.Convo.IsInConversation(f.Npc));
        Assert.Equal(new[] { "First line.", "Second line.", "Third line." }, f.Out.Spoken.Select(s => s.Text));
        Assert.All(f.Out.Spoken, s => Assert.Same(f.Npc, s.Speaker));
        Assert.Empty(f.Views);
    }

    [DataFact]
    public void ASpeakerTagSharedWithAWaypointStillNamesTheCreature()
    {
        var f = new Fixture(waypointBeforeNpc: true);
        Assert.IsType<Waypoint>(f.World.ByTag("NPC")[0]);   // the waypoint is found first by tag, as in map_m2qk02
        f.Npc.Conversation = "self_named";
        f.Ask(f.Npc);
        f.Step(4f);
        Assert.Equal(new[] { "Line named by tag.", "Line from the owner." }, f.Out.Spoken.Select(s => s.Text));
        Assert.All(f.Out.Spoken, s => Assert.Same(f.Npc, s.Speaker));
    }

    [DataFact]
    public void AnAnswerWithTextIsSpokenAroundTheOwnerAndTakenByItself()
    {
        var f = new Fixture();
        f.Npc.Conversation = "self_wait";
        f.Ask(f.Npc);   // half a second into the first line (9 characters, 0.9 s)
        f.Step(0.8f);
        // Nobody picked the answer: its text ("Answer.") is spoken around the NPC as the next line.
        Assert.Equal(new[] { "Pick one.", "Answer." }, f.Out.Spoken.Select(s => s.Text));
        Assert.True(f.Convo.IsInConversation(f.Npc));
        Assert.Equal(1, f.Module("entries"));
        f.Step(8f);
        Assert.Equal(new[] { "Pick one.", "Answer.", "Second line." }, f.Out.Spoken.Select(s => s.Text));
        Assert.All(f.Out.Spoken, s => Assert.Same(f.Npc, s.Speaker));
        Assert.Equal(2, f.Module("entries"));
        Assert.Equal(1, f.Module("ended"));
        Assert.Equal(0, f.Module("aborted"));
        Assert.False(f.Convo.IsInConversation(f.Npc));
        Assert.Empty(f.Views);
    }

    [DataFact]
    public void AUseablePlaceablesOnUsedAskingForItsOwnConversationRunsItWithNoPlayerInIt()
    {
        var f = new Fixture();
        f.Script("sign_used", "void main(){ActionStartConversation(OBJECT_SELF);}");
        var sign = new Placeable { Tag = "SIGN", Useable = true };
        sign.Template.SetString("Conversation", "self_dlg");
        sign.Scripts["OnUsed"] = "sign_used";
        f.World.AddToArea(sign, f.Area, new Vector3(11.5f, 10, 0), 0, exact: true);
        // The click path on a useable placeable with a Conversation: its OnUsed starts its own conversation, so
        // the engine's default talk with the user does not open on top of it (visual scene convosign: no window,
        // the player who used it is not in it, the entries and their scripts run on the placeable).
        f.Pc.Actions.Add(new InteractAction { Target = sign.Id });
        f.Step(0.3f);
        Assert.True(f.Convo.IsInConversation(sign));
        Assert.False(f.Convo.IsInConversation(f.Pc));
        Assert.Equal("SIGN", f.World.Module.Locals.Strings.GetValueOrDefault("lastEntrySelf"));
        Assert.Equal(0, f.Module("entryPs"));
        Assert.Equal(1, f.Module("entrySelfTalking"));
        Assert.Equal(0, f.Module("entryPcTalking"));
        Assert.Equal("First line.", f.Out.Spoken.Single().Text);
        Assert.Same(sign, f.Out.Spoken.Single().Speaker);
        f.Step(12f);
        Assert.Equal(3, f.Module("entries"));
        Assert.Equal(1, f.Module("ended"));
        Assert.Equal(new[] { "First line.", "Second line.", "Third line." }, f.Out.Spoken.Select(s => s.Text));
        Assert.All(f.Out.Spoken, s => Assert.Same(sign, s.Speaker));
        Assert.False(f.Convo.IsInConversation(sign));
        Assert.Empty(f.Views);
    }

    [DataFact]
    public void BeginConversationBetweenTwoCreaturesRunsTheDialogOnTheLastSpeaker()
    {
        var f = new Fixture();
        // OTHER asks NPC: NPC's OnConversation runs, then BeginConversation() with no partner takes the last speaker
        // (OTHER) as the dialog's owner — the original runs the entries with OBJECT_SELF = OTHER (parity convoself).
        f.Ask(f.Other, f.Npc);
        Assert.Equal(1, f.Npc.Locals.Ints.GetValueOrDefault("onconv"));
        Assert.Equal("OTHER", f.Npc.Locals.Strings.GetValueOrDefault("speaker"));
        Assert.Equal(1, f.Npc.Locals.Ints.GetValueOrDefault("began"));
        Assert.True(f.Convo.IsInConversation(f.Npc));
        Assert.True(f.Convo.IsInConversation(f.Other));
        Assert.False(f.Convo.IsInConversation(f.Pc));
        Assert.Equal("OTHER", f.World.Module.Locals.Strings.GetValueOrDefault("lastEntrySelf"));
        Assert.Equal(0, f.Module("entryPs"));
        Assert.Equal("OTHER", f.Out.Spoken[0].Speaker.Tag);
        f.Step(12f);
        Assert.Equal(3, f.Module("entries"));
        Assert.Equal(1, f.Module("ended"));
        Assert.False(f.Convo.IsInConversation(f.Npc));
        Assert.False(f.Convo.IsInConversation(f.Other));
        Assert.Empty(f.Views);
    }
}
