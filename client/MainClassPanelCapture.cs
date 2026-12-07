using System.Text.Json;
using Godot;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Combat;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --capture-class-panel dir: on the local game, gives the character a dragonkith's and an incantatrix's feats and some of
    /// the state their scripts keep, and shoots the class panel as the server would describe it (ClassPanels.Wire), under the
    /// tabletop rules and under the classic ones. The panel is fed directly: the notify that will carry it is not there yet.
    /// </summary>
    async Task CaptureClassPanel(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        int code = 1;
        if (_server?.World.Get(_session.ControlledId) is Creature pc)
        {
            var w = _server.World;
            pc.Feats.AddRange([ClassPanels.FeatDragonMetallic, ClassPanels.FeatDragonMindLink, ForkCompanion.FeatShareSpells, ForkCompanion.FeatKnack,
                25, ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatMetamagicEffect, ForkIncantatrix.FeatSnatchSpell, 27440, 27441, ForkMetaMagic.FeatNonlethal]);
            pc.Locals.Ints[ForkCompanion.ColorLocal] = 4;
            pc.Locals.Ints["ZH_DK_TASK"] = 2; pc.Locals.Ints["ZH_DK_DEEDS"] = 1; pc.Locals.Ints["OW_UNTIL_REST_DKCHAT"] = 1;
            pc.Locals.Ints[ForkIncantatrix.InstantLocal] = 4; pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = 4;
            void Feed() => ClassPanel.Receive(JsonDocument.Parse(JsonSerializer.Serialize(ClassPanels.Wire(w, pc))).RootElement);
            Settings.Current.Gameplay.HideClassPanelNotice = false;   // in memory only: the player's own file is not touched
            // Other first-time reminders (the PRC options, the handbook, homes...) would cover the panel: in memory, they are gone.
            await Wait(1.0);
            foreach (var n in AllNodes(GetTree().Root).Where(n => n.GetType().Name.EndsWith("Notice") && n is not UI.ClassPanelNotice).ToList()) n.QueueFree();
            if (_args.ContainsKey("class-panel-sections")) { await CaptureSections(w, pc, dir, Feed); GetTree().Quit(0); return; }
            Feed();
            await Wait(1.0);
            await Shot(dir, "class_panel_notice");
            foreach (var n in ClassPanel.GetParent().GetChildren().OfType<UI.ClassPanelNotice>()) n.QueueFree();
            ClassPanel.Toggle();
            await Wait(1.0);
            await Shot(dir, "class_panel_pnp");
            await CaptureQuickbarDrag(dir);
            // Resizing by the corner handle (real mouse events) and zooming by the title bar; captures never write the layout file.
            var built = ClassPanel.Size;
            var handle = ClassPanel.GetChildren().OfType<UI.ResizeHandle>().First();
            var from = handle.GetGlobalRect().GetCenter();
            var to = from + new Vector2(220, 120);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from }, true);
            GetViewport().PushInput(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Position = to, GlobalPosition = to, Relative = to - from }, true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to }, true);
            await Wait(0.6);
            GD.Print($"[class-panel] drag resize {built} -> {ClassPanel.Size}");
            await Shot(dir, "class_panel_resized");
            ClassPanel.ResizeTo(built);
            ClassPanel.Zoom(1.4f);
            await Wait(0.6);
            await Shot(dir, "class_panel_zoom_in");
            ClassPanel.Zoom(0.7f);
            await Wait(0.6);
            await Shot(dir, "class_panel_zoom_out");
            ClassPanel.Zoom(1f);
            bool classic = w.Module.Locals.Ints.GetValueOrDefault("OW_RULES_CLASSIC") != 0;
            w.Module.Locals.Ints["OW_RULES_CLASSIC"] = classic ? 0 : 1;
            Feed();
            await Wait(0.6);
            await Shot(dir, "class_panel_other_rules");
            // The later classes, a few at a time so each shot fits the window; each under both rule sets.
            var first = pc.Feats.ToList();
            async Task Stage(string name, int[] feats, Action setup)
            {
                pc.Feats.Clear(); pc.Feats.AddRange(first.Where(f => f is < 27000 and not 25)); pc.Feats.AddRange(feats);
                setup();
                foreach (int rules in new[] { 0, 1 })
                {
                    w.Module.Locals.Ints["OW_RULES_CLASSIC"] = rules;
                    Feed();
                    await Wait(0.6);
                    await Shot(dir, $"class_panel_{name}_{(rules == 0 ? "pnp" : "classic")}");
                }
            }
            var ints = pc.Locals.Ints;
            await Stage("songs_stunts", [27006, 27007, 27008, 27009, 27010, 27011, 27012, 27013, 27017, 27019, 27021, 27073, 27075, 27077], () =>
            {
                ints["WC19701ON"] = 1; ints["WC19701N"] = 4; ints["WC19705ON"] = 1; ints["WC19705N"] = 3; ints["WC19705BEST"] = 12; ints["OW_WC_RECK"] = 4;
                pc.ActionModes.Add(OpenWinter.Game.Combat.CombatK.ModeFlurry); ints[OpenWinter.Game.Combat.ForkClassRules.TripDropLocal] = 1;
            });
            await Stage("martial", [27025, 27026, 27027, 27028, 27030, 27032, 27033, 27034, 27071, 27072, 27290, 27291, 27294], () =>
            {
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = w.Time + 42 });
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { Tag = "ZH_KS_SURGE", DurationType = 1, ExpiresAt = w.Time + 30 });
                ints["ZH_KS_SURGES"] = 1;
            });
            await Stage("divine", [27043, 27045, 27046, 27047, 27048, 27051, 27052, 27053, 27356, 27357, 27358, 27342, 27347, 27350], () =>
                pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { Tag = "ZH_Wings", DurationType = 1, ExpiresAt = w.Time + 55 }));
            await Stage("spellthief", [27870, 27871, 27872, 27873, 27874, 27875, 27876, 27877, 27878, 27879], () =>
            {
                ints["OW_STH_MODE"] = 3; ints["OW_STH_ENERGY"] = 256; ints["OW_STH_N"] = 2;
                ints["OW_STH_0_ID"] = 1; ints["OW_STH_0_SPELL"] = 58; ints["OW_STH_0_LEVEL"] = 3; ints["OW_STH_0_CL"] = 7; pc.Locals.Floats["OW_STH_0_END"] = (float)w.Time + 3000;
                ints["OW_STH_1_ID"] = 2; ints["OW_STH_1_SPELL"] = 107; ints["OW_STH_1_LEVEL"] = 1; ints["OW_STH_1_CL"] = 5; ints["OW_STH_1_KIND"] = 1; pc.Locals.Floats["OW_STH_1_END"] = (float)w.Time + 40;
                ints["OW_STH_RES_TYPE"] = 32; ints["OW_STH_RES_AMOUNT"] = 20; pc.Locals.Floats["OW_STH_RES_END"] = (float)w.Time + 50;
            });
            // A class of the character whose panel has nothing to show yet: a greyed section that says what it waits for.
            {
                var table = w.Resources.TwoDA("classes");
                var added = new List<OpenWinter.Game.Objects.CreatureClass>();
                foreach (var label in new[] { "Kensai", "Bowman", "Soulknife" })
                    for (int i = 0; i < table.RowCount; i++)
                        if (table.Get(i, "Label").StartsWith(label, StringComparison.OrdinalIgnoreCase) && !pc.Classes.Any(c => c.Class == i)) { var c = new OpenWinter.Game.Objects.CreatureClass { Class = i, Level = 1 }; pc.Classes.Add(c); added.Add(c); break; }
                var keep = pc.Feats.ToList();
                pc.Feats.Clear(); pc.Feats.AddRange(first.Where(f => f is < 27000 and not 25));
                Feed();
                await Wait(0.6);
                await Shot(dir, "class_panel_locked");
                GD.Print($"[class-panel] locked: {string.Join(", ", ClassPanel.Groups.Where(g => g.Id.StartsWith("locked:")).Select(g => g.Title))}");
                // With some of a class's feats, the ones it lacks are listed under the section.
                pc.Feats.Add(KensaiRules.FeatSignature);
                Feed();
                await Wait(0.6);
                await Shot(dir, "class_panel_partial");
                foreach (var c in added) pc.Classes.Remove(c);
                pc.Feats.Clear(); pc.Feats.AddRange(keep);
            }
            // The generic page every class gets: a barbarian, a cleric and a rogue (no section of their own) with the feats their class tables give.
            {
                var table = w.Resources.TwoDA("classes");
                var added = new List<OpenWinter.Game.Objects.CreatureClass>();
                var keep = pc.Feats.ToList();
                pc.Feats.Clear();
                foreach (var label in new[] { "Barbarian", "Cleric", "Rogue" })
                    for (int i = 0; i < table.RowCount; i++)
                        if (table.Get(i, "Label").Equals(label, StringComparison.OrdinalIgnoreCase))
                        {
                            var cc = new OpenWinter.Game.Objects.CreatureClass { Class = i, Level = 8 }; pc.Classes.Add(cc); added.Add(cc);
                            var ft = OpenWinter.Game.Rules.CreatureRules.ClassTable(w, i, "FeatsTable");
                            for (int r = 0; r < ft.RowCount; r++)
                                if (ft.GetInt(r, "List", -1) == 3 && ft.GetInt(r, "GrantedOnLevel", 99) <= 8 && ft.GetInt(r, "FeatIndex", -1) is >= 0 and var f && !pc.Feats.Contains(f)) pc.Feats.Add(f);
                            break;
                        }
                Feed();
                await Wait(0.6);
                await Shot(dir, "class_panel_generic");
                GD.Print($"[class-panel] generic: {string.Join(", ", ClassPanel.Groups.Where(g => g.Id.StartsWith("class-feats:")).Select(g => g.Title + "/" + g.Tone + ": " + string.Join(" | ", g.Rows.Select(r => r.Kind + ":" + r.Label + (r.Max > 0 ? " " + r.Current + "/" + r.Max : "")))))}");
                foreach (var cc in added) pc.Classes.Remove(cc);
                pc.Feats.Clear(); pc.Feats.AddRange(keep);
            }
            CheckClassPanelWiring(w, pc, dir);
            await ShootEachClassAlone(w, pc, dir);
            // The spellbook's stolen spells page (the real "spellbook" notify: it needs no new channel).
            if (ClassPanel.Visible) ClassPanel.Toggle();
            _input.ToggleSpellbook?.Invoke();
            _session.Request("spellbook");
            await Wait(1.5);
            Spellbook.ShowStolen();
            foreach (var book in AllNodes(GetTree().Root).OfType<UI.Classic.Sheets.ClassicSpellbookWindow>()) book.ShowStolen();
            await Wait(0.8);
            await Shot(dir, "spellbook_stolen");
            GD.Print($"[class-panel] groups: {string.Join(", ", ClassPanel.Groups.Select(g => $"{g.Id}={g.Rows.Length}"))}");
            await CaptureWindowZoom(dir);
            code = 0;
        }
        else GD.PrintErr("[class-panel] no local game or no controlled creature");
        GetTree().Quit(code);
    }

    /// <summary>
    /// --class-panel-sections (with --capture-class-panel): only the sections a character gets by its classes, one case a shot:
    /// the deeds' progress, the state classes with nothing yet, classes with a section of their own (passive list at the end)
    /// and a class's generic page. Touches neither the quickbar nor any file of the player's.
    /// </summary>
    async Task CaptureSections(OpenWinter.Game.World w, Creature pc, string dir, Action feed)
    {
        var table = w.Resources.TwoDA("classes");
        int Find(string label)
        {
            string want = new([.. label.Where(char.IsLetterOrDigit)]);
            for (int i = 0; i < table.RowCount; i++)
                if (new string([.. table.Get(i, "Label").Where(char.IsLetterOrDigit)]).StartsWith(want, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        var classes = pc.Classes.ToList();
        var feats = pc.Feats.ToList();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 0;
        async Task Case(string name, int level, bool give, params string[] labels)
        {
            pc.Classes.Clear(); pc.Feats.Clear();
            foreach (var label in labels)
            {
                int i = Find(label);
                if (i < 0) { GD.Print($"[class-panel] {name}: no class {label}"); continue; }
                pc.Classes.Add(new CreatureClass { Class = i, Level = level });
                if (!give) continue;
                var ft = CreatureRules.ClassTable(w, i, "FeatsTable");
                for (int r = 0; r < ft.RowCount; r++)
                    if (ft.GetInt(r, "List", -1) == 3 && ft.GetInt(r, "GrantedOnLevel", 99) <= level && ft.GetInt(r, "FeatIndex", -1) is >= 0 and var f && !pc.Feats.Contains(f)) pc.Feats.Add(f);
            }
            feed();
            await Wait(0.8);
            if (!ClassPanel.Visible) ClassPanel.Toggle();
            ClassPanel.ResizeTo(new Vector2(560, GetViewport().GetVisibleRect().Size.Y - 160));
            await Wait(0.8);
            foreach (var n in ClassPanel.GetParent().GetChildren().OfType<UI.ClassPanelNotice>()) n.QueueFree();
            var scroll = AllNodes(ClassPanel).OfType<ScrollContainer>().First();
            for (int page = 0; page < 5; page++)
            {
                scroll.ScrollVertical = (int)(page * (scroll.Size.Y - 40));
                await Wait(0.4);
                await Shot(dir, $"section_{name}_{page + 1}");
                if (scroll.ScrollVertical + scroll.Size.Y >= scroll.GetVScrollBar().MaxValue - 4) break;
            }
            foreach (var g in ClassPanel.Groups)
                GD.Print($"[class-panel] {name}: {g.Id} \"{g.Title}\": {string.Join(" | ", g.Rows.Select(r => r.Label + (r.Value.Length > 0 ? "=" + r.Value : "") + (r.Args.Length > 0 ? " [" + string.Join(",", r.Args) + "]" : "") + (r.Items.Length > 0 && r.Kind == "list" ? " {" + string.Join(",", r.Items) + "}" : "")))}");
        }
        await Case("state_locked", 1, false, "Lycanthrope", "Arcane Hierophant", "True Dragon");
        await Case("own_martial", 10, true, "Kensai", "Occult Slayer");
        await Case("own_other", 10, true, "Dragonkith", "Soulknife");
        await Case("generic", 8, true, "Barbarian", "Rogue");
        var deeds = w.Resources.TwoDA("fork_deed");
        for (int i = 0; i < deeds.RowCount; i++)
            pc.Locals.Ints[ForkDeedTable.Local(deeds.Get(i, "Deed")) + ForkDeedTable.CountSuffix] = 1;
        GD.Print($"[class-panel] fork_deed rows {deeds.RowCount}");
        await Case("deeds", 12, false, "Fighter");
        pc.Classes.Clear(); pc.Classes.AddRange(classes);
        pc.Feats.Clear(); pc.Feats.AddRange(feats);
    }

    /// <summary>
    /// With real mouse events: drags a panel button onto the last quickbar slot of whichever interface is up, uses the slot
    /// (a row that asks which option opens its menu), and shoots the button beside the bar, closed and open.
    /// </summary>
    async Task CaptureQuickbarDrag(string dir)
    {
        void Mouse(Vector2 at, bool pressed) => GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at }, true);
        void Move(Vector2 from, Vector2 to) => GetViewport().PushInput(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Position = to, GlobalPosition = to, Relative = to - from }, true);
        string hint = UI.Kit.UiLanguage.T("Drag onto the quickbar to keep it there");
        var buttons = AllNodes(ClassPanel).OfType<Button>().Where(b => b.TooltipText == hint && b.IsVisibleInTree() && ClassPanel.GetGlobalRect().Grow(-40).HasPoint(b.GetGlobalRect().GetCenter())).ToList();
        var classicSlot = AllNodes(GetTree().Root).OfType<UI.Classic.ClassicQuickSlot>().FirstOrDefault(s => s.Index == 11);
        GD.Print($"[class-panel] draggable buttons {buttons.Count}, classic {classicSlot != null}");
        // The bar is the character's own, saved on this machine: put back as it was when done.
        var before = Enumerable.Range(0, UI.ActionBar.Slots).Select(i => (Page: ActionBar.Page, Index: i, Slot: ActionBar.Get(ActionBar.Page, i))).ToList();
        int at = 11;
        foreach (var button in buttons.Take(3))
        {
            var from = button.GetGlobalRect().GetCenter();
            var to = classicSlot != null
                ? AllNodes(GetTree().Root).OfType<UI.Classic.ClassicQuickSlot>().First(s => s.Index == at).GetGlobalRect().GetCenter()
                : ActionBar.SlotRect(at).GetCenter();
            Mouse(from, true);
            var last = from;
            for (int step = 1; step <= 8; step++) { var next = from.Lerp(to, step / 8f); Move(last, next); last = next; await Wait(0.05); }
            if (at == 11) await Shot(dir, "class_panel_dragging");
            Mouse(to, false);
            await Wait(0.4);
            var kept = ActionBar.Get(ActionBar.Page, at);
            GD.Print($"[class-panel] dragged \"{button.Text}\" -> slot {at + 1}: {(kept == null ? "nothing" : $"{kept.Kind} {kept.Id} sub {kept.Sub} arg '{kept.Arg}' name '{kept.Name}'")}");
            at--;
        }
        await Shot(dir, "class_panel_dropped");
        ClassPanel.Close();
        await Wait(0.4);
        await Shot(dir, "class_panel_button_closed");
        if (ActionBar.Get(ActionBar.Page, 11) != null) { ActionBar.UseSlot(ActionBar.Page, 11); await Wait(0.6); await Shot(dir, "class_panel_slot_used"); }
        foreach (var menu in AllNodes(ClassPanel).OfType<PopupMenu>().ToList()) menu.Hide();
        if (AllNodes(GetTree().Root).OfType<UI.Classic.ClassicClassPanelButton>().FirstOrDefault() is { } classes)
        {
            var centre = classes.GetGlobalRect().GetCenter();
            Mouse(centre, true); Mouse(centre, false);
            await Wait(0.8);
            GD.Print($"[class-panel] classic button at {classes.GetGlobalRect()} visible {classes.IsVisibleInTree()} -> panel open {ClassPanel.Visible}");
            await Shot(dir, "class_panel_button_open");
        }
        foreach (var was in before) if (ActionBar.Get(was.Page, was.Index) != was.Slot) ActionBar.Set(was.Page, was.Index, was.Slot);
        if (!ClassPanel.Visible) ClassPanel.Toggle();
        await Wait(0.6);
    }

    /// <summary>
    /// The other game windows drawn larger and smaller: by real clicks on the title bar's ＋ in the modern interface, by
    /// Ctrl + wheel over the window in the classic one; then the arrange mode's "Reset all". Captures never write the layout file.
    /// </summary>
    async Task CaptureWindowZoom(string dir)
    {
        void Push(MouseButton button, Vector2 at, bool pressed, bool ctrl = false) => GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, CtrlPressed = ctrl, Position = at, GlobalPosition = at }, true);
        async Task Click(Control c) { var at = c.GetGlobalRect().GetCenter(); Push(MouseButton.Left, at, true); Push(MouseButton.Left, at, false); await Wait(0.4); }
        UI.WindowStack.CloseAll();
        foreach (var w in UI.Classic.ClassicWindow.OpenWindows.ToArray()) w.Close();
        await Wait(0.5);
        foreach (var (name, toggle) in new (string, Action?)[] { ("inventory", _input.ToggleInventory), ("spellbook", _input.ToggleSpellbook), ("character", Character.Toggle) })
        {
            toggle?.Invoke();
            await Wait(1.2);
            if (UI.Classic.ClassicWindow.OpenWindows.LastOrDefault(w => w.IsVisibleInTree()) is { } old)
            {
                var over = old.GetGlobalRect().GetCenter();
                for (int i = 0; i < 3; i++) Push(MouseButton.WheelUp, over, true, ctrl: true);
                await Wait(0.6);
                GD.Print($"[window-zoom] classic {old.GetType().Name} x{old.ZoomScale} at {old.GetGlobalRect()}");
                await Shot(dir, $"window_{name}_larger");
                for (int i = 0; i < 6; i++) Push(MouseButton.WheelDown, old.GetGlobalRect().GetCenter(), true, ctrl: true);
                await Wait(0.6);
                GD.Print($"[window-zoom] classic {old.GetType().Name} x{old.ZoomScale} at {old.GetGlobalRect()}");
                await Shot(dir, $"window_{name}_smaller");
                UI.Kit.UiLayout.ResetAll();
                await Wait(0.4);
                GD.Print($"[window-zoom] after Reset all x{old.ZoomScale}");
                // A real click on the X where it is now drawn.
                old.Zoom(1.3f);
                await Wait(0.4);
                if (old.Panel.Get<UI.Classic.GuiButton>("XButton") is { } x) { await Click(x); GD.Print($"[window-zoom] clicked X while larger -> open {old.IsOpen}"); }
                if (old.IsOpen) old.Close();
                UI.Kit.UiLayout.ResetAll();
            }
            else if (UI.WindowStack.Windows.LastOrDefault(w => w.IsVisibleInTree()) is { } win)
            {
                var plus = AllNodes(win).OfType<Button>().First(b => b.Text == "＋" && b.IsVisibleInTree());
                for (int i = 0; i < 3; i++) await Click(plus);
                await Wait(0.4);
                GD.Print($"[window-zoom] {win.GetType().Name} x{win.UiScale} at {win.GetGlobalRect()} in {GetViewport().GetVisibleRect().Size}");
                await Shot(dir, $"window_{name}_larger");
                var minus = AllNodes(win).OfType<Button>().First(b => b.Text == "－" && b.IsVisibleInTree());
                for (int i = 0; i < 6; i++) await Click(minus);
                GD.Print($"[window-zoom] {win.GetType().Name} x{win.UiScale} at {win.GetGlobalRect()}");
                await Shot(dir, $"window_{name}_smaller");
                UI.Kit.UiLayout.ResetAll();
                await Wait(0.4);
                GD.Print($"[window-zoom] after Reset all x{win.UiScale} scale {win.Scale}");
                win.Close();
            }
            else GD.PrintErr($"[window-zoom] {name}: no window came up");
            await Wait(0.6);
        }
    }

    static IEnumerable<Node> AllNodes(Node n)
    {
        yield return n;
        foreach (var c in n.GetChildren()) foreach (var d in AllNodes(c)) yield return d;
    }
}
