using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-natpick: the handbook's natural weapon page (stage 30) with a race that has one (--verify-race 94). Enters it,
    /// presses the foot's 返回, and prints every reply the client sends and whether option 8 is still on the first page.
    /// </summary>
    async Task VerifyNatPick(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is not { } hud) return;
        HidePopups(hud);
        if (Nui != null) Nui.Visible = false;
        if (Spellbook != null) Spellbook.Visible = false;
        hud.GetNodeOrNull("HandbookNotice")?.QueueFree();
        _session.Request("prc-options");
        await Wait(2.5);
        if (All(GetTree().Root).OfType<UI.DialogPanel>().FirstOrDefault() is not { } panel) return;
        var reply = panel.Reply;
        panel.Reply = i => { GD.Print($"[verify] natpick: reply sent {i}"); reply?.Invoke(i); };
        GD.Print($"[verify] natpick: first page stage {panel.RiteStep.Stage} values {string.Join(",", panel.RiteStep.Values)}");
        if (_args.ContainsKey("verify-natpick-bare"))
        {
            // first choose 徒手 (value -1), as the user's character had, then come back to the page
            if (!panel.ChooseValue(8)) { GD.Print("[verify] natpick: no option 8"); return; }
            await Wait(2.0);
            panel.ChooseValue(-1);
            await Wait(2.0);
            GD.Print($"[verify] natpick: after 徒手 stage {panel.RiteStep.Stage} values {string.Join(",", panel.RiteStep.Values)}");
            await Shot(dir, "115a_natpick_after_bare");
        }
        if (_args.ContainsKey("verify-natpick-fast"))
        {
            // the user's video: the click that opens the page lands again on the card now under the pointer (徒手).
            // A press the moment the page comes up must be ignored; one 0.6 s later must go through.
            if (!panel.ChooseValue(8)) { GD.Print("[verify] natpick: no option 8"); return; }
            for (int t = 0; t < 100 && panel.RiteStep.Stage != 30; t++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var bare = All(panel).OfType<Button>().FirstOrDefault(b => b.Name == "RiteOption-1" && b.IsVisibleInTree());
            GD.Print($"[verify] natpick: fast press on 徒手 card {bare != null} (expect no reply)");
            bare?.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(0.6);
            GD.Print("[verify] natpick: settled press on 徒手 card (expect reply 10000)");
            if (bare != null && IsInstanceValid(bare)) bare.EmitSignal(BaseButton.SignalName.Pressed);
            await Wait(2.0);
            GD.Print($"[verify] natpick: after settled press stage {panel.RiteStep.Stage} values {string.Join(",", panel.RiteStep.Values)}");
        }
        if (!panel.ChooseValue(8)) { GD.Print("[verify] natpick: no option 8"); return; }
        await Wait(2.0);
        GD.Print($"[verify] natpick: page stage {panel.RiteStep.Stage} values {string.Join(",", panel.RiteStep.Values)}");
        await Shot(dir, "115_natpick_page");
        var back = All(panel).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text.Trim() == "返回");
        GD.Print($"[verify] natpick: back button {back != null}");
        back?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(2.0);
        GD.Print($"[verify] natpick: after back stage {panel.RiteStep.Stage} values {string.Join(",", panel.RiteStep.Values)}");
        await Shot(dir, "116_natpick_back");
    }
}
