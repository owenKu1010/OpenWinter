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
        GetTree().Quit();
    }
}
