using System.Text.Json;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.FrontEnd;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    // --capture-menu-switch <dir> --options-gameplay: the Options window's Gameplay page (difficulty), in the current
    // interface style (add --ui classic for the classic one).
    async Task CaptureOptionsGameplay(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        await Wait(3);
        _menu!.Open("options");
        if (_args.ContainsKey("options-aidm"))
        {
            // --options-aidm: the AI Dungeon Master sub-page, top and scrolled to the planning model and switches.
            FindOptions(_menu)!.ShowAiDm();
            await Wait(0.8);
            await Shot(dir, "aidm_1");
            static ScrollContainer? Scroll(Node n) => n as ScrollContainer ?? n.GetChildren().Select(Scroll).FirstOrDefault(x => x != null);
            if (Scroll(FindOptions(_menu)!) is { } sc) { sc.ScrollVertical = 520; await Wait(0.5); await Shot(dir, "aidm_2"); sc.ScrollVertical = 1100; await Wait(0.5); await Shot(dir, "aidm_3"); }
            GetTree().Quit(0);
            return;
        }
        FindOptions(_menu)!.Show(OptionsView.Page.Gameplay);
        await Wait(0.6);
        await Shot(dir, (Settings.Current.Interface.Classic ? "classic" : "modern") + "_gameplay");
        GetTree().Quit(0);
    }

    // --capture-menu-switch <dir> --options-pnp: the PnP sub-rules page: as opened, a heading with its finer rules open,
    // a search, and what was changed.
    async Task CaptureOptionsPnp(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        await Wait(3);
        _menu!.Open("options");
        var view = FindOptions(_menu)!;
        view.ShowPnpRules();
        await Wait(0.8);
        await Shot(dir, "pnp_a_opened");
        view.ShowRulesFor("Magic", finerOpen: true);
        await Wait(0.8);
        await Shot(dir, "pnp_b_magic_finer");
        view.ShowRulesFor("Magic", finerOpen: false, search: "summon");
        await Wait(0.8);
        await Shot(dir, "pnp_c_search");
        view.ShowRulesFor("Experience", finerOpen: false);
        await Wait(0.8);
        await Shot(dir, "pnp_d_experience");
        // W018: the 3.5 behaviours and the convenience switches live on this page now.
        view.ShowRulesFor("Combat", finerOpen: false);
        await Wait(0.8);
        await Shot(dir, "pnp_e_combat");
        view.ShowRulesFor("Characters and growth", finerOpen: false);
        await Wait(0.8);
        await Shot(dir, "pnp_f_growth");
        view.ShowRulesFor("Magic", finerOpen: false);
        await Wait(0.8);
        await Shot(dir, "pnp_g_magic");
        view.ShowRulesFor("Magic", finerOpen: false, search: "牧师");
        await Wait(0.8);
        await Shot(dir, "pnp_h_search_cleric");
        GetTree().Quit(0);
    }

    // --capture-menu-switch <dir> --options-open. Settings.Initialize locks all
    // persistence for capture runs; signals never move the OS pointer or focus.
    async Task CaptureOpenOptionsSwitch(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        var readings = new List<object>();
        bool passed = true;
        void Check(string name, bool result)
        {
            readings.Add(new { name, passed = result });
            passed &= result;
            GD.Print($"[options-switch] {name}={result}");
        }
        try
        {
            await Wait(3);
            for (int direction = 0; direction < 2; direction++)
            {
                var menu = _menu!;
                bool classic = Settings.Current.Interface.Classic;
                string prefix = classic ? "classic_to_modern" : "modern_to_classic";
                menu.Open("options");
                var view = FindOptions(menu)!;
                view.Show(OptionsView.Page.Interface);
                await Wait(0.4);
                readings.Add(new
                {
                    name = prefix + ".native_filter_count",
                    value = menu.FindChildren("*", nameof(OptionsView), true, false).Count
                });
                Button Next() => view.FindChildren("*", "Button", true, false).OfType<Button>()
                    .First(b => b.TooltipText == "Next");
                Next().EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(0.6);
                bool kept = IsInstanceValid(menu) && _menu == menu && IsInstanceValid(view) && view.IsVisibleInTree();
                Check(prefix + ".preview_keeps_options", kept);
                await Shot(dir, prefix + "_preview");
                if (!kept) break;
                Check(prefix + ".preview_changed", Settings.Current.Interface.Classic != classic);
                view.RequestClose();
                await Wait(0.3);
                await Shot(dir, prefix + "_confirmation");
                var discard = GetTree().Root.FindChildren("*", "Button", true, false).OfType<Button>()
                    .First(b => b.Text == "Discard" && b.IsVisibleInTree());
                discard.EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(0.8);
                Check(prefix + ".discard_keeps_menu", _menu == menu && Settings.Current.Interface.Classic == classic);

                menu.Open("options");
                view = FindOptions(menu)!;
                view.Show(OptionsView.Page.Interface);
                await Wait(0.3);
                Next().EmitSignal(BaseButton.SignalName.Pressed);
                view.Apply();
                await Wait(0.4);
                kept = IsInstanceValid(menu) && _menu == menu && IsInstanceValid(view) && view.IsVisibleInTree();
                Check(prefix + ".apply_keeps_options_until_closed", kept);
                if (!kept) break;
                view.RequestClose();
                await Wait(1.5);
                Check(prefix + ".close_rebuilds_menu", _menu != menu && Settings.Current.Interface.Classic != classic);
                await Shot(dir, prefix + "_closed");
            }
        }
        catch (Exception e)
        {
            Check("capture_completed", false);
            GD.PushError(e.ToString());
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "options-switch.json"),
            JsonSerializer.Serialize(new { passed, readings }, new JsonSerializerOptions { WriteIndented = true }));
        GetTree().Quit(passed ? 0 : 1);
    }
}
