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
        // The panel on a real session: what the model did, what it recorded, how much it used.
        if (Find(GetTree().Root, n => n is UI.Hud) is UI.Hud hud)
        {
            hud.OpenAiDm?.Invoke();
            await Wait(3.0);
            await Shot(dir, "08_panel");
        }
        var caps = _server.World.AiCapabilities;
        GD.Print("[aidm] history: " + string.Join(", ", caps.History.Select(h => h.Tool)));
        GetTree().Quit();
    }

    /// <summary>
    /// --capture-aidm-panel dir: the DM's panel with something in every part of it, without waiting for a model: the
    /// agreement, a recap, a few actions and a request for consent are put in by hand. Shots: the panel, the panel at
    /// its smallest, after agreeing and taking an action back, paused, and with nothing to show.
    /// </summary>
    async Task CaptureAiDmPanel(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        var sys = _server?.World.System<AiDmSystem>();
        if (sys?.Director == null || sys.Executor is not { } exec) { GD.Print("[aidm] not on: add an enabled \"aiDm\" object to config/local.json"); GetTree().Quit(1); return; }
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        var hud = (UI.Hud)Find(GetTree().Root, n => n is UI.Hud)!;
        UI.Kit.UiLanguage.Install("cn");   // the panel in the players' language, whatever this machine's config says
        sys.Paused = true;   // keep the model out of the picture while the parts are laid out
        // The guide's scripted conversation and the module's own windows open a moment after entering; put them away.
        for (int i = 0; i < 4; i++)
        {
            await Wait(1.0);
            _session.Send(new DialogReplyMessage { Choice = -1 }.Write());
            HidePopups(hud);
        }
        await Wait(1.0);
        hud.OpenAiDm?.Invoke();
        await Wait(1.5);
        await Shot(dir, "p4_paused_empty");
        sys.Paused = false;
        var w = _server!.World;
        var me = (OpenWinter.Game.Objects.Creature)w.Get(_session.ControlledId)!;
        var pact = sys.Campaign.Pact;
        (pact.Asked, pact.Done, pact.Style, pact.Tone, pact.Background) = (true, true, "探索和剧情为主，战斗少一点", "轻松", "从北地来的学徒，想找失踪的老师");
        pact.Avoid.Add("蜘蛛");
        sys.Campaign.Summary("你来到学院，向导师打听失踪老师的下落。守门人提到，三天前有人看见一位灰袍法师往北边的旧塔去了。");
        var t = new AiDmTrigger(true, me.Id, "capture");
        AiDmToolCall Call(string name, object args) => new(name, System.Text.Json.JsonSerializer.SerializeToElement(args));
        string Id(OpenWinter.Game.Objects.GameObject o) => "#" + o.Id.ToString("x");
        GD.Print("[aidm] narrate: " + exec.Execute(t, Call("narrate", new { text = "晨雾还没散，学院的钟敲了七下。" })));
        var npc = me.Area!.ObjectsOf<OpenWinter.Game.Objects.Creature>().FirstOrDefault(c => c != me && !c.IsDead);
        if (npc != null) GD.Print("[aidm] follow: " + exec.Execute(t, Call("npc_follow", new { npc = Id(npc), whom = Id(me) })));
        GD.Print("[aidm] remember: " + exec.Execute(t, Call("remember", new { kind = "fact", text = "The grey-robed mage went north three days ago." })));
        GD.Print("[aidm] xp: " + exec.Execute(t, Call("give_xp", new { amount = 50, reason = "打听到了线索", tell_player = "x" })));
        GD.Print("[aidm] consent: " + exec.AskConsent!(t, Call("narrate", new { text = "守门人收下了你的佩剑，递给你一张当票。" }), "守门人愿意带路，但要你把佩剑押在他那里。要这样做吗？"));
        await Wait(3.0);
        await Shot(dir, "p1_panel");
        // The banner by itself: plain narration, then a whisper, then a scene title from a script.
        UI.AiDmWindow.Instance!.Visible = false;
        var banner = (UI.NarrationBanner)Find(hud, n => n is UI.NarrationBanner)!;
        // The module's own windows (NUI) are not the HUD's children; they would lie over the banner in the picture.
        static IEnumerable<Node> Every(Node n) => n.GetChildren().SelectMany(c => Every(c).Prepend(c));
        void HideNui() { foreach (var view in Every(GetTree().Root).Where(n => n.GetType().Name == "NuiWindowView").OfType<Control>()) view.Visible = false; }
        GD.Print($"[aidm] banner shows: '{banner.Showing}'");
        HideNui();
        await Wait(0.3);
        await Shot(dir, "b1_narration");
        async Task Passage(string shot, Action send)
        {
            for (int i = 0; i < 40 && banner.Showing.Length > 0; i++) await Wait(0.5);
            send();
            HideNui();
            await Wait(1.2);
            GD.Print($"[aidm] banner shows: '{banner.Showing}'");
            await Shot(dir, shot);
        }
        await Passage("b2_long", () => exec.Execute(t, Call("narrate", new { text = "你推开旧塔的门，潮湿的冷气扑面而来。石阶盘旋向上，墙上的火把早已熄灭，只有高处一扇破窗漏下几缕灰白的光。台阶上积着厚厚的灰，却有一行新鲜的脚印，一直通向二楼那扇半掩的木门。门后隐约传来翻动书页的声音。" })));
        await Passage("b3_whisper", () => exec.Execute(t, Call("whisper_player", new { player = Id(me), text = "你注意到脚印的主人左脚有些跛。" })));
        await Passage("b4_title", () => OpenWinter.Game.WorldNarration.Narrate(w, "第一章 · 北边的旧塔", OpenWinter.Game.NarrateScope.Of(me), OpenWinter.Game.WorldNarration.SceneTitle));
        for (int i = 0; i < 40 && banner.Showing.Length > 0; i++) await Wait(0.5);
        UI.AiDmWindow.Instance.Visible = true;
        var panel = UI.AiDmWindow.Instance!;
        var size = panel.Size;
        var least = panel.CustomMinimumSize;
        panel.CustomMinimumSize = panel.MinSize;
        panel.Size = panel.MinSize;
        await Wait(3.0);
        await Shot(dir, "p2_smallest");
        panel.CustomMinimumSize = least;
        panel.Size = size;
        _session.Request("aidm-panel", new { action = "yes" });
        await Wait(1.0);
        if (w.AiCapabilities.History.FirstOrDefault(h => h.CanUndo && !h.Undone) is { } last) _session.Request("aidm-panel", new { action = "undo", id = last.Id });
        await Wait(1.0);
        sys.Paused = true;
        await Wait(3.0);
        await Shot(dir, "p3_answered_undone_paused");
        // The Options page takes effect in the running game: switch the DM over to another model, then to one that cannot start.
        // Only while the settings are locked (every capture is): then Commit applies and never writes the player's settings file.
        if (!Settings.Locked) GD.Print("[aidm] options: skipped, the settings file is not locked");
        else
        {
            var next = Settings.Current.Clone();
            (next.AiDm.Enabled, next.AiDm.Provider, next.AiDm.Model, next.AiDm.Endpoint) = (true, OpenWinter.Client.Preferences.AiDmOptions.Other, "options-model", "http://localhost:11434/v1");
            Settings.Commit(next);
            await Wait(2.5);
            var now = _server!.World.System<AiDmSystem>();
            GD.Print($"[aidm] options live: on {now.Director != null}, paused {now.Paused}");
            next = Settings.Current.Clone();
            (next.AiDm.ApiKey, next.AiDm.Endpoint) = ("", "not a url");
            Settings.Commit(next);
            await Wait(2.5);
            GD.Print($"[aidm] options bad endpoint: on {now.Director != null}");
            await Wait(2.5);
            await Shot(dir, "p5_could_not_start");
            next = Settings.Current.Clone();
            next.AiDm.Enabled = false;
            Settings.Commit(next);
            await Wait(2.5);
            GD.Print($"[aidm] options off (back to the file's): on {now.Director != null}");
        }
        GD.Print("[aidm] panel capture done");
        GetTree().Quit();
    }
}
