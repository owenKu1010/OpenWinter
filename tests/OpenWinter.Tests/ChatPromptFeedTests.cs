using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 595: the client is told when PRC waits for something typed in the chat.</summary>
public class ChatPromptFeedTests
{
    sealed class Notes : IWorldOutput
    {
        public readonly List<(string Kind, string Json)> Sent = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Sent.Add((kind, System.Text.Json.JsonSerializer.Serialize(data)));
    }

    [DataFact]
    public void AChatHookIsToldOnceWhenItTurnsOnAndWhenItTurnsOffAndTheClientCanDropIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Speaker").Item1.Creature!;
        var w = f.Server.World;
        var log = new Notes();
        w.Output = log;
        var feed = w.System<ChatPromptFeed>();
        feed.Step(1f);
        Assert.DoesNotContain(log.Sent, n => n.Kind == ChatPromptFeed.Notice);            // nothing waiting, nothing said

        pc.Locals.Ints[ChatPromptFeed.Hook] = 1;
        pc.Locals.Strings[ChatPromptFeed.ScriptLocal] = "spinc_dimdoor";
        feed.Step(1f);
        Assert.Single(log.Sent, n => n.Kind == ChatPromptFeed.Notice && n.Json.Contains("\"script\":\"spinc_dimdoor\"") && n.Json.Contains("\"done\":false"));
        feed.Step(1f);
        Assert.Single(log.Sent, n => n.Kind == ChatPromptFeed.Notice);                    // the same hook again: no repeat

        Assert.True(ClientRequests.Handle(w, pc, "chat-prompt-cancel", "{}"));
        Assert.Equal(0, pc.Locals.Ints[ChatPromptFeed.Hook]);
        feed.Step(1f);
        Assert.Contains(log.Sent, n => n.Kind == ChatPromptFeed.Notice && n.Json == "{\"done\":true}");

        pc.Locals.Ints[ChatPromptFeed.Hook] = 1;                                          // a later hook starts again
        pc.Locals.Strings[ChatPromptFeed.ScriptLocal] = "prc_telep_mrkloc";
        feed.Step(1f);
        Assert.Contains(log.Sent, n => n.Json.Contains("prc_telep_mrkloc"));
    }
}
