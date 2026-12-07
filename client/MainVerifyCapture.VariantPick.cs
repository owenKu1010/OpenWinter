using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-variant-pick: the variant choices (requests 463, 453; J4, ApiLevel 81). This branch's server does not have
    /// variant-pick-list yet, so the character sheet is handed two variant-picks answers as docs/FORK_API.md gives them:
    /// a sorcerer's domain still to choose and a dragon-blooded sorcerer's spell already chosen and changeable.
    /// </summary>
    async Task VerifyVariantPick(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        if (All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault() is { } hud) HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        if (!Character.Visible) Character.Toggle();
        await Wait(1.5);
        void Feed(string json) => UI.VariantPickWindow.Take(new OpenWinter.Net.NotifyMessage { Kind = "variant-picks", Subject = _session.ControlledId, Json = json });
        Feed("""{"class":9,"picks":[{"label":"SOR_DOMAINPOWER","name":"域能力","kind":"DOMAIN","uses":0,"chosen":-1,"canPick":true,"options":[{"id":0,"name":"气域"},{"id":2,"name":"毁灭域"},{"id":4,"name":"火域"},{"id":8,"name":"魔法域"},{"id":12,"name":"力量域"}]}]}""");
        Feed("""{"class":10,"picks":[{"label":"SOR_DRAGONBLOOD4","name":"龙血术士 4 级","kind":"SPELL","uses":3,"chosen":27,"canPick":true,"options":[{"id":27,"name":"魔法飞弹"},{"id":107,"name":"护盾术"},{"id":88,"name":"睡眠术"}]}]}""");
        await Wait(0.6);
        var button = All(Character).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "VariantChoices");
        GD.Print($"[verify] variant-pick: sheet button {(button == null ? "missing" : button.Visible ? "shown" : "hidden")}, lit {button?.Modulate != Colors.White}");
        await Shot(dir, "90_variant_sheet");
        button?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.0);
        var window = UI.VariantPickWindow.Instance;
        if (window == null) { GD.Print("[verify] variant-pick: no window"); return; }
        GD.Print($"[verify] variant-pick: cards {All(window).OfType<PanelContainer>().Count(p => p.Name.ToString().StartsWith("VariantPick_"))}, choose enabled {All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "VariantSet_9_SOR_DOMAINPOWER")?.Disabled == false}");
        await Shot(dir, "91_variant_window");
        if (All(window).OfType<OptionButton>().FirstOrDefault(o => o.Name.ToString() == "VariantOption_9_SOR_DOMAINPOWER") is { } o)
        {
            o.Select(2);
            o.EmitSignal(OptionButton.SignalName.ItemSelected, 2);
        }
        await Wait(0.4);
        GD.Print($"[verify] variant-pick: after picking, choose enabled {All(window).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "VariantSet_9_SOR_DOMAINPOWER")?.Disabled == false}");
        await Shot(dir, "92_variant_picked");
        // The server's answer to variant-pick: the domain chosen, nothing left to choose.
        Feed("""{"class":9,"picks":[{"label":"SOR_DOMAINPOWER","name":"域能力","kind":"DOMAIN","uses":0,"chosen":4,"canPick":false,"options":[]}]}""");
        await Wait(0.6);
        GD.Print($"[verify] variant-pick: after the answer, sheet lit {button?.Modulate != Colors.White}");
        await Shot(dir, "93_variant_done");
        window.Visible = false;
    }
}
