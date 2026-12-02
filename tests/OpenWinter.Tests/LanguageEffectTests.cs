using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What languages do (tabletop rules): who understands whom, what the rest hear, and lies.</summary>
public class LanguageEffectTests
{
    const int Orc = 0, Common = 1, Druidic = 2;

    static World Languages(ModuleTransitionTests.Fixture f, string creatures = "")
    {
        var w = f.Server.World;
        var source = new MemorySource("languages");
        void Add(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(("2DA V2.0||" + text).Replace("|", "\r\n")));
        Add("fork_language", "   Label Name Bonus Auto Classes Secret Syllables Opener Closer Laugh Gesture|"
            + "0 Orc **** 0 0 0 0 gar_grok_uk **** WAAGH! harhar beats_chest;weighs_your_purse|"
            + "1 Common **** 0 0 0 0 la_mo_ti **** **** **** ****|"
            + "2 Druidic **** 0 0 0 1 rustle_chirp **** **** **** sways;sways|");
        Add("fork_lang_mood", "   Label Name Words|0 Threat threat kill;die|1 Trade trade gold;buy|2 Question asks ****|");
        if (creatures.Length > 0) Add(ForkLanguages.CreatureTable, "   Tag Appearance Race Langs|" + creatures);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        return w;
    }

    static List<ChatMessage> Heard(LoopbackConnection client)
    {
        var messages = new List<ChatMessage>();
        while (client.TryReceive(out var data))
            if ((MessageType)data[0] == MessageType.Chat) messages.Add(ChatMessage.Read(new MessageReader(data)));
        return messages;
    }

    [DataFact]
    public void ACreatureUnderstandsWhatItSpeaksAndWhatMagicLetsIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Languages(f, "0 boss **** **** 0;2|1 **** **** 6 0|");
        var (session, _) = f.Join("Listener");
        var pc = session.Creature!;
        pc.Locals.Ints[ForkLanguages.Local] = 1 << Common;
        Assert.True(ForkLanguages.Understands(w, pc, Common));
        Assert.False(ForkLanguages.Understands(w, pc, Orc));
        Assert.True(ForkLanguages.Literate(w, pc));

        // Another creature: its module's word, its kind's row (a tag before a race), else Common with Intelligence 3.
        var npc = new Creature { Race = 6, Tag = "boss" };
        Assert.Equal((1 << Orc) | (1 << Druidic), ForkLanguages.Known(w, npc));
        npc.Tag = "grunt";
        Assert.Equal(1 << Orc, ForkLanguages.Known(w, npc));
        npc.Race = 3;
        Assert.Equal(1 << Common, ForkLanguages.Known(w, npc));
        npc.Abilities[NwRules.AbilityInt] = 2;
        Assert.Equal(0, ForkLanguages.Known(w, npc));
        npc.Locals.Strings[ForkLanguages.NpcLocal] = "0";
        Assert.Equal(1 << Orc, ForkLanguages.Known(w, npc));
        Assert.False(ForkLanguages.CanTalk(w, npc, pc));

