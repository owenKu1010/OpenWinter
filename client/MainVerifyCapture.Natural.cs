using System.Text.Json.Nodes;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-natural: the natural items window (the user, 12-06). Prints the hidden slots (14–17) the real server sends; if it
    /// sends no bite, a pack item is shown in slot 16 (a stand-in) so the window has a weapon to show. Opens it from the button.
    /// </summary>
    async Task VerifyNatural(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Nui != null) Nui.Visible = false;
        if (Spellbook != null) Spellbook.Visible = false;
        string? real = null;
        void Grab(OpenWinter.Net.NotifyMessage m) { if (m.Kind == "inventory-open" && real == null) real = m.Json; }
        _session.NotifyReceived += Grab;
        _input.ToggleInventory?.Invoke();
        await Wait(1.5);
        _session.NotifyReceived -= Grab;
        if (real == null) { GD.Print("[verify] natural: no inventory-open"); return; }
        var doc = JsonNode.Parse(real)!.AsObject();
        var equipped = doc["equipped"]!.AsArray();
        GD.Print($"[verify] natural: server hidden slots {string.Join(", ", equipped.Where(e => e!["slot"]!.GetValue<int>() is >= 14 and <= 17).Select(e => $"{e!["slot"]}={e["name"]}"))}");
        if (!equipped.Any(e => e!["slot"]!.GetValue<int>() == 16) && doc["items"]!.AsArray().FirstOrDefault() is { } stand)
        {
            var copy = stand.DeepClone().AsObject();
            copy["slot"] = 16;
            copy["id"] = 0x7EF0BB01u;
            equipped.Add(copy);
            Inventory.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "inventory-open", Json = doc.ToJsonString() });
            await Wait(0.6);
        }
        var button = All(Inventory).OfType<Control>().FirstOrDefault(c => c.Name == "NaturalItemsButton");
        GD.Print($"[verify] natural: button visible {button?.IsVisibleInTree()}");
        await Shot(dir, "112_natural_button");
        Inventory.OpenNatural();
        await Wait(0.8);
        var cards = All(GetTree().Root).OfType<Control>().Where(c => c.Name.ToString().StartsWith("Natural1") && c.IsVisibleInTree()).Select(c => c.Name.ToString()).ToList();
        GD.Print($"[verify] natural: window cards {string.Join(" ", cards)}");
        await Shot(dir, "113_natural_window");
    }
}
