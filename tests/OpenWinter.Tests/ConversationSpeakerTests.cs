using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A conversation entry's Speaker tag names a creature that may not be at hand. Measured on nwmain
/// (25 Dec 2026, visual scene convospeakerpick): such an entry is skipped and the next entry of the
/// same list is taken; one that does not exist, is dead, is in another area or stands farther than
/// ~12.2 m from the player leaves its line out. The riisi dialog's "I have a question" reply names
/// the three henchmen in turn (x0_hen_xan, x0_hen_dor, then the owner) and showed Xanos's line while
/// he was in another area.
/// </summary>
public sealed class ConversationSpeakerTests
{
    sealed class Messages : IWorldOutput
    {
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    sealed class Fixture
    {
        public readonly World World;
        public readonly Area Area;
        public readonly Area FarArea;
        public readonly Creature Pc, Npc;
        public readonly ConversationService Convo;
        public readonly List<DialogView> Views = new();

        public Fixture()
        {
            var memory = new MemorySource("authored speaker tests");
            void Def(string res, string tag)
            {
                memory.Set(ResKey.Of(res, ResType.Are), Gff.Write(new GffStruct().SetString("Tag", tag).SetInt("Width", 1).SetInt("Height", 1), "ARE "));
                memory.Set(ResKey.Of(res, ResType.Git), Gff.Write(new GffStruct(), "GIT "));
            }
            Def("spkarea", "SPK");
            Def("spkfar", "SPKFAR");
            GffStruct Link(int i) => new GffStruct().SetDWord("Index", (uint)i).SetResRef("Active", "");
            GffStruct Entry(string text, string speaker, params int[] replies) =>
                new GffStruct().SetLocString("Text", new LocString(text)).SetString("Speaker", speaker)
                    .SetResRef("Script", "").SetList("RepliesList", replies.Select(Link).ToList());
            GffStruct Reply(string text, params int[] entries) =>
                new GffStruct().SetLocString("Text", new LocString(text)).SetResRef("Script", "")
                    .SetList("EntriesList", entries.Select(Link).ToList());
            // The riisi shape: reply "Ask." offers [Xanos line, Dorna line, owner line].
            memory.Set(ResKey.Of("spk_dlg", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "").SetResRef("EndConverAbort", "")
                .SetList("StartingList", [Link(0)])
                .SetList("EntryList", [
                    Entry("Hi, ask me.", "", 0),
                    Entry("Xanos line.", "x0_hen_xan", 0),
                    Entry("Dorna line.", "x0_hen_dor", 0),
                    Entry("Owner line.", "", 0)])
                .SetList("ReplyList", [Reply("Ask.", 1, 2, 3)]), "DLG "));
            // The every-entry-out shape: reply "Ask." offers only a missing speaker's line and the owner's.
            memory.Set(ResKey.Of("spk_all", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "").SetResRef("EndConverAbort", "")
                .SetList("StartingList", [Link(0)])
                .SetList("EntryList", [
                    Entry("Hi, ask me.", "", 0),
                    Entry("Xanos line.", "x0_hen_xan", 1),
                    Entry("Dorna line.", "x0_hen_dor", 1)])
                .SetList("ReplyList", [
                    Reply("Ask.", 1, 2),
                    Reply("Bye.")]), "DLG "));
            // StartingList whose first entry names a missing speaker, the second is the owner's.
            memory.Set(ResKey.Of("spk_start", ResType.Dlg), Gff.Write(new GffStruct()
                .SetResRef("EndConversation", "").SetResRef("EndConverAbort", "")
                .SetList("StartingList", [Link(0), Link(1)])
                .SetList("EntryList", [
                    Entry("Xanos line.", "x0_hen_xan", 0),
                    Entry("Owner line.", "", 0),
                    Entry("Bye.", "")])
                .SetList("ReplyList", [Reply("Again.", 2)]), "DLG "));
            var resources = new ResMan(TestData.Paths); resources.Add(memory); resources.AddBaseGame(includeUserOverride: false);
            World = new World(resources) { Output = new Messages() };
            World.Register(World.Module); World.EnableScripts();
            var loader = new AreaLoader(World);
            Area = loader.Load("spkarea"); World.Areas.Add(Area);
            FarArea = loader.Load("spkfar"); World.Areas.Add(FarArea);
            foreach (var a in new[] { Area, FarArea })
            {
                a.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 3, true);
                a.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 3, true);
            }
            var (_, server) = LoopbackConnection.CreatePair();
            Pc = new Creature { Tag = "PC", Player = new PlayerSession { Connection = server } };
            Npc = new Creature { Tag = "NPC", Conversation = "spk_dlg" };
            World.AddToArea(Pc, Area, new Vector3(10, 10, 0), 0, exact: true);
            World.AddToArea(Npc, Area, new Vector3(12, 10, 0), 0, exact: true);
            Convo = World.System<ConversationService>();
            Convo.Show += (_, v) => Views.Add(v);
        }

        public Creature Henchman(string tag, Vector3 at, Area? area = null)
        {
            var c = new Creature { Tag = tag, Name = new LocString(tag) };
            World.AddToArea(c, area ?? Area, at, 0, exact: true);
            return c;
        }
    }

    [DataFact]
    public void AnEntryWhoseSpeakerIsNotAtHandIsSkippedForTheNextEntryOfTheSameList()
    {
        var f = new Fixture();
        var xan = f.Henchman("x0_hen_xan", new Vector3(12, 12, 0));
        var dor = f.Henchman("x0_hen_dor", new Vector3(12, 8, 0));
        Assert.True(f.Convo.Start(f.Npc, f.Pc, ""));
        f.Convo.Choose(f.Pc, 0);
        // Both are beside the player: the first entry (Xanos) is shown.
        Assert.Equal("Xanos line.", f.Views[^1].Text);
        Assert.Equal(xan.Id, f.Views[^1].Speaker);

        // Xanos goes to another area: his line is skipped and Dorna's is shown.
        f.World.ToLimbo(xan);
        f.World.AddToArea(xan, f.FarArea, new Vector3(2, 2, 0), 0, exact: true);
        f.Convo.Start(f.Npc, f.Pc, "");
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Dorna line.", f.Views[^1].Text);
        Assert.Equal(dor.Id, f.Views[^1].Speaker);

        // Dorna stands 13 m off (same area): her line is skipped too and the owner speaks.
        dor.Position = new Vector3(10, 23, 0);
        f.Convo.Start(f.Npc, f.Pc, "");
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Owner line.", f.Views[^1].Text);
        Assert.Equal(f.Npc.Id, f.Views[^1].Speaker);

        // A dead Dorna does not count as present either.
        dor.Position = new Vector3(12, 8, 0);
        dor.IsDead = true;
        f.Convo.Start(f.Npc, f.Pc, "");
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Owner line.", f.Views[^1].Text);
    }

    [DataFact]
    public void ASpeakerWithinRangeOfThePlayerSpeaksEvenWhenFarFromTheOwner()
    {
        // Measured on nwmain: 12.15 m from the player speaks, 12.2 m does not; the distance is to
        // the player, not to the owner (a speaker 10.5 m from the owner and 9 m from the player speaks).
        var f = new Fixture();
        var xan = f.Henchman("x0_hen_xan", new Vector3(10, 10 + 12.15f, 0));
        Assert.True(f.Convo.Start(f.Npc, f.Pc, ""));
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Xanos line.", f.Views[^1].Text);
        xan.Position = new Vector3(10, 10 + 12.2f, 0);
        f.Convo.Start(f.Npc, f.Pc, "");
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Owner line.", f.Views[^1].Text);
    }

    [DataFact]
    public void ASpeakerIsJudgedByDistanceToThePlayerNotTheOwner()
    {
        // The speaker stands 10.5 m from the owner but only 9 m from the player: it speaks (the
        // range is to the player).
        var f = new Fixture();
        var xan = f.Henchman("x0_hen_xan", new Vector3(10.17f, 16.73f, 0));
        Assert.True(f.Convo.Start(f.Npc, f.Pc, ""));
        f.Convo.Choose(f.Pc, 0);
        Assert.Equal("Xanos line.", f.Views[^1].Text);
        Assert.Equal(xan.Id, f.Views[^1].Speaker);
    }

    [DataFact]
    public void WhenEveryEntryOfAnAnswerIsOutTheAnswerEndsTheConversation()
    {
        var f = new Fixture();
        Assert.True(f.Convo.Start(f.Npc, f.Pc, "spk_all"));
        f.Convo.Choose(f.Pc, 0);
        Assert.False(f.Convo.IsInConversation(f.Pc));
    }

    [DataFact]
    public void AStartLineWhoseSpeakerIsOutIsSkippedForTheNextStartLine()
    {
        var f = new Fixture();
        Assert.True(f.Convo.Start(f.Npc, f.Pc, "spk_start"));
        Assert.Equal("Owner line.", f.Views[^1].Text);
        Assert.Equal(f.Npc.Id, f.Views[^1].Speaker);
    }
}