        // Comprehend languages: hears and reads all, speaks none. Tongues: hears and speaks all, reads none more.
        pc.Locals.Ints[ForkLanguages.HearName] = 1;
        Assert.True(ForkLanguages.Understands(w, pc, Orc));
        Assert.True(ForkLanguages.Understands(w, pc, Orc, written: true));
        Assert.False(ForkLanguages.CanSpeak(w, pc, Orc));
        Assert.True(ForkLanguages.CanTalk(w, npc, pc));
        pc.Locals.Ints.Remove(ForkLanguages.HearName);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectAttackDecrease, SubType = k.Supernatural, Tag = ForkLanguages.AllName, IgnoreImmunity = true }, k.Temporary, pc, 60);
        Assert.True(ForkLanguages.CanSpeak(w, pc, Orc));
        Assert.True(ForkLanguages.Understands(w, pc, Orc));
        Assert.False(ForkLanguages.Understands(w, pc, Orc, written: true));
        w.System<EffectSystem>().RemoveWhere(pc, e => e.Tag == ForkLanguages.AllName);
        Assert.False(ForkLanguages.CanTalk(w, npc, pc));

        // A character that has only been a barbarian can't read.
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBarbarian, Level = 3 });
        Assert.False(ForkLanguages.Literate(w, pc));
        Assert.False(ForkLanguages.Understands(w, pc, Common, written: true));
        pc.Locals.Ints[ForkLanguages.LiterateLocal] = 1;
        Assert.True(ForkLanguages.Literate(w, pc));

        // Classic rules: everybody understands everything.
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(ForkLanguages.Understands(w, new Creature { Race = 6 }, Druidic));
    }

    [DataFact]
    public void WordsNotUnderstoodComeOutForeignButKeepTheirNumbersAndMood()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Languages(f);
        const string said = "Hand over 100 gold or I kill you, <FirstName>!";
        var foreign = ForkSpeech.Foreign(w, said, Orc);
        Assert.Equal(foreign, ForkSpeech.Foreign(w, said, Orc));
        Assert.DoesNotContain("kill", foreign);
        Assert.Contains("100", foreign);
        Assert.Contains("<FirstName>", foreign);
        Assert.Contains("WAAGH!", foreign);
        Assert.Contains("beats chest", foreign);                       // a threat, from "kill"
        Assert.Matches("(gar|grok|uk)", foreign);
        var secret = ForkSpeech.Foreign(w, "kill them", Druidic);
        Assert.DoesNotContain("sways", secret);                        // a secret language gives nothing away
        Assert.DoesNotContain("threat", secret);
        Assert.Equal(said, ForkSpeech.Understood(w, said, Common));
        Assert.StartsWith("〔", ForkSpeech.Understood(w, said, Orc));
    }

    [DataFact]
    public void EachListenerHearsTheWordsOrForeignOnes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Languages(f);
        var (orcSession, orcClient) = f.Join("Grokk");
        var (humanSession, humanClient) = f.Join("Anna");
        var orc = orcSession.Creature!; var human = humanSession.Creature!;
        orc.Locals.Ints[ForkLanguages.Local] = 1 << Orc;
        human.Locals.Ints[ForkLanguages.Local] = 1 << Common;
        human.Position = orc.Position;
        Heard(orcClient); Heard(humanClient);
        // Telepathy reaches across languages for anything that has one.
        Assert.False(ForkLanguages.CanTalk(w, orc, human));
        orc.Locals.Ints[ForkLanguages.TelepathyName] = 100;
        Assert.True(ForkLanguages.CanTalk(w, orc, human));
        orc.Locals.Ints.Remove(ForkLanguages.TelepathyName);

        f.Server.Speak(orc, "I kill you", 0);
        Assert.Equal(ForkSpeech.Understood(w, "I kill you", Orc), Assert.Single(Heard(orcClient)).Text);
        var foreign = Assert.Single(Heard(humanClient)).Text;
        Assert.DoesNotContain("kill", foreign);
        Assert.Equal(ForkSpeech.Foreign(w, "I kill you", Orc), foreign);

        // A player's chat in a language chosen in the chat bar, marked as a lie.
        human.Locals.Ints[ForkLanguages.Local] |= 1 << Orc;
        humanClient.Send(new ChatSendMessage { Channel = ChatChannel.Talk, Text = "nice to meet you", Language = Common + 1, Lie = true }.Write());
        f.Server.Tick(.01f);
        Assert.DoesNotContain("meet", Assert.Single(Heard(orcClient)).Text);
        Assert.Equal("nice to meet you", Assert.Single(Heard(humanClient)).Text);
        Assert.True(ForkLies.Lied(w, human));

        // A conversation line: as it is if someone of the party understands.
        human.Locals.Ints[ForkLanguages.Local] = 1 << Common;
        Assert.Equal(ForkSpeech.Foreign(w, "I kill you", Orc), ForkSpeech.DialogLine(w, orc, human, "I kill you"));
        human.Locals.Ints[ForkLanguages.HearName] = 1;
        Assert.Equal("I kill you", ForkSpeech.DialogLine(w, orc, human, "I kill you"));

        // Classic rules: nothing is filtered.
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        human.Locals.Ints.Remove(ForkLanguages.HearName);
        f.Server.Speak(orc, "I kill you", 0);
        Assert.Equal("I kill you", Assert.Single(Heard(humanClient)).Text);
    }

    [DataFact]
    public void ALieIsBluffAgainstSenseMotiveAndMagicSeesThroughIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var liar = new Creature { Race = 6 }; var mark = new Creature { Race = 6 };
        var dice = ForkLies.Dice;
        try
        {
            ForkLies.Dice = () => 10;
            Assert.False(ForkLies.Lied(w, liar));
            Assert.True(ForkLies.Bluff(w, liar, mark));                    // a tie goes to the better skill: both 0
            Assert.False(ForkLies.Bluff(w, liar, mark, doubt: 5));
            Assert.True(ForkLies.Bluff(w, liar, mark, doubt: -5));
            Assert.True(ForkLies.Lied(w, liar));
            Assert.False(ForkLies.Hunch(w, mark, liar));                  // 10 + 0 is short of 20
            ForkLies.Dice = () => 20;
            Assert.True(ForkLies.Hunch(w, mark, liar));
            Assert.False(ForkLies.Hunch(w, liar, mark));                   // it told no lie
            Assert.True(ForkLies.Detect(w, 5, liar));
            liar.Locals.Ints[ForkLies.GlibName] = 10;
            ForkLies.Dice = () => 15;
            Assert.False(ForkLies.Detect(w, 9, liar));                     // 15 + 9 against 25
            Assert.True(ForkLies.Detect(w, 10, liar));
            liar.Locals.Floats[ForkLies.Local] = (float)w.Time - 7;
            Assert.False(ForkLies.Lied(w, liar));                          // a round has gone by
        }
        finally { ForkLies.Dice = dice; }
    }

    [DataFact]
    public void ANewRaceDoesNotChooseASecretLanguage()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Languages(f);
        var c = new Creature { Race = 20 };
        c.Abilities[NwRules.AbilityInt] = 16;
        var pick = ForkLanguages.ForNew(w, c, NwRules.ClassFighter)!;
        Assert.Contains(Orc, pick.Choices);
        Assert.DoesNotContain(Druidic, pick.Choices);
    }
}
