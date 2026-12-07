using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Spell Thematics (法术专旨, PGtF p.44; requests 686 and 688, J4 zh-api-cast 2dc91cb6): one thematic spell per spell
/// level, cast at +1 caster level and fixed once chosen (a level not chosen yet can be filled at any time), and the look
/// of the caster's casting in three parts chosen apart (the user: 分段自選特效) — the casting gesture, the projectile and
/// the impact, each "as it was" (-1) or a row of the look catalogue, or all three at once from a theme preset; the part
/// last chosen or hovered is on a 3D stand. thematic-list → thematic-state {has, levels[{level, chosen, chosenName,
/// options[{spell,name}]}], parts[{slot, chosen, options[{row,name,head,hand,ground,castHand,model,sound,vfx}]}],
/// themes[{row,name,cast,proj,impact}]}; thematic-set {spell} / {slot,row} / {theme}. The window asks once, quietly,
/// after the first abilities, so the spellbook's class row only shows its button to a character with the feat.
/// </summary>
public partial class ThematicWindow : UiTheme.Window
{
    public sealed record Option(int Spell, string Name);
    public sealed record Level(int Number, int Chosen, string ChosenName, List<Option> Options);
    public sealed record Fx(int Row, string Name, string Head, string Hand, string Ground, string CastHand, string Model, int Vfx)
    {
        /// <summary>The model the preview shows and the body node it plays at: the hands' glow, the head's, what strikes the
        /// chest, what lies at the feet (a projectile's model flies free, no body).</summary>
        public (string Model, string Node) Shown => new[] { (CastHand, "rhand"), (Hand, "rhand"), (Head, "headconjure"), (Model, "impact"), (Ground, "") }
            .FirstOrDefault(m => m.Item1.Length > 0 && m.Item1 != "****");
    }
    public sealed record Part(string Slot, int Chosen, List<Fx> Options);
    public sealed record Theme(int Row, string Name, int Cast, int Proj, int Impact);

    /// <summary>The three parts of a casting (688), in the order they happen.</summary>
    static readonly (string Slot, string Label)[] Slots = [("cast", "Casting gesture"), ("proj", "Projectile"), ("impact", "Impact")];

    public static bool HasFeat { get; private set; }
    public static event Action? HasFeatChanged;
    public static ThematicWindow? Instance { get; private set; }

    ClientSession _session = null!;
    bool _probing, _probed;
    List<Level> _levels = [];
    List<Theme> _themes = [];
    List<Part> _parts = [];
    VBoxContainer _rows = null!, _look = null!;
    OptionButton _themePick = null!;
    PanelContainer _standBox = null!;
    DM.DmBlueprintPreview? _stand;
    Label _standNote = null!;
    string _previewSlot = "cast";
    (string Model, string? Node)? _live;
    Godot.Timer? _replay;

    public static ThematicWindow Create(ClientSession session)
    {
        var w = Create<ThematicWindow>(UiLanguage.T("Spell Thematics"), new Vector2(560, 560), "magic");
        w._session = session;
        w.MinSize = new Vector2(460, 360);
        w.MaxSize = new Vector2(1200, 1200);
        w.AddResizeHandle();
        w.Body.AddChild(Ui.Text(UiLanguage.T("Thematic spells: one for each spell level, cast at +1 caster level. A choice can't be changed."), Ui.TextStyle.Secondary));
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        w.Body.AddChild(scroll);
        w.Body.AddChild(Ui.Text(UiLanguage.T("Look of your casting"), Ui.TextStyle.Strong, Palette.Accent));
        var split = Ui.HBox(Palette.Space3);
        w._look = Ui.VBox(Palette.Space1);
        w._look.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var preset = Ui.HBox(Palette.Space2);
        var presetLabel = Ui.Text(UiLanguage.T("Theme preset"), Ui.TextStyle.Body);
        presetLabel.CustomMinimumSize = new Vector2(90, 0);
        preset.AddChild(presetLabel);
        w._themePick = new OptionButton { Name = "ThematicTheme", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        w._themePick.ItemSelected += i =>
        {
            int id = w._themePick.GetItemId((int)i);
            if (id == NoPick) return;
            int row = RowOf(id);
            w.Send(new { theme = row });   // sets all three parts; -1 puts all back as they were
        };
        preset.AddChild(w._themePick);
        w._look.AddChild(preset);
        split.AddChild(w._look);
        // 3D preview of the part last chosen or hovered (the user, 12-07: everything chosen is seen in 3D).
        var side = Ui.VBox(Palette.Space1);
        w._standBox = new PanelContainer { Name = "ThematicStand", CustomMinimumSize = new Vector2(200, 160) };
        side.AddChild(w._standBox);
        w._standNote = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        w._standNote.CustomMinimumSize = new Vector2(200, 0);
        w._standNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        side.AddChild(w._standNote);
        split.AddChild(side);
        w.Body.AddChild(split);
        w.Body.AddChild(Ui.Text(UiLanguage.T("The look only changes how your casting appears, not what the spell does."), Ui.TextStyle.Caption, Palette.TextMuted));
        w.Visible = false;
        Instance = w;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    /// <summary>Ask for the state (the spellbook's button); the answer opens the window.</summary>
    public void Open() => _session.Request("thematic-list", new { });

    /// <summary>Ask without opening: does the class row get the button? Once after the first abilities, and again each
    /// time the spellbook builds its class row (the feat may have come with a new level).</summary>
    public void Probe()
    {
        _probing = true;
        _session.Request("thematic-list", new { });
    }

    const int NoPick = -2;
    /// <summary>"As it was" (-1) in a dropdown: an id of -1 makes Godot number the item by its index, so it gets this one.</summary>
    const int AsWas = -3;
    static int Id(int row) => row < 0 ? AsWas : row;
    static int RowOf(long id) => id == AsWas ? -1 : (int)id;

    void Send(object body) => _session.Request("thematic-set", body);

    internal void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "abilities" && !_probed && m.Subject == _session.ControlledId)
        {
            _probed = true;
            Probe();
            return;
        }
        if (m.Kind != "thematic-state") return;
        using var doc = JsonDocument.Parse(m.Json);
        var e = doc.RootElement;
        bool has = B(e, "has");
        if (has != HasFeat) { HasFeat = has; HasFeatChanged?.Invoke(); }
        if (_probing) { _probing = false; if (!Visible) return; }
        Read(e);
        if (!has) { Visible = false; return; }
        Fill();
        if (!Visible) { Visible = true; WindowStack.Activate(this); }
    }

