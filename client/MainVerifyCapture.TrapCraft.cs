using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-trapcraft: the trap crafting window (request 500). Opens it, then feeds a trap-craft notice in J's format (made up
    /// here until J3's server has it): one trap that can be made, one missing its materials, one without the skill.
    /// </summary>
    async Task VerifyTrapCraft(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is not { } hud) return;
        HidePopups(hud);
        if (Nui != null) Nui.Visible = false;
        if (Spellbook != null) Spellbook.Visible = false;
        // The handbook stays open underneath: a HUD window must come up above it (the user, 12-06 "彈窗應該要在最上面").
        _session.Request("prc-options");
        await Wait(2.5);
        var book = All(GetTree().Root).OfType<UI.DialogPanel>().FirstOrDefault(d => d.IsVisibleInTree());
        GD.Print($"[verify] trapcraft: handbook open {book != null}, dialog layer {(book?.GetParent() as CanvasLayer)?.Layer}");
        UI.TrapCraftWindow.Show(hud, _session);
        UI.TrapCraftWindow.Instance!.Take(new OpenWinter.Net.NotifyMessage { Kind = UI.TrapCraftWindow.Kind, Json = """
            {"skill":22,"skillName":"制作陷阱","ranks":4,"modifier":7,"usable":true,"traps":[
             {"id":"spike_minor","type":"spike","name":"次级尖刺陷阱工具","power":"minor","dc":15,"chance":65,"critFail":4,"kit":"nw_it_trap001","components":[{"resref":"x0_it_mmidmisc01","tag":"X","name":"铁钉","need":1,"have":2}],"can":true,"why":""},
             {"id":"fire_minor","type":"fire","name":"次级火焰陷阱工具","power":"minor","dc":17,"chance":55,"critFail":5,"kit":"nw_it_trap017","components":[{"resref":"x1_wmgrenade002","tag":"X","name":"炼金火","need":1,"have":0}],"can":false,"why":"components"},
             {"id":"acid_deadly","type":"acid","name":"致命强酸陷阱工具","power":"deadly","dc":30,"chance":0,"critFail":0,"kit":"nw_it_trap040","components":[{"resref":"x1_wmgrenade001","tag":"X","name":"强酸瓶","need":3,"have":1}],"can":false,"why":"no-skill"}],"result":null}
            """ });
        await Wait(1.0);
        var rows = All(UI.TrapCraftWindow.Instance!).OfType<Button>().Where(b => b.Name.ToString().StartsWith("TrapMake")).Select(b => $"{b.Name}:{(b.Disabled ? "灰" : "可")}").ToList();
        GD.Print($"[verify] trapcraft: {string.Join(" ", rows)}, reason 3 \"{UI.TrapCraftWindow.Reason(new UI.TrapCraftWindow.Trap("acid_deadly", "", "", 0, 0, 0, [], false, "no-skill"), "制作陷阱")}\"");
        await Shot(dir, "114_trapcraft");
    }
}
