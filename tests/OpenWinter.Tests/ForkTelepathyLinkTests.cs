using System.Numerics;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 258: what one end of a telepathic link says reaches the other end's player however far away it is.</summary>
public class ForkTelepathyLinkTests
{
    static List<ChatMessage> Chat(LoopbackConnection client) => ModuleTransitionTests.Fixture.Drain(client)
        .Where(d => (MessageType)d[0] == MessageType.Chat).Select(d => ChatMessage.Read(new MessageReader(d))).ToList();

    [DataFact]
    public void TheFarEndHearsWhatTheNearEndSays()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (sa, ca) = f.Join("Speaker");
        var (sb, cb) = f.Join("Listener");
        var w = f.Server.World;
        var (a, b) = (sa.Creature!, sb.Creature!);
        var rule = w.System<ForkTelepathyLink>();
        a.Position = new Vector3(1, 1, 0);
        b.Position = new Vector3(19, 19, 0);                    // out of earshot (talk carries 20 m)
        void Say(string text) { ca.Send(new ChatSendMessage { Channel = ChatChannel.Talk, Text = text }.Write()); f.Server.Tick(.01f); }
        f.Server.Tick(.01f); Chat(ca); Chat(cb);

        Say("unheard");
        Assert.Empty(Chat(cb));

        Assert.True(rule.Link(a, b, 12));
        Assert.Equal(b, ForkTelepathyLink.Partner(w, a));
        Assert.Equal(a, ForkTelepathyLink.Partner(w, b));
        Say("far away");
        var heard = Assert.Single(Chat(cb));
        Assert.Equal(("far away", true), (heard.Text, heard.SpeakerName.StartsWith(ForkTelepathyLink.Mark)));

        b.Position = new Vector3(3, 1, 0);                      // in earshot: heard once, aloud
        Say("near");
        heard = Assert.Single(Chat(cb));
        Assert.False(heard.SpeakerName.StartsWith(ForkTelepathyLink.Mark));

        b.Position = new Vector3(19, 19, 0);
        for (int i = 0; i < 26; i++) f.Server.Tick(.5f);       // the link runs out
        Assert.Null(ForkTelepathyLink.Partner(w, a));
        Assert.False(a.Locals.Objects.ContainsKey(ForkTelepathyLink.Local));
        Chat(cb);
        Say("gone");
        Assert.Empty(Chat(cb));
    }
}