    void Read(JsonElement e)
    {
        _levels = e.TryGetProperty("levels", out var ls) && ls.ValueKind == JsonValueKind.Array
            ? ls.EnumerateArray().Select(l => new Level(I(l, "level"), I(l, "chosen", -1), S(l, "chosenName"),
                l.TryGetProperty("options", out var os) && os.ValueKind == JsonValueKind.Array
                    ? os.EnumerateArray().Select(o => new Option(I(o, "spell", -1), S(o, "name"))).Where(o => o.Spell >= 0).ToList()
                    : [])).OrderBy(l => l.Number).ToList()
            : [];
        _themes = e.TryGetProperty("themes", out var ts) && ts.ValueKind == JsonValueKind.Array
            ? ts.EnumerateArray().Select(t => new Theme(I(t, "row", -1), S(t, "name"), I(t, "cast", -1), I(t, "proj", -1), I(t, "impact", -1))).Where(t => t.Row >= 0).ToList()
            : [];
        _parts = e.TryGetProperty("parts", out var ps) && ps.ValueKind == JsonValueKind.Array
            ? ps.EnumerateArray().Select(p => new Part(S(p, "slot"), I(p, "chosen", -1),
                p.TryGetProperty("options", out var os) && os.ValueKind == JsonValueKind.Array
                    ? os.EnumerateArray().Select(o => new Fx(I(o, "row", -1), S(o, "name"), S(o, "head"), S(o, "hand"), S(o, "ground"),
                        S(o, "castHand"), S(o, "model"), I(o, "vfx", -1))).Where(o => o.Row >= 0).ToList()
                    : [])).ToList()
            : [];
    }

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        if (_levels.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T("You know no spell to choose yet."), Ui.TextStyle.Secondary));
        foreach (var l in _levels)
        {
            var row = Ui.HBox(Palette.Space2);
            row.Name = "ThematicLevel" + l.Number;
            var label = Ui.Text(UiLanguage.F("Spell level {0}", l.Number), Ui.TextStyle.Strong);
            label.CustomMinimumSize = new Vector2(70, 0);
            row.AddChild(label);
            if (l.Chosen >= 0)
            {
                var name = Ui.Text(l.ChosenName, Ui.TextStyle.Body, Palette.Accent);
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(name);
                row.AddChild(Ui.Text(UiLanguage.T("Fixed"), Ui.TextStyle.Caption, Palette.TextMuted));
            }
            else if (l.Options.Count == 0)
            {
                var none = Ui.Text(UiLanguage.T("No spell of this level to choose."), Ui.TextStyle.Secondary);
                none.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(none);
            }
            else
            {
                var pick = new OptionButton { Name = "ThematicPick" + l.Number, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                foreach (var o in l.Options) pick.AddItem(o.Name, o.Spell);
                row.AddChild(pick);
                var level = l;
                row.AddChild(Ui.Primary(UiLanguage.T("Choose"), () =>
                {
                    if (pick.Selected < 0) return;
                    var o = level.Options[pick.Selected];
                    Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Choose a thematic spell?"),
                        UiLanguage.F("{0} becomes your level {1} thematic spell. This can't be changed.", o.Name, level.Number),
                        UiLanguage.T("Choose"), () => Send(new { spell = o.Spell }));
                }));
            }
            _rows.AddChild(row);
        }

        FillLook();
    }

    void FillLook()
    {
        // The preset shows the theme whose three parts are the ones chosen, else "pick a preset" (a mix of one's own).
        _themePick.Clear();
        _themePick.AddItem(UiLanguage.T("Your own mix"), NoPick);
        _themePick.AddItem(UiLanguage.T("All as they were"), AsWas);
        foreach (var t in _themes) _themePick.AddItem(t.Name, t.Row);
        int Chosen(string slot) => _parts.FirstOrDefault(p => p.Slot == slot)?.Chosen ?? -1;
        var match = _themes.FirstOrDefault(t => t.Cast == Chosen("cast") && t.Proj == Chosen("proj") && t.Impact == Chosen("impact"));
        int id = match?.Row ?? (_parts.All(p => p.Chosen < 0) ? AsWas : NoPick);
        _themePick.Select(Math.Max(0, _themePick.GetItemIndex(id)));

        foreach (var c in _look.GetChildren().Skip(1)) c.QueueFree();
        foreach (var (slot, label) in Slots)
        {
            if (_parts.FirstOrDefault(p => p.Slot == slot) is not { } part) continue;
            var row = Ui.HBox(Palette.Space2);
            var name = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Body);
            name.CustomMinimumSize = new Vector2(90, 0);
            row.AddChild(name);
            var pick = new OptionButton { Name = "ThematicPart_" + slot, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pick.AddItem(UiLanguage.T("As it was"), AsWas);
            foreach (var o in part.Options) pick.AddItem(o.Name, o.Row);
            pick.Select(Math.Max(0, pick.GetItemIndex(Id(part.Chosen))));
            var popup = pick.GetPopup();
            popup.IdFocused += id => Preview(slot, RowOf(id));   // see a part before choosing it
            pick.ItemSelected += i =>
            {
                int r = RowOf(pick.GetItemId((int)i));
                Preview(slot, r);
                Send(new { slot, row = r });
            };
            pick.MouseEntered += () => Preview(slot, part.Chosen);
            row.AddChild(pick);
            _look.AddChild(row);
        }
        int shown = _parts.FirstOrDefault(p => p.Slot == _previewSlot)?.Chosen ?? -1;
        Preview(_previewSlot, shown);
    }

    /// <summary>The part on the stand: its model (what flies, lands or glows on the hands); "as it was" shows nothing but
    /// keeps the frame.</summary>
    void Preview(string slot, int row)
    {
        _previewSlot = slot;
        _live = null;
        if (_stand == null && _session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
        }
        string label = UiLanguage.T(Slots.First(s => s.Slot == slot).Label);
        var fx = _parts.FirstOrDefault(p => p.Slot == slot)?.Options.FirstOrDefault(o => o.Row == row);
        if (fx == null)
        {
            _stand?.Clear();
            _standNote.Text = UiLanguage.F("{0}: as the spell itself shows it.", label);
            return;
        }
        var (model, node) = fx.Shown;
        bool shown = _stand != null && !string.IsNullOrEmpty(model) && (Live(model, slot == "proj" ? null : node) || _stand.ShowModelName(model, "fx|" + model));
        if (!shown) _stand?.Clear();
        _standNote.Text = shown ? $"{label}: {fx.Name}" : UiLanguage.F("{0}: {1} (a light or sound, no model to show)", label, fx.Name);
    }

    /// <summary>The effect as the game plays it (particles, its animation), looping on the stand.</summary>
    bool Live(string model, string? node)
    {
        _live = (model, node);
        if (_replay == null)
        {
            // A one-shot effect (a flash over the head) is over in a moment: played again every few seconds while shown.
            _replay = new Godot.Timer { WaitTime = 2.5, Autostart = true };
            _replay.Timeout += () => { if (IsVisibleInTree() && _live is { } l) Play(l.Model, l.Node); };
            AddChild(_replay);
        }
        return Play(model, node);
    }

    bool Play(string model, string? node)
    {
        if (_stand == null || Views.EffectPlayer.Instance?.BuildModel(model, burst: false) is not { } fx) return false;
        if (fx.GetNodeOrNull<AnimationPlayer>("AnimationPlayer") is { } player && player.CurrentAnimation.ToString() is { Length: > 0 } clip)
        {
            player.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
            player.Play(clip);
        }
        if (node == null) _stand.ShowNode(fx, "live|" + model, distance: 4f);
        else _stand.ShowOnBody(fx, node, "live|" + model + "|" + node);
        return true;
    }

    static int I(JsonElement o, string k, int otherwise = 0) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : otherwise;
    static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
