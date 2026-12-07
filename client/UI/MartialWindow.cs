using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The martial options window (A15, 專案資料/a15_tob/協定-九劍原生.md; server ForkMartial and ForkMartialPanel, system
/// MARTIAL, tabletop only). With the system on, the Tome of Battle feats that opened PRC8's conversations send
/// "martial-open" {kind, ability, class} and "martial-state": Sudden Recovery and Soul Renewal (recover an expended
/// maneuver), Weapon Aptitude (move the weapon feats to another weapon), Eternal Training (an insight bonus against a race
/// or a lent maneuver) and the Jade Phoenix Mage's burnt spells. Adaptive Style and the Sage's recovery open the spellbook,
/// whose pages already do them. Each request is answered by "martial-result" {op, code} and the state again.
/// </summary>
public partial class MartialWindow : UiTheme.Window
{
    public const string OpenKind = "martial-open", StateKind = "martial-state", ResultKind = "martial-result";

    /// <summary>Opens the spellbook (set by Main): Adaptive Style's readying and the Sage's recovery live there.</summary>
    public static Action? OpenSpellbook;

    ClientSession _session = null!;
    JsonElement _state;
    bool _hasState;
    string _page = "sudden", _ability = "";
    HBoxContainer _tabs = null!;
    VBoxContainer _body = null!;
    Label _message = null!;

    static readonly string[] Pages = ["sudden", "renew", "aptitude", "eternal", "jpm"];

    public static MartialWindow Create(ClientSession session)
    {
        var w = Create<MartialWindow>(UiLanguage.T("Martial options"), new Vector2(620, 520), "weapon");
        w._session = session;
        w.MinSize = new Vector2(520, 380);
        w.MaxSize = new Vector2(1200, 1200);
        w.AddResizeHandle();
        w._tabs = Ui.HBox(Palette.Space1);
        w.Body.AddChild(w._tabs);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space2);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        w.Body.AddChild(scroll);
        w._message = Ui.Text("", Ui.TextStyle.Body, Palette.Danger);
        w._message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._message);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case OpenKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                string kind = S(r, "kind");
                if (kind is "adaptive" or "recover") { OpenSpellbook?.Invoke(); return; }
                if (Pages.Contains(kind)) _page = kind;
                _ability = S(r, "ability");
                _message.Text = "";
                Visible = true;
                WindowStack.Activate(this);
                if (_hasState) Fill();
                break;
            }
            case StateKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                _state = doc.RootElement.Clone();
                _hasState = true;
                if (Visible) Fill();
                break;
            }
            case ResultKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                int code = I(doc.RootElement, "code");
                _message.AddThemeColorOverride("font_color", code == 0 ? Palette.Accent : Palette.Danger);
                _message.Text = UiLanguage.T(Code(code));
                break;
            }
        }
    }

    public static string Code(int code) => code switch
    {
        0 => "Done.",
        1 => "The new martial options are not in play.",
        2 => "You don't have that feat, or are not high enough level.",
        3 => "You have used it up until you rest.",
        4 => "You have no swift action left this round.",
        5 => "That maneuver is not expended.",
        6 => "You are not psionically focused.",
        7 => "You don't have enough power points.",
        8 => "That weapon can't take it.",
        9 => "You don't carry that weapon.",
        10 => "You are not proficient with that weapon.",
        11 => "Not while fighting.",
        12 => "You have used it this encounter already.",
        13 => "That kind of creature can't be chosen.",
        14 => "That maneuver can't be chosen.",
        15 => "You have no such spell or spell slot.",
        16 => "Your stance has not changed into that form.",
        17 => "You are busy.",
        _ => "It can't be done.",
    };

    static int I(JsonElement o, string k, int d = 0) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : d;
    static string S(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static JsonElement O(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) ? v : default;
    static IEnumerable<JsonElement> A(JsonElement o, string k) => O(o, k) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];

    bool Has(string page) => page switch
    {
        "sudden" => B(O(_state, "sudden"), "has"),
        "renew" => B(O(_state, "renew"), "has"),
        "aptitude" => B(O(_state, "aptitude"), "has"),
        "eternal" => I(O(_state, "eternal"), "level") > 0,
        "jpm" => I(O(_state, "jpm"), "level") > 0,
        _ => false,
    };

    static string PageName(string page) => UiLanguage.T(page switch
    {
        "sudden" => "Sudden Recovery",
        "renew" => "Soul Renewal",
        "aptitude" => "Weapon Aptitude",
        "eternal" => "Eternal Training",
        _ => "Jade Phoenix",
    });

    void Fill()
    {
        foreach (var c in _tabs.GetChildren()) c.QueueFree();
        foreach (var c in _body.GetChildren()) { if (c == _standBox) { _body.RemoveChild(c); continue; } c.QueueFree(); }   // the stand lives on
        if (!B(_state, "on")) { _body.AddChild(Ui.Text(UiLanguage.T("The new martial options are not in play."), Ui.TextStyle.Secondary)); return; }
        var shown = Pages.Where(Has).ToList();
        if (!shown.Contains(_page) && shown.Count > 0) _page = shown[0];
        foreach (var p in shown)
        {
            var b = new Button { ToggleMode = true, ButtonPressed = p == _page, Text = PageName(p), Name = "Tab_" + p };
            string page = p;
            b.Pressed += () => { _page = page; _message.Text = ""; Fill(); };
            _tabs.AddChild(b);
        }
        if (shown.Count == 0) { _body.AddChild(Ui.Text(UiLanguage.T("You have none of these martial options."), Ui.TextStyle.Secondary)); return; }
        switch (_page)
        {
            case "sudden": Recovery(false); break;
            case "renew": Recovery(true); break;
            case "aptitude": Aptitude(); break;
            case "eternal": Eternal(); break;
            case "jpm": Jpm(); break;
        }
    }

    Label Note(string text, Color? color = null)
    {
        var l = Ui.Text(text, Ui.TextStyle.Caption, color ?? Palette.TextMuted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    // ── Sudden Recovery / Soul Renewal ──────────────────────────────────────────────────────────────────────────
    void Recovery(bool renew)
    {
        var info = O(_state, renew ? "renew" : "sudden");
        if (renew)
        {
            bool focus = B(info, "focus");
            int points = I(info, "points");
            _body.AddChild(Note(UiLanguage.T("A swift action: spend your psionic focus and power points equal to the maneuver's level to recover an expended maneuver.")));
            _body.AddChild(Ui.Text(UiLanguage.F("Psionic focus: {0}  ·  Power points: {1}", UiLanguage.T(focus ? "Yes" : "No"), points), Ui.TextStyle.Body));
        }
        else
        {
            bool used = B(info, "used");
            _body.AddChild(Note(UiLanguage.T("Once a day, a swift action: recover one expended maneuver.")));
            if (used) _body.AddChild(Ui.Text(UiLanguage.T("You have used it until you rest."), Ui.TextStyle.Body, Palette.Danger));
        }
        bool any = false;
        foreach (var cls in A(_state, "classes"))
        {
            int classId = I(cls, "class");
            var expended = A(cls, "expended").ToList();
            if (expended.Count == 0) continue;
            any = true;
            _body.AddChild(Ui.Text(ClassName(classId), Ui.TextStyle.Strong, Palette.Accent));
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            foreach (var m in expended)
            {
                int spell = I(m, "spell"), level = I(m, "level");
                string text = renew ? UiLanguage.F("{0} (costs {1})", S(m, "name"), level) : S(m, "name");
                var b = Ui.Ghost(text, () => { _message.Text = ""; _session.Request(renew ? "martial-renew" : "martial-sudden", new { @class = classId, spell }); });
                b.Name = "Recover" + spell;
                b.TooltipText = UiLanguage.F("Level {0} maneuver", level);
                b.Disabled = renew ? !B(info, "focus") || I(info, "points") < level : B(info, "used");
                flow.AddChild(b);
            }
            _body.AddChild(flow);
        }
        if (!any) _body.AddChild(Ui.Text(UiLanguage.T("No maneuver is expended."), Ui.TextStyle.Secondary));
    }

    // ── Weapon Aptitude ─────────────────────────────────────────────────────────────────────────────────────────
    int _from = -1, _to = -1;

    void Aptitude()
    {
        var info = O(_state, "aptitude");
        bool used = B(info, "used"), fighting = B(info, "inCombat");
        _body.AddChild(Note(UiLanguage.T("Once between rests and out of combat: move your Weapon Focus, Weapon Specialization, Improved Critical, their epic forms and Weapon of Choice from one weapon to another you carry and are proficient with.")));
        if (used) _body.AddChild(Ui.Text(UiLanguage.T("You have used it until you rest."), Ui.TextStyle.Body, Palette.Danger));
        else if (fighting) _body.AddChild(Ui.Text(UiLanguage.T("Not while fighting."), Ui.TextStyle.Body, Palette.Danger));
        var columns = Ui.HBox(Palette.Space4);
        var left = Ui.VBox(Palette.Space1); left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var right = Ui.VBox(Palette.Space1); right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.AddChild(Ui.Text(UiLanguage.T("From (its feats)"), Ui.TextStyle.Strong, Palette.Accent));
        right.AddChild(Ui.Text(UiLanguage.T("To (a weapon you carry)"), Ui.TextStyle.Strong, Palette.Accent));
        foreach (var wpn in A(info, "weapons"))
        {
            int bi = I(wpn, "baseItem");
            var feats = A(wpn, "feats").Select(f => FeatName(I(f, "feat"))).ToList();
            var b = new Button { ToggleMode = true, ButtonPressed = _from == bi, Alignment = HorizontalAlignment.Left, Text = S(wpn, "name"), Name = "From" + bi };
            b.TooltipText = string.Join("\n", feats);
            b.Pressed += () => { _from = bi; Fill(); };
            left.AddChild(b);
            if (feats.Count > 0) left.AddChild(Note(string.Join(UiLanguage.T(", "), feats)));
        }
        foreach (var wpn in A(info, "carried"))
        {
            int bi = I(wpn, "baseItem");
            var b = new Button { ToggleMode = true, ButtonPressed = _to == bi, Alignment = HorizontalAlignment.Left, Text = S(wpn, "name"), Name = "To" + bi };
            b.Pressed += () => { _to = bi; Fill(); };
            right.AddChild(b);
        }
        columns.AddChild(left);
        columns.AddChild(right);
        _body.AddChild(columns);
        // Every weapon in 3D (the user, 12-07): the one picked (the target first), or else the first listed.
        int shown = _to >= 0 ? _to : _from >= 0 ? _from : A(info, "weapons").Concat(A(info, "carried")).Select(x => I(x, "baseItem")).DefaultIfEmpty(-1).First();
        if (Stand() is { } stand) { _body.AddChild(stand); _stand!.ShowBaseItem(shown); }
        var go = Ui.Primary(UiLanguage.T("Move the feats"), () => { _message.Text = ""; _session.Request("martial-aptitude", new { from = _from, to = _to }); });
        go.Name = "AptitudeGo";
        go.Disabled = used || fighting || _from < 0 || _to < 0 || _from == _to;
        var row = Ui.HBox(); row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }); row.AddChild(go);
        _body.AddChild(row);
    }

    DM.DmBlueprintPreview? _stand;
    PanelContainer? _standBox;

    /// <summary>The display stand (made once the content is loaded); re-parented onto the page being drawn.</summary>
    Control? Stand()
    {
        if (_stand == null && _session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 170), Name = "MartialStand" };
            _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, Palette.AccentDim with { A = 0.5f }, 1, 2));
            _standBox.AddChild(_stand);
        }
        _standBox?.GetParent()?.RemoveChild(_standBox);
        return _standBox;
    }

    // ── Eternal Training ────────────────────────────────────────────────────────────────────────────────────────
    bool _lendPage;

    void Eternal()
    {
        var info = O(_state, "eternal");
        int left = I(info, "usesLeft"), bonus = I(info, "bonus"), lent = I(info, "lent");
        bool encounter = B(info, "encounterUsed");
        _body.AddChild(Ui.Text(UiLanguage.F("Uses left today: {0}", left) + (encounter ? "  ·  " + UiLanguage.T("Used this encounter") : ""), Ui.TextStyle.Body));
        if (lent != 0) _body.AddChild(Note(UiLanguage.T("A maneuver is lent to you until the encounter ends."), Palette.Accent));
        var tabs = Ui.HBox(Palette.Space1);
        var a = new Button { ToggleMode = true, ButtonPressed = !_lendPage, Text = UiLanguage.F("Insight against a race (+{0})", bonus), Name = "EternalRace" };
        a.Pressed += () => { _lendPage = false; Fill(); };
        var b = new Button { ToggleMode = true, ButtonPressed = _lendPage, Text = UiLanguage.T("Borrow a maneuver"), Name = "EternalLend" };
        b.Pressed += () => { _lendPage = true; Fill(); };
        tabs.AddChild(a); tabs.AddChild(b);
        _body.AddChild(tabs);
        bool can = left > 0 && !encounter;
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        if (!_lendPage)
        {
            _body.AddChild(Note(UiLanguage.F("Until the encounter ends, +{0} insight on attack and damage rolls against creatures of the race chosen.", bonus)));
            foreach (var r in A(info, "races"))
            {
                int race = I(r, "race");
                var x = Ui.Ghost(S(r, "name"), () => { _message.Text = ""; _session.Request("martial-eternal", new { race }); });
                x.Disabled = !can; x.Name = "Race" + race;
                flow.AddChild(x);
            }
        }
        else
        {
            _body.AddChild(Note(UiLanguage.T("A Devoted Spirit or Iron Heart maneuver you qualify for, learned and readied until the encounter ends.")));
            foreach (var m in A(info, "maneuvers").OrderBy(m => I(m, "level")))
            {
                int spell = I(m, "spell");
                var x = Ui.Ghost(UiLanguage.F("{0} ({1})", S(m, "name"), I(m, "level")), () => { _message.Text = ""; _session.Request("martial-eternal", new { spell }); });
                x.Disabled = !can; x.Name = "Lend" + spell;
                flow.AddChild(x);
            }
        }
        _body.AddChild(flow);
    }

    // ── Jade Phoenix Mage ───────────────────────────────────────────────────────────────────────────────────────
    void Jpm()
    {
        var info = O(_state, "jpm");
        int level = I(info, "level");
        bool mystic = B(info, "mystic"), firebird = B(info, "firebird"), ready = I(info, "wrathReady") != 0;
        var abilities = new (string Key, string Name, int Level, bool Ok, string Tip)[]
        {
            ("wrath", "Arcane Wrath", 1, true, "A swift action: your next strike gets +4, and on a hit deals d10 per level of the spell burnt."),
            ("mystic", "Mystic Phoenix Augmentation", 2, mystic, "Damage reduction 2 per level of the spell burnt / evil (at most 10). Your stance must have changed into the Mystic Phoenix."),
            ("firebird", "Firebird Augmentation", 6, firebird, "For a minute, a 10-foot aura: d6 per level of the spell burnt each round, half fire and half magic, Reflex half. Your stance must have changed into the Firebird."),
        };
        if (!abilities.Any(x => x.Key == _ability)) _ability = abilities.First(x => level >= x.Level && x.Ok).Key;
        var picks = Ui.HBox(Palette.Space1);
        foreach (var x in abilities)
        {
            var b = new Button { ToggleMode = true, ButtonPressed = _ability == x.Key, Text = UiLanguage.T(x.Name), Name = "Jpm_" + x.Key };
            b.Disabled = level < x.Level || !x.Ok;
            b.TooltipText = level < x.Level ? UiLanguage.F("Jade Phoenix Mage level {0}", x.Level) : !x.Ok ? UiLanguage.T("Your stance has not changed into that form.") : UiLanguage.T(x.Tip);
            string key = x.Key;
            b.Pressed += () => { _ability = key; Fill(); };
            picks.AddChild(b);
        }
        _body.AddChild(picks);
        var chosen = abilities.First(x => x.Key == _ability);
        _body.AddChild(Note(UiLanguage.T(chosen.Tip)));
        if (_ability == "wrath" && ready) _body.AddChild(Note(UiLanguage.T("Arcane Wrath is ready on your next strike."), Palette.Accent));
        _body.AddChild(Ui.Text(UiLanguage.T("Burn a prepared spell or spell slot"), Ui.TextStyle.Strong, Palette.Accent));
        bool any = false;
        foreach (var group in A(info, "fuel").GroupBy(f => I(f, "class")))
        {
            _body.AddChild(Ui.Text(ClassName(group.Key), Ui.TextStyle.Body));
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            foreach (var f in group.OrderBy(f => I(f, "level")))
            {
                int cls = group.Key, lv = I(f, "level"), count = I(f, "count");
                if (count <= 0) continue;
                any = true;
                string ability = _ability;
                var b = Ui.Ghost(UiLanguage.F("Circle {0} ×{1}", lv, count), () => { _message.Text = ""; _session.Request("martial-jpm", new { ability, @class = cls, level = lv }); });
                b.Name = $"Burn{cls}_{lv}";
                b.Disabled = level < chosen.Level || !chosen.Ok;
                flow.AddChild(b);
            }
            _body.AddChild(flow);
        }
        if (!any) _body.AddChild(Ui.Text(UiLanguage.T("You have no arcane spell or slot left to burn."), Ui.TextStyle.Secondary));
    }

    string ClassName(int cls)
    {
        var res = _session.Content?.Resources;
        if (res == null) return cls.ToString();
        string strref = res.TwoDA("classes").Get(cls, "Name");
        return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } name ? name : res.TwoDA("classes").Get(cls, "Label");
    }

    string FeatName(int feat)
    {
        var res = _session.Content?.Resources;
        if (res == null) return feat.ToString();
        string strref = res.TwoDA("feat").Get(feat, "FEAT");
        return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } name ? name : res.TwoDA("feat").Get(feat, "LABEL");
    }
}
