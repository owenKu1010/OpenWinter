using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-prompt: request 462's two windows, handed the notifications as docs/FORK_API.md (75) gives them, and the
    /// answers printed (this branch's server does not have them yet): a line of text typed and confirmed, then a creature picked.
    /// </summary>
    async Task VerifyPrompt(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<PromptWindow>().FirstOrDefault() is not { } window) { GD.Print("[verify] prompt: no window"); return; }
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        window.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "prompt-text", Subject = _session.ControlledId, Json = "{\"id\":7,\"prompt\":\"你要向神祇许下什么愿望？\",\"max\":40}" });
        await Wait(0.8);
        if (All(window).OfType<LineEdit>().FirstOrDefault(l => l.Name.ToString() == "PromptEdit") is { } edit) { edit.Text = "让我的剑永不折断"; edit.EmitSignal(LineEdit.SignalName.TextChanged, edit.Text); }
        await Wait(0.4);
        await Shot(dir, "85_prompt_text");
        All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "PromptOk")?.EmitSignal(BaseButton.SignalName.Pressed);
        GD.Print($"[verify] prompt: text window closed {!window.Visible}");
        await Wait(0.5);
        string list = string.Join(",", new[] { ("nw_bearbrwn", "棕熊", 5, 12), ("nw_wolf", "狼", 2, 181), ("nw_dog", "狗", 1, 176), ("", "6721", 8, 24) }
            .Select((e, i) => $"{{\"index\":{i},\"resref\":\"{e.Item1}\",\"name\":\"{e.Item2}\",\"hd\":{e.Item3},\"appearance\":{e.Item4}}}"));
        window.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "pick-creature", Subject = _session.ControlledId, Json = $"{{\"id\":8,\"maxHd\":8,\"list\":[{list}]}}" });
        await Wait(1);
        All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "Pick1")?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.5);
        GD.Print($"[verify] prompt: pick rows {All(window).OfType<Button>().Count(b => b.Name.ToString().StartsWith("Pick"))}, ok enabled {All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "PromptOk")?.Disabled == false}");
        await Shot(dir, "86_prompt_pick");
        All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "PromptCancel")?.EmitSignal(BaseButton.SignalName.Pressed);
        GD.Print($"[verify] prompt: pick window closed {!window.Visible}");
        await Wait(0.5);
        // request 397 (J6, ApiLevel 103): a rod asks which power to use
        window.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "prompt-choice", Subject = _session.ControlledId,
            Json = "{\"id\":9,\"prompt\":\"雷电权杖：要用哪一项能力？\",\"options\":[{\"index\":0,\"text\":\"雷击（2d6 电击）\"},{\"index\":1,\"text\":\"霹雳（4d6 音波，震慑）\"},{\"index\":2,\"text\":\"闪电风暴\"}]}" });
        await Wait(0.8);
        GD.Print($"[verify] prompt: choice rows {All(window).OfType<Button>().Count(b => b.Name.ToString().StartsWith("Choice"))}");
        await Shot(dir, "87_prompt_choice");
        All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "Choice1")?.EmitSignal(BaseButton.SignalName.Pressed);
        GD.Print($"[verify] prompt: choice window closed {!window.Visible}");
        // request 397 (FORK_API 101, 103): a detecting rod's findings, enemies then metal
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } over)
        {
            UI.RodDetectNotice.Show(over, new OpenWinter.Net.NotifyMessage { Kind = "rod-detect", Json = "{\"count\":3,\"nearest\":6.2,\"list\":[{\"id\":900001,\"bearing\":40,\"distance\":6.2},{\"id\":900002,\"bearing\":185,\"distance\":11.5},{\"id\":900003,\"bearing\":290,\"distance\":17}]}" }, _session);
            await Wait(0.5);
            await Shot(dir, "88_rod_enemies");
            UI.RodDetectNotice.Show(over, new OpenWinter.Net.NotifyMessage { Kind = "rod-detect", Json = "{\"kind\":\"metal\",\"count\":2,\"nearest\":3.1,\"list\":[{\"id\":900004,\"bearing\":0,\"distance\":3.1,\"mass\":12.5,\"mineral\":false},{\"id\":900005,\"bearing\":95,\"distance\":8.4,\"mass\":40,\"mineral\":true}]}" }, _session);
            await Wait(0.5);
            await Shot(dir, "89_rod_metal");
            GD.Print($"[verify] prompt: rod card {over.GetNodeOrNull("RodDetectNotice") != null}");
        }
    }
}
