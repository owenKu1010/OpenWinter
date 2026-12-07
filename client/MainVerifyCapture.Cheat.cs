using Godot;
using OpenWinter.Client.UI;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-cheat: the cheat console (CCOH batch 4, request 459, FORK_API 73) against the real local server: opened from
    /// the HUD's menu entry, each page shot; the gold set, the creature scaled up, the log read and its last change undone.
    /// </summary>
    async Task VerifyCheat(string dir)
    {
        static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
        var hud = All(GetTree().Root).OfType<UI.Hud>().FirstOrDefault();
        if (hud == null) { GD.Print("[verify] cheat: no hud"); return; }
        HidePopups(hud);
        if (Spellbook != null) Spellbook.Visible = false;
        void Log(OpenWinter.Net.NotifyMessage m)
        {
            if (m.Kind is "cheat-result" or "cheat-stores" or "cheat-list" or "cheat-item" or "cheat-itemtype" or "cheat-nearby" or "cheat-planes" or "cheat-areamark" or "cheat-effect" or "cheat-nocost") GD.Print($"[verify] cheat: {m.Kind} {(m.Json.Length > 500 ? m.Json[..500] : m.Json)}");
        }
        _session.NotifyReceived += Log;
        hud.OpenCheat?.Invoke();
        await Wait(1.0);
        var w = CheatWindow.Instance;
        if (w == null) { GD.Print("[verify] cheat: no window"); _session.NotifyReceived -= Log; return; }
        T? Find<T>(string name) where T : Node => All(w).OfType<T>().FirstOrDefault(x => x.Name.ToString() == name);
        void Press(string name) => Find<BaseButton>(name)?.EmitSignal(BaseButton.SignalName.Pressed);
        // the class panel's first-time notice comes up late and covers the window
        All(GetTree().Root).FirstOrDefault(n => n.Name.ToString() == "ClassPanelNotice")?.QueueFree();
        await Wait(0.2);
        await Shot(dir, "98_cheat_character");

        if (Find<LineEdit>("CheatGold") is { } gold) { gold.Text = "12345"; Press("CheatGoldSet"); }
        await Wait(1.0);
        await Shot(dir, "99_cheat_gold_set");

        w.Tab((int)CheatWindow.Page.Items);
        await Wait(1.2);
        await Shot(dir, "100_cheat_items");

        w.Tab((int)CheatWindow.Page.Transform);
        await Wait(0.4);
        if (Find<SpinBox>("Transform_scale") is { } scale) scale.Value = 1.5;
        Press("TransformApply");
        await Wait(1.0);
        await Shot(dir, "101_cheat_transform");

        w.Tab((int)CheatWindow.Page.Stores);
        await Wait(1.2);
        await Shot(dir, "102_cheat_stores");

        w.Tab((int)CheatWindow.Page.Log);
        await Wait(1.2);
        await Shot(dir, "103_cheat_log");
        All(w).OfType<Button>().FirstOrDefault(b => b.Name.ToString().StartsWith("CheatUndo"))?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.2);
        w.Tab((int)CheatWindow.Page.Log);
        await Wait(1.0);
        await Shot(dir, "104_cheat_undone");

        w.Tab((int)CheatWindow.Page.Skills);
        await Wait(1.2);
        await Shot(dir, "105_cheat_skills");
        w.Tab((int)CheatWindow.Page.Status);
        await Wait(0.4);
        await Shot(dir, "106_cheat_status");
        w.Tab((int)CheatWindow.Page.Feats);
        await Wait(3.0);
        await Shot(dir, "107_cheat_feats");
        Press("CheatFeatCat_combat");
        await Wait(2.0);
        await Shot(dir, "107b_cheat_feats_category");
        var give = All(w).OfType<Button>().FirstOrDefault(b => b.Name.ToString().StartsWith("CheatFeatGive"));
        GD.Print($"[verify] cheat: feat give button {give?.Name}");
        give?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.5);
        if (Find<CheckBox>("CheatFeatOwned") is { } owned) owned.ButtonPressed = true;
        await Wait(0.8);
        await Shot(dir, "108_cheat_feats_mine");
        All(w).OfType<Button>().FirstOrDefault(b => b.TooltipText == OpenWinter.Client.UI.Kit.UiLanguage.T("Show the description"))?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.0);
        await Shot(dir, "108b_cheat_feat_text");
        w.Tab((int)CheatWindow.Page.Systems);
        await Wait(0.6);
        await Shot(dir, "109_cheat_systems");

        // request 687's pages (they need the server's cheat-list and friends)
        void PressFirst(string prefix)
        {
            var b = All(w).OfType<Button>().FirstOrDefault(x => x.Name.ToString().StartsWith(prefix) && !x.IsQueuedForDeletion());
            GD.Print($"[verify] cheat: press {prefix} -> {b?.Name}");
            b?.EmitSignal(BaseButton.SignalName.Pressed);
        }
        async Task Page(CheatWindow.Page page, string shot, double wait = 3.0)
        {
            w.Tab((int)page);
            await Wait(wait);
            await Shot(dir, shot);
        }
        await Page(CheatWindow.Page.Character, "110_cheat_character", 1.0);
        Press("CheatRestore");
        await Wait(1.0);
        await Page(CheatWindow.Page.Spells, "111_cheat_spells", 6.0);
        PressFirst("CheatCast");
        All(w).OfType<Button>().FirstOrDefault(b => b.TooltipText == OpenWinter.Client.UI.Kit.UiLanguage.T("Show the description"))?.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(1.5);
        await Shot(dir, "112_cheat_spell_cast");
        await Page(CheatWindow.Page.Powers, "112b_cheat_other_systems", 2.0);   // 687 K, L
        await Page(CheatWindow.Page.Catalogue, "113_cheat_item_list", 6.0);
        PressFirst("CheatGive_");
        await Wait(1.5);
        await Shot(dir, "114_cheat_item_given");
        await Page(CheatWindow.Page.Items, "115_cheat_item_props", 2.5);
        if (Find<OptionButton>("CheatPropType") is { ItemCount: > 1 } types) { types.Select(1); types.EmitSignal(OptionButton.SignalName.ItemSelected, 1L); }
        await Wait(1.5);
        await Shot(dir, "116_cheat_item_prop_type");
        Press("CheatPropAdd");
        await Wait(2.0);
        await Shot(dir, "117_cheat_item_prop_added");
        await Page(CheatWindow.Page.Creatures, "118_cheat_creatures", 8.0);
        PressFirst("CheatSpawn_");
        await Wait(1.0);
        Press("CheatDespawn");
        await Wait(1.0);
        await Page(CheatWindow.Page.Templates, "119_cheat_templates");
        await Page(CheatWindow.Page.World, "120_cheat_world");
        PressFirst("CheatJump");
        await Wait(4.0);
        await Shot(dir, "120b_cheat_world_jumped");
        w.Tab((int)CheatWindow.Page.World);
        await Wait(2.0);
        if (Find<SpinBox>("CheatHour") is { } hour) hour.Value = 20;
        Press("CheatHourSet");
        await Wait(1.5);
        await Shot(dir, "121_cheat_world_evening");
        w.Tab((int)CheatWindow.Page.Feats);
        await Wait(1.0);
        if (Find<CheckBox>("CheatFeatOwned") is { } mineBox) mineBox.ButtonPressed = false;
        Press("CheatFeatCat_class");
        await Wait(3.0);
        await Shot(dir, "122_cheat_feats_classes");
        await Page(CheatWindow.Page.Log, "123_cheat_log_after", 1.5);

        // the buttons the shots above do not press: each step is named before it, its cheat-result follows in the log
        void Step(string what) => GD.Print($"[verify] cheat: step {what}");
        async Task PressStep(string what, string prefix, double wait = 2.0) { Step(what); PressFirst(prefix); await Wait(wait); }
        w.Tab((int)CheatWindow.Page.Spells);
        await Wait(5.0);
        await PressStep("aim", "CheatAim", 0.5);
        if (_session.Objects.TryGetValue(_session.ControlledId, out var me))
        {
            var at = Rendering.Convert.N(me.NetPosition) + new System.Numerics.Vector3(3, 0, 0);
            Step($"aim at ground {at}");
            _interaction.Targeting?.Invoke(null, at);
        }
        await Wait(3.0);
        await Shot(dir, "124_cheat_aim_ground");
        w.Tab((int)CheatWindow.Page.Powers);
        await Wait(3.0);
        Step("open language");
        Press("CheatSystemCat_language");
        await Wait(3.0);
        await PressStep("learn language", "CheatKnow", 2.5);
        await Shot(dir, "125_cheat_language");
        Press("CheatSystemCat_psionics");
        await Wait(3.0);
        await PressStep("add psionic class level", "CheatPowerClassAdd", 5.0);
        await PressStep("learn power", "CheatKnow", 3.0);
        await Shot(dir, "126_cheat_power_learned");
        await PressStep("restore", "CheatPowerRestore");
        w.Tab((int)CheatWindow.Page.Templates);
        await Wait(3.0);
        await PressStep("apply template", "CheatTemplate_", 4.0);
        await Shot(dir, "127_cheat_template_applied");
        w.Tab((int)CheatWindow.Page.World);
        await Wait(3.0);
        await PressStep("weather rain", "CheatWeather2");
        await PressStep("finish crafting (nothing in progress)", "CheatCraftFinish");
        await PressStep("plane jump", "CheatPlane_material", 4.0);
        await Shot(dir, "128_cheat_plane");
        w.Tab((int)CheatWindow.Page.Feats);
        await Wait(1.5);
        Press("CheatFeatCat_class");   // closes whatever category was left open
        Press("CheatFeatCat_combat");
        await Wait(2.5);
        await PressStep("star a feat", "CheatStar_", 0.5);
        if (Find<OptionButton>("CheatView_feat") is { } view) { view.Select(1); view.EmitSignal(OptionButton.SignalName.ItemSelected, 1L); }
        await Wait(1.0);
        await Shot(dir, "129_cheat_favorites");
        w.Tab((int)CheatWindow.Page.Arena);
        await Wait(1.0);
        await Shot(dir, "130_cheat_arena");
        await PressStep("heal everyone", "CheatHealAll", 2.0);
        await Shot(dir, "130b_cheat_arena_healed");
        w.Tab((int)CheatWindow.Page.Character);
        await Wait(1.0);
        await PressStep("ready for testing", "CheatReady", 3.0);
        await Shot(dir, "131_cheat_ready");
        w.Tab((int)CheatWindow.Page.Status);
        await Wait(2.0);
        await Shot(dir, "132_cheat_conditions");
        string Foes() => string.Join(" ", _session.Objects.Values.Where(v => v.Kind == OpenWinter.Net.ObjectKind.Creature && v.ObjectId != _session.ControlledId)
            .Select(v => $"{v.ObjectId}:{_interaction.Reaction(v)}"));
        Step("spawn two hostile goblins");
        _session.Request("cheat-spawn", new { resref = "nw_goblina", hostile = true, count = 2 });
        await Wait(2.0);
        w.Tab((int)CheatWindow.Page.Arena);
        await Wait(0.5);
        Step($"reactions {Foes()}");
        await PressStep("kill hostiles", "CheatKillHostiles", 3.0);
        await Shot(dir, "133_cheat_arena_killed");
        Step($"reactions after {Foes()}");
        _session.NotifyReceived -= Log;
    }
}
