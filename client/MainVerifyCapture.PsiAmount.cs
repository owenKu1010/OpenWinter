using System.Text.Json.Nodes;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-psi-amount: request 197's inputs in the spellbook. This branch's server sends no amount yet, so the book it
    /// sent is handed back with the first spell given amount {1..5, 3}, choice 0 (Strength raised) and split "0,2,1,0,0,0".
    /// </summary>
    async Task VerifyPsiAmount(string dir)
    {
        if (Spellbook == null) return;
        static IEnumerable<Node> Every(Node n) => n.GetChildren().SelectMany(c => Every(c).Prepend(c));
        if (Every(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (!Spellbook.Visible) Spellbook.Toggle();
        await Wait(1.5);
        if (Spellbook.LastBook is not { Length: > 0 } json || JsonNode.Parse(json) is not JsonObject root) { GD.Print("[verify] psi-amount: no book"); return; }
        JsonObject? first = null; int cls = -1;
        foreach (var c in root["classes"]!.AsArray())
        {
            foreach (var l in c!["levels"]!.AsArray())
                foreach (var s in l!["spells"]!.AsArray()) { first ??= s!.AsObject(); if (first == s) cls = (int)c["class"]!; }
            if (first != null) break;
        }
        if (first == null) { GD.Print("[verify] psi-amount: no spell"); return; }
        first["amount"] = new JsonObject { ["min"] = 1, ["max"] = 5, ["value"] = 3 };
        first["choice"] = 0;
        first["split"] = "0,2,1,0,0,0";
        Spellbook.Feed(new OpenWinter.Net.NotifyMessage { Kind = "spellbook", Subject = _session.ControlledId, Json = root.ToJsonString() });
        int spell = (int)first["spell"]!;
        Spellbook.SelectForTest(spell, cls);
        await Wait(1.5);
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        GD.Print($"[verify] psi-amount: spell {spell} class {cls}, amount box {All(Spellbook).OfType<SpinBox>().Any(s => s.Name.ToString() == "PsiAmount")}, burn boxes {All(Spellbook).OfType<SpinBox>().Count(s => s.Name.ToString().StartsWith("PsiBurn"))}, set enabled {All(Spellbook).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "PsiSplitSave")?.Disabled == false}");
        await Shot(dir, "88_psi_amount");
        if (All(Spellbook).OfType<SpinBox>().FirstOrDefault(s => s.Name.ToString() == "PsiBurn0") is { } str) str.Value = 1;   // the raised one: refused
        await Wait(0.4);
        GD.Print($"[verify] psi-amount: burning the raised one, set enabled {All(Spellbook).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "PsiSplitSave")?.Disabled == false}");
        await Shot(dir, "89_psi_amount_bad");
    }
}
