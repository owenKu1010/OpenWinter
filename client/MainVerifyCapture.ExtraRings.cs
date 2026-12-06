using System.Text.Json.Nodes;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-extra-rings: the Extra Rings feat's two ring slots (request 474 ②, ApiLevel 124). The real inventory-open is taken
    /// and given again with extraRings true and the pack's first ring moved to slot 18, so either interface (--ui classic too)
    /// shows the two boxes and one ring in them; then extraRings false with nothing in 18/19 hides them again.
    /// </summary>
    async Task VerifyExtraRings(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        string? real = null;
        void Grab(OpenWinter.Net.NotifyMessage m) { if (m.Kind == "inventory-open" && real == null) real = m.Json; }
        _session.NotifyReceived += Grab;
        _input.ToggleInventory?.Invoke();
        await Wait(1.5);
        _session.NotifyReceived -= Grab;
        if (real == null) { GD.Print("[verify] extra-rings: no inventory-open"); return; }
        var doc = JsonNode.Parse(real)!.AsObject();
        GD.Print($"[verify] extra-rings: server sends extraRings {(doc.ContainsKey("extraRings") ? doc["extraRings"]!.ToJsonString() : "(none)")}");
        var items = doc["items"]!.AsArray();
        var ring = items.FirstOrDefault(i => i!["baseItem"]?.GetValue<int>() == 52);
        doc["extraRings"] = true;
        if (ring != null)
        {
            items.Remove(ring);
            ring["slot"] = 18;
            doc["equipped"]!.AsArray().Add(ring);
        }
        GD.Print($"[verify] extra-rings: ring moved {ring != null}");
        Inventory.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "inventory-open", Json = doc.ToJsonString() });
        await Wait(0.8);
        var shown = All(GetTree().Root).OfType<Control>().Where(c => c.Name.ToString() is "Slot18" or "Slot19" || c is UI.Kit.ItemSlot s && s.EquipSlot is 18 or 19).ToList();
        GD.Print($"[verify] extra-rings: slots {shown.Count}, visible {shown.Count(c => c.IsVisibleInTree())}, rects {string.Join(" ", shown.Select(c => c.GetGlobalRect()))}");
        await Shot(dir, "110_extra_rings");
        if (ring != null) { doc["equipped"]!.AsArray().Remove(ring); ring.AsObject().Remove("slot"); items.Add(ring); }
        doc["extraRings"] = false;
        Inventory.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "inventory-open", Json = doc.ToJsonString() });
        await Wait(0.6);
        GD.Print($"[verify] extra-rings: without the feat visible {shown.Count(c => c.IsVisibleInTree())}");
        await Shot(dir, "111_extra_rings_off");
    }
}
