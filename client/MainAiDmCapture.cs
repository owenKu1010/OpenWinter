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
        // The entry notice and the guide's scripted conversation cover the chat; put both away.
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        Find(GetTree().Root, n => n is UI.Hud)?.GetNodeOrNull("HandbookNotice")?.QueueFree();
        _session.Send(new DialogReplyMessage { Choice = -1 }.Write());
        // A companion, to see the DM give them a persona and a voice.
        {
            var w = _server.World;
            var me = (OpenWinter.Game.Objects.Creature)w.Get(_session.ControlledId)!;
            var friend = new[] { "nw_hen_dae", "nw_hen_tom", "nw_hen_bod", "nw_hen_bod_05", "x0_hen_dee", "nw_fighter01" }.Select(b => w.Creatures.FromBlueprint(b)).FirstOrDefault(x => x != null);
            if (friend == null) GD.Print("[aidm] companion: no blueprint found");
            else
            {
                w.AddToArea(friend, me.Area!, me.Position + new System.Numerics.Vector3(1.5f, 1.5f, 0), 0);
                OpenWinter.Game.Society.AssociateService.Add(w, me, friend, OpenWinter.Game.Society.AssociateService.Henchman);
                GD.Print($"[aidm] companion: {friend.DisplayName(w.Resources.Talk)}");
            }
        }
        await Settle("entered");
        _session.Send(new DialogReplyMessage { Choice = -1 }.Write());
        await Wait(0.5);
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
        _session.Send(new ChatSendMessage { Channel = ChatChannel.Talk, Text = "同伴，你觉得我们该先去哪儿？" }.Write());
        await Wait(1.0);
        await Settle("asked the companion");
        await Shot(dir, "05_companion");
        var c = _server.World.System<AiDmSystem>().Campaign;
        GD.Print($"[aidm] agreement: {string.Join(" | ", c.Pact.Lines())}");
        GD.Print($"[aidm] notes: {c.Facts.Count} facts, {c.People.Count} people, {c.Threads.Count} threads, {c.Clocks.Count} clocks, {c.Companions.Count} companions");
        foreach (string f in c.Facts) GD.Print("[aidm] fact: " + f);
        foreach (var who in c.People) GD.Print($"[aidm] person: {who.Name}: {who.Notes}");
        // Save and load for real: the DM must come back by itself, with its notes, and no key may be in the save.
        const string dummy = "sk-capture-DUMMY-NOT-A-REAL-KEY";
        {
            var sys = _server.World.System<AiDmSystem>();
            c.Fact("Capture: the old mill burned down last winter.");
            c.Summary("（测试摘要）你来到新手教学区，向带路人打听了消息。");
            var with = AiDmSettings.FromJson(System.Text.Json.JsonDocument.Parse("{\"enabled\":true,\"provider\":\"local\",\"endpoint\":\"http://localhost:11434/v1\",\"model\":\"qwen2.5:14b\",\"levels\":[1,2],\"apiKey\":\"" + dummy + "\"}").RootElement);
            sys.Configure(with, null, null);
        }
        _session.Send(new DialogReplyMessage { Choice = -1 }.Write());   // no saving in a conversation
        await Wait(0.5);
        var before = _server.World;
        _session.Request("quicksave");
        await Wait(4.0);
        string saves = OpenWinter.Game.SaveGames.SaveGameService.SavesDir(before);
        int files = 0, leaks = 0;
        if (System.IO.Directory.Exists(saves))
            foreach (string f in System.IO.Directory.EnumerateFiles(saves, "*", System.IO.SearchOption.AllDirectories))
            {
                files++;
                byte[] bytes = System.IO.File.ReadAllBytes(f);
                if (System.Text.Encoding.UTF8.GetString(bytes).Contains("DUMMY-NOT-A-REAL-KEY") || System.Text.Encoding.Unicode.GetString(bytes).Contains("DUMMY-NOT-A-REAL-KEY")) { leaks++; GD.Print("[aidm] KEY FOUND IN " + f); }
            }
        // The snapshot inside the save is compressed, so the files alone prove little: look at the snapshot as it is written too.
        string snapshot = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(before, out _).ToJsonString();
        GD.Print($"[aidm] save: {files} files under {saves}, key found in {leaks}; snapshot {snapshot.Length} chars, key in it {snapshot.Contains("DUMMY-NOT-A-REAL-KEY")}, campaign in it {snapshot.Contains("the old mill burned down")}");
        _session.Request("quickload");
        for (int i = 0; i < 40 && _server.World == before; i++) await Wait(0.5);
        await Wait(4.0);
        var after = _server.World.System<AiDmSystem>();
        GD.Print($"[aidm] load: new world {_server.World != before}, DM on {after.Director != null}, facts {after.Campaign.Facts.Count}, summaries {after.Campaign.Summaries.Count}, agreement kept {after.Campaign.Pact.Done}, companions {after.Campaign.Companions.Count}");
        await Shot(dir, "06_loaded");
        if (after.Director is { } again)
        {
            _session.Send(new ChatSendMessage { Channel = ChatChannel.Dm, Text = "那座磨坊现在怎么样了？" }.Write());
            await Wait(1.0);
            for (int i = 0; i < 150 && again.Busy; i++) await Wait(1.0);
            await Wait(1.5);
            GD.Print($"[aidm] asked after load: calls {again.Budget.CallsSession}, problem '{again.LastProblem}'");
            await Shot(dir, "07_after_load");
        }
        GetTree().Quit();
    }
}
