using Godot;
using OpenWinter.Game.AiDm;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --capture-aidm dir: on a local game whose config/local.json turns the AI Dungeon Master on, waits for the scene
    /// description of the starting area, asks a question on the DM channel, says a line aloud, and shoots the screen
    /// after each so the chat can be looked at. Quits with 1 when the DM is not on.
    /// </summary>
    async Task CaptureAiDm(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        if (_server?.World.System<AiDmSystem>().Director is not { } director) { GD.Print("[aidm] not on: add an enabled \"aiDm\" object to config/local.json"); GetTree().Quit(1); return; }
        // A local model may be loading on its first call.
        async Task Settle(string step)
        {
            for (int i = 0; i < 150 && director.Busy; i++) await Wait(1.0);
            await Wait(1.5);
            GD.Print($"[aidm] {step}: calls {director.Budget.CallsSession}, tokens {director.Budget.TokensSession}, problem '{director.LastProblem}'");
        }
        await Settle("entered");
        await Shot(dir, "01_entered");
        // Session zero: the first line on the DM channel answers the opening questions.
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Dm, Text = "我喜欢探索和剧情，战斗少一点；基调轻松些；难度普通。我的角色是从北地来的学徒，想找失踪的老师。不要出现蜘蛛。" }.Write());
        await Wait(1.0);
        await Settle("answered session zero");
        await Shot(dir, "00_session_zero");
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Dm, Text = "这里是什么地方？我接下来该做什么？" }.Write());
        await Wait(1.0);
        await Settle("asked the DM");
        await Shot(dir, "02_asked_dm");
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Talk, Text = "有人在吗？我想打听点消息。" }.Write());
        await Wait(1.0);
        await Settle("spoke aloud");
        await Shot(dir, "03_spoke");
        // Something uncertain, to see whether the DM asks for a check and then tells what follows.
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Dm, Text = "我想悄悄绕到那个训练假人后面，不让任何人发现。" }.Write());
        await Wait(1.0);
        await Settle("tried something uncertain");
        await Wait(1.0);
        await Settle("after the check");
        await Shot(dir, "04_check");
        var c = _server.World.System<AiDmSystem>().Campaign;
        GD.Print($"[aidm] agreement: {string.Join(" | ", c.Pact.Lines())}");
        GD.Print($"[aidm] notes: {c.Facts.Count} facts, {c.People.Count} people, {c.Threads.Count} threads, {c.Clocks.Count} clocks, {c.Companions.Count} companions");
        foreach (string f in c.Facts) GD.Print("[aidm] fact: " + f);
        foreach (var who in c.People) GD.Print($"[aidm] person: {who.Name}: {who.Notes}");
        GetTree().Quit();
    }
}
