using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-native: the windows that replaced PRC8's handbook pages and class windows, opened against the real server
    /// (after zh-rel was merged in): the character gets gold, experience and Epic Spellcasting on the server, then the
    /// epic spell, legacy weapon, shapechange and spell thematics windows are asked for one after another, and the
    /// spellbook (its class row: reset, shapechange, thematics), each shot (80_native_*). A window the server leaves
    /// closed is said in the log, not faked.
    /// </summary>
    async Task VerifyNativeWindows(string dir)
    {
        if (_server?.World.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is not { } pc) { GD.PrintErr("[verify] no server creature"); return; }
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud popupsOf) HidePopups(popupsOf);
        if (Spellbook.Visible) Spellbook.Toggle();
        const int EpicSpellcasting = 4073;
        if (!pc.Feats.Contains(EpicSpellcasting)) pc.Feats.Add(EpicSpellcasting);
        pc.Gold = Math.Max(pc.Gold, 500000);
        pc.Experience = Math.Max(pc.Experience, 300000);
        _server.World.MarkChanged(pc);
        await Wait(1);

        async Task Try(string name, Func<UI.UiTheme.Window?> find, Action open)
        {
            open();
            await Wait(3);
            var w = find();
            GD.Print($"[verify] native {name}: " + (w is { Visible: true } ? "open" : "not opened by the server"));
            await Shot(dir, "80_native_" + name);
            if (w != null) w.Visible = false;
        }

        UI.UiTheme.Window? Of<T>() where T : UI.UiTheme.Window => FindNode(GetTree().Root, n => n is T) as T;
        await Try("epic", Of<UI.EpicWindow>, () => (Of<UI.EpicWindow>() as UI.EpicWindow)?.Open());
        await Try("legacy", Of<UI.LegacyWindow>, () => (Of<UI.LegacyWindow>() as UI.LegacyWindow)?.Open());
        await Try("shape", Of<UI.ShapeWindow>, () => UI.ShapeWindow.Instance?.Open());
        await Try("thematic", Of<UI.ThematicWindow>, () => UI.ThematicWindow.Instance?.Open());
        GD.Print($"[verify] native flags: epic {UI.EpicWindow.Native} legacy {UI.LegacyWindow.Native} reset {UI.SpellbookPanel.ResetNative} shapes {UI.ShapeWindow.HasShapes} thematic {UI.ThematicWindow.HasFeat}");

        if (!Spellbook.Visible) Spellbook.Toggle();
        await Wait(2);
        await Shot(dir, "81_native_spellbook");
        if (Spellbook.Visible) Spellbook.Toggle();
    }

    /// <summary>
    /// --verify-choice: request 654's window handed two "choice-data" bodies as ForkChoice sends them: a weapon pick
    /// (values are baseitems rows, with their own icons: the 3D stand) with one option already known, then spells under
    /// level headings with "at most 1 of the highest" (678). Shots 82_choice_*.
    /// </summary>
    async Task VerifyChoice(string dir)
    {
        if (_session.Content is not { } content) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is not UI.Hud hud) return;
        HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        static string Tlk(OpenWinter.Client.Views.ClientContent c, string strref, string otherwise)
            => uint.TryParse(strref, out uint s) && c.Resources.TlkString(s) is { Length: > 0 } t ? t : otherwise;
        var items = content.Resources.TwoDA("baseitems");
        string W(int row, string why = "") => System.Text.Json.JsonSerializer.Serialize(new
        {
            value = row, name = Tlk(content, items.Get(row, "Name"), items.Get(row, "label")),
            desc = "", icon = items.Get(row, "DefaultIcon"), why, group = -1,
        });
        string weapons = string.Join(",", new[] { W(1), W(2, "Already known"), W(13), W(4), W(5) });
        var w = UI.ChoiceWindow.Show(_session, hud, $"{{\"choices\":[{{\"label\":\"verify_weapon\",\"name\":\"选择一种武器（武器专攻）\",\"count\":1,\"picked\":[],\"optional\":true,\"options\":[{weapons}]}}]}}");
        await Wait(2);
        GD.Print($"[verify] choice window visible {w?.Visible} at {w?.Position} size {w?.Size}");
        await Shot(dir, "82_choice_weapon");
        var spells = content.Resources.TwoDA("spells");
        string Sp(int row, int level, string why = "") => System.Text.Json.JsonSerializer.Serialize(new
        {
            value = row, name = Tlk(content, spells.Get(row, "Name"), spells.Get(row, "Label")),
            desc = Tlk(content, spells.Get(row, "SpellDesc"), ""), icon = spells.Get(row, "IconResRef"), why, group = level,
        });
        string list = string.Join(",", new[] { Sp(100, 1), Sp(107, 1, "Already chosen"), Sp(27, 2), Sp(54, 2), Sp(56, 3), Sp(97, 3) });
        UI.ChoiceWindow.Show(_session, hud, $"{{\"choices\":[{{\"label\":\"verify_spells\",\"name\":\"选择三个法术\",\"count\":3,\"picked\":[],\"topGroup\":3,\"topMax\":1,\"options\":[{list}]}}]}}");
        await Wait(1.5);
        await Shot(dir, "83_choice_spells");
        GD.Print("[verify] choice window: " + (w != null && IsInstanceValid(w)));
        UI.ChoiceWindow.Show(_session, hud, "{\"choices\":[]}");
    }

    /// <summary>
    /// --verify-thematic: the Spell Thematics window handed a thematic-state as J4's 688 sends it, its look parts made of
    /// real visualeffects.2da rows (head, impact models), to see the effects play on the stand. Shots 84_thematic_*.
    /// </summary>
    async Task VerifyThematic(string dir)
    {
        if (_session.Content is not { } content || UI.ThematicWindow.Instance is not { } w) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        var vfx = content.Resources.TwoDA("visualeffects");
        int Row(string label) { for (int r = 0; r < vfx.RowCount; r++) if (vfx.Get(r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return r; return -1; }
        string Opt(string label, string column, string name)
        {
            int r = Row(label);
            string model = r >= 0 ? new[] { column, "Imp_Root_M_Node", "Imp_Impact_Node", "Imp_HeadCon_Node" }.Select(c => vfx.Get(r, c)).FirstOrDefault(m => m.Length > 0 && m != "****") ?? "" : "";
            return System.Text.Json.JsonSerializer.Serialize(new { row = Math.Max(r, 0), name, head = column == "Imp_HeadCon_Node" ? model : "", hand = "", ground = column == "Imp_Impact_Node" ? model : "", castHand = "", model = "", sound = "", vfx = r });
        }
        string cast = string.Join(",", Opt("VFX_IMP_HEAD_FIRE", "Imp_HeadCon_Node", "火焰"), Opt("VFX_IMP_HEAD_COLD", "Imp_HeadCon_Node", "寒冰"));
        string impact = string.Join(",", Opt("VFX_IMP_FLAME_M", "Imp_Impact_Node", "烈焰"), Opt("VFX_IMP_FROST_L", "Imp_Impact_Node", "霜冻"), Opt("VFX_IMP_LIGHTNING_M", "Imp_Impact_Node", "闪电"));
        int fire = Math.Max(Row("VFX_IMP_HEAD_FIRE"), 0);
        GD.Print($"[verify] thematic cast {cast} | head fire {Row("VFX_IMP_HEAD_FIRE")} flame {Row("VFX_IMP_FLAME_M")} frost {Row("VFX_IMP_FROST_L")}");
        string json = "{\"has\":true,\"levels\":[{\"level\":1,\"chosen\":-1,\"chosenName\":\"\",\"options\":[{\"spell\":100,\"name\":\"光亮术\"}]},{\"level\":2,\"chosen\":27,\"chosenName\":\"疫病术\",\"options\":[]}],"
            + $"\"parts\":[{{\"slot\":\"cast\",\"chosen\":{fire},\"options\":[{cast}]}},{{\"slot\":\"proj\",\"chosen\":-1,\"options\":[]}},{{\"slot\":\"impact\",\"chosen\":-1,\"options\":[{impact}]}}],"
            + "\"themes\":[{\"row\":0,\"name\":\"烈焰\",\"cast\":" + fire + ",\"proj\":-1,\"impact\":-1}]}";
        w.Visible = true;   // as if asked from the spellbook (Open's answer opens it)
        w.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = "thematic-state", Subject = _session.ControlledId, Json = json });
        await Wait(3.2);   // 0.7 s into the stand playing the effect again (every 2.5 s), as the impact shot
        await Shot(dir, "84_thematic_cast");
        if (FindNode(w, n => n is OptionButton o && o.Name == "ThematicPart_impact") is OptionButton pick && pick.ItemCount > 1)
        {
            pick.Select(1);
            pick.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
        }
        await Wait(0.6);
        await Shot(dir, "84_thematic_impact");
        w.Visible = false;
    }
}
