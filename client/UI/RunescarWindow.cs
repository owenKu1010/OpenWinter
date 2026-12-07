using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The runescar window, ours through and through (A4, 專案資料/暫存/A4-符痕窗協定.md; server ForkRunescars and
/// ForkRunescarPanel, system RUNESCARS, tabletop only). Seven places on the body with the scar each carries (set it off
/// from here, choosing the form or the weapon it needs), a scribing card (place, spell level, spell, caster level, with
/// what it costs: 5 × level × caster level gold, a 25th of that in experience, level d6 damage, an hour), and the saved
/// set (save, scribe what is missing, clear). While the server plays RUNESCARS, PRC8's scribing window is shut as it opens
/// and the class buttons open this one; otherwise PRC8's stays (drawn as ours, <see cref="PrcRunescarWindow"/>).
/// </summary>
public partial class RunescarWindow : UiTheme.Window
{
    public const string PanelKind = "runescar-panel", StateKind = "runescar-state", ResultKind = "runescar-result";

    /// <summary>The server's last word on whether the engine's runescars are in play for the character (null: not heard).</summary>
    public static bool? Native { get; private set; }
    public static RunescarWindow? Instance { get; private set; }

    public sealed record Form(int Spell, string Name);
    public sealed record Place(int Number, string Name, int Spell, string SpellName, int CasterLevel, List<Form> Forms, bool Weapon, int PresetSpell, string PresetName, int PresetCasterLevel);
    public sealed record Tier(int Number, int PerDay, int Left, bool WisdomOk, int MinCasterLevel, int MaxCasterLevel, List<Form> Spells)
    {
        public bool Open => PerDay > 0 && MaxCasterLevel >= MinCasterLevel;
    }
    public sealed record Weapon(uint Item, string Name, bool Equipped, string Resref = "");
    public sealed record State(bool Enabled, int Level, int Gold, int XpSpare, List<Place> Places, List<Tier> Tiers)
    {
        /// <summary>The weapons carried a weapon scar can go into (A4 45f9a624; none from an older server: the main hand).</summary>
        public List<Weapon> Weapons { get; init; } = [];
    }

    ClientSession _session = null!;
    State? _state;
    bool _asked;
    VBoxContainer _places = null!, _scribe = null!, _standBox = null!;
    DM.DmBlueprintPreview? _stand;
    Label _purse = null!, _message = null!;
    int _place = -1, _tier = -1, _spell = -1, _casterLevel;

    static readonly Color Ink = new("d9b48a"), Scar = new("c0503a"), ScarDim = new("6e3a30");

    public static RunescarWindow Create(ClientSession session)
    {
        var w = Create<RunescarWindow>(UiLanguage.T("Runescars"), new Vector2(820, 560), "magic");
        w._session = session;
        w.MinSize = new Vector2(680, 420);
        w.MaxSize = new Vector2(1400, 1200);
        w.AddResizeHandle();
        w._purse = Ui.Text("", Ui.TextStyle.Secondary);
        w.Body.AddChild(w._purse);
        var columns = Ui.HBox(Palette.Space4);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        w.Body.AddChild(columns);
        var left = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        left.SizeFlagsStretchRatio = 1.2f;
        w._places = Ui.VBox(Palette.Space2);
        w._places.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.AddChild(w._places);
        var leftSide = Ui.VBox(Palette.Space2);
        leftSide.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        leftSide.SizeFlagsStretchRatio = 1.2f;
        leftSide.AddChild(left);
        // the weapon a weapon scar goes into, in 3D (J4 746: runescar-state weapons[].resref)
        w._standBox = Ui.VBox(0);
        w._standBox.CustomMinimumSize = new Vector2(0, 200);
        w._standBox.Visible = false;
        leftSide.AddChild(w._standBox);
        columns.AddChild(leftSide);
        columns.AddChild(new ColorRect { Color = Palette.AccentDim with { A = 0.45f }, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore });
        w._scribe = Ui.VBox(Palette.Space2);
        w._scribe.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columns.AddChild(w._scribe);
        w._message = Ui.Text("", Ui.TextStyle.Body, Palette.Danger);
        w._message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._message);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>The class buttons' "Scribe a runescar": ours while the server plays RUNESCARS, else PRC8's window.</summary>
    public static void OpenFor(ClientSession session)
    {
        if (Native == true && Instance != null) { session.Request("status-act", new { act = "runescar-open", id = "runescar/open" }); return; }
        session.Request("prc-window", new { name = "runescar" });
    }

    /// <summary>PRC8's scribing window opening (NuiManager.ReplacedWith): shut and ours instead while RUNESCARS is on.</summary>
    public static bool ReplacesPrc(ClientSession session)
    {
        if (Native != true || Instance == null) return false;
        session.Request("status-act", new { act = "runescar-open", id = "runescar/open" });
        return true;
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "abilities" when !_asked && m.Subject == _session.ControlledId && m.Json.Contains("\"runescar\""):
                // Whether the engine's runescars are in play (an older server leaves Native unheard: PRC8's window).
                _asked = true;
                _session.Request("runescar-state");
                break;
            case PanelKind:
                _message.Text = "";
                Visible = true;
                WindowStack.Activate(this);
                break;
            case StateKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                _state = Parse(doc.RootElement);
                Native = _state.Enabled;
                if (!_state.Enabled) { Visible = false; return; }
                Fill();
                break;
            }
            case ResultKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                int code = r.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;
                string op = r.TryGetProperty("op", out var o) ? o.GetString() ?? "" : "";
                string text = r.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                _message.AddThemeColorOverride("font_color", code == 0 ? Palette.Accent : Palette.Danger);
                _message.Text = code != 0 ? UiLanguage.T(text) : UiLanguage.T(op switch
                {
                    "scribe" => "The runescar is cut. It took an hour.",
                    "use" => "The runescar is released as your next action.",
                    "release" => "The runescar is released and fades from your skin.",
                    "preset-save" => "These seven places are saved as your set.",
                    "preset-scribe" => "Your set is scribed.",
                    "preset-clear" => "Your saved set is cleared.",
                    _ => "",
                });
                if (op == "scribe" && code == 0) { _place = -1; _spell = -1; }
                break;
            }
        }
    }

    public static State Parse(JsonElement e)
    {
        static int I(JsonElement o, string k, int d = 0) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : d;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        static List<T> L<T>(JsonElement o, string k, Func<JsonElement, T> f) =>
            o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(f).ToList() : [];
        static Form F(JsonElement x) => new(I(x, "spell", -1), S(x, "name"));
        return new State(B(e, "enabled"), I(e, "level"), I(e, "gold"), I(e, "xpSpare"),
            L(e, "places", p => new Place(I(p, "place"), S(p, "name"), I(p, "spell", -1), S(p, "spellName"), I(p, "casterLevel"), L(p, "forms", F),
                B(p, "weapon"), I(p, "presetSpell", -1), S(p, "presetName"), I(p, "presetCasterLevel"))),
            L(e, "tiers", t => new Tier(I(t, "tier"), I(t, "perDay"), I(t, "left"), B(t, "wisdomOk"), I(t, "minCasterLevel"), I(t, "maxCasterLevel"), L(t, "spells", F))))
        {
            Weapons = L(e, "weapons", x => new Weapon(x.TryGetProperty("item", out var it) && it.TryGetUInt32(out var id) ? id : 0, S(x, "name"), B(x, "equipped"), S(x, "resref"))),
        };
    }

    /// <summary>What a scar of this spell level and caster level costs (Unapproachable East): gold, experience, d6 of damage.</summary>
    public static (int Gold, int Xp, int Dice) Cost(int tier, int casterLevel)
    {
        int gold = 5 * tier * casterLevel;
        return (gold, gold / 25, tier);
    }

    void Fill()
    {
        if (_state is not { } s) return;
        _purse.Text = UiLanguage.F("Runescarred berserker level {0}  ·  {1} gold  ·  {2} experience to spare", s.Level, s.Gold, s.XpSpare);
        FillPlaces(s);
        FillScribe(s);
    }

    /// <summary>The weapon on the stand; none (or one without a blueprint) hides it.</summary>
    void ShowWeapon(Weapon? w)
    {
        if (w == null || w.Resref.Length == 0) { _standBox.Visible = false; return; }
        if (_stand == null && _session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _stand.SizeFlagsVertical = SizeFlags.ExpandFill;
            _standBox.AddChild(_stand);
        }
        if (_stand == null) return;
        _standBox.Visible = true;
        _stand.ShowItem(w.Resref);
    }

    // ── the seven places ─────────────────────────────────────────────────────────────────────────────────────────
    void FillPlaces(State s)
    {
        foreach (var c in _places.GetChildren()) c.QueueFree();
        bool shown = false;
        _places.AddChild(Ui.Text(UiLanguage.T("Your runescars"), Ui.TextStyle.Strong, Palette.Accent));
        foreach (var p in s.Places)
        {
            var card = new PanelContainer { Name = "Place" + p.Number };
            bool carries = p.Spell >= 0;
            card.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), 6, carries ? Scar with { A = 0.7f } : new Color(1, 1, 1, 0.12f), 1, 10, 6));
            var row = Ui.HBox(Palette.Space2);
            var mark = new ColorRect { Color = carries ? Scar : ScarDim with { A = 0.4f }, CustomMinimumSize = new Vector2(4, 0), MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(mark);
            var text = Ui.VBox(0);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.AddChild(Ui.Text(UiLanguage.T(p.Name), Ui.TextStyle.Caption, Ink));
            text.AddChild(Ui.Text(carries ? UiLanguage.F("{0} (caster level {1})", p.SpellName, p.CasterLevel) : UiLanguage.T("No runescar"), carries ? Ui.TextStyle.Body : Ui.TextStyle.Secondary));
            if (p.PresetSpell >= 0 && (!carries || p.PresetSpell != p.Spell))
                text.AddChild(Ui.Text(UiLanguage.F("Set: {0} (caster level {1})", p.PresetName, p.PresetCasterLevel), Ui.TextStyle.Caption, Palette.TextMuted));
            row.AddChild(text);
            if (carries)
            {
                OptionButton? form = null;
                if (p.Forms.Count > 0)
                {
                    form = new OptionButton { Name = "Form" + p.Number };
                    foreach (var f in p.Forms) form.AddItem(f.Name);
                    form.TooltipText = UiLanguage.T("Choose which form of the spell the runescar releases.");
                    row.AddChild(form);
                }
                OptionButton? weapon = null;
                var weapons = s.Weapons;
                if (p.Weapon && weapons.Count > 0)
                {
                    weapon = new OptionButton { Name = "Weapon" + p.Number };
                    foreach (var x in weapons) weapon.AddItem(x.Equipped ? UiLanguage.F("{0} (wielded)", x.Name) : x.Name);
                    weapon.Selected = Math.Max(0, weapons.FindIndex(x => x.Equipped));
                    weapon.TooltipText = UiLanguage.T("The weapon the runescar goes into.");
                    var list = weapons;
                    weapon.ItemSelected += i => ShowWeapon(i >= 0 && i < list.Count ? list[(int)i] : null);
                    if (!shown) { shown = true; ShowWeapon(weapons[weapon.Selected]); }
                    row.AddChild(weapon);
                }
                int place = p.Number;
                var forms = p.Forms;
                var use = Ui.Ghost(UiLanguage.T("Release"), () =>
                {
                    _message.Text = "";
                    int pick = form != null && form.Selected >= 0 && form.Selected < forms.Count ? forms[form.Selected].Spell : 0;
                    uint item = weapon != null && weapon.Selected >= 0 && weapon.Selected < weapons.Count ? weapons[weapon.Selected].Item : 0;
                    _session.Request("runescar-use", new { place, form = pick, item });
                });
                use.TooltipText = UiLanguage.T(p.Weapon ? "A standard action. It goes into the weapon chosen (the main hand if none)." : "A standard action, as from the radial menu.");
                use.Name = "Release" + p.Number;
                row.AddChild(use);
            }
            else
            {
                int place = p.Number;
                var pick = Ui.Ghost(UiLanguage.T("Scribe here"), () => { _place = place; FillScribe(s); });
                pick.Name = "ScribeAt" + p.Number;
                row.AddChild(pick);
            }
            card.AddChild(row);
            _places.AddChild(card);
        }
        if (!shown) _standBox.Visible = false;
        var presets = Ui.HBox(Palette.Space2);
        presets.AddChild(Ui.Text(UiLanguage.T("Saved set"), Ui.TextStyle.Caption, Palette.TextMuted));
        presets.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var save = Ui.Ghost(UiLanguage.T("Save these"), () => _session.Request("runescar-preset", new { op = "save" }));
        save.TooltipText = UiLanguage.T("Remember the seven places as they are now.");
        presets.AddChild(save);
        var again = Ui.Ghost(UiLanguage.T("Scribe the set"), () => _session.Request("runescar-preset", new { op = "scribe" }));
        again.TooltipText = UiLanguage.T("Scribe the saved set on the empty places, stopping at the first that can't be scribed.");
        again.Disabled = !s.Places.Any(p => p.Spell < 0 && p.PresetSpell >= 0);
        presets.AddChild(again);
        presets.AddChild(Ui.Ghost(UiLanguage.T("Clear"), () => _session.Request("runescar-preset", new { op = "clear" })));
        _places.AddChild(presets);
    }

    // ── scribing ─────────────────────────────────────────────────────────────────────────────────────────────────
    void FillScribe(State s)
    {
        foreach (var c in _scribe.GetChildren()) c.QueueFree();
        _scribe.AddChild(Ui.Text(UiLanguage.T("Scribe a runescar"), Ui.TextStyle.Strong, Palette.Accent));
        var empty = s.Places.Where(p => p.Spell < 0).ToList();
        if (empty.Count == 0) { _scribe.AddChild(Ui.Text(UiLanguage.T("Every place carries a runescar."), Ui.TextStyle.Secondary)); return; }
        if (!empty.Any(p => p.Number == _place)) _place = empty[0].Number;

        var placeRow = Ui.HBox(Palette.Space2);
        placeRow.AddChild(Label("Place"));
        var place = new OptionButton { Name = "ScribePlace", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var p in empty) place.AddItem(UiLanguage.T(p.Name), p.Number);
        place.Selected = empty.FindIndex(p => p.Number == _place);
        place.ItemSelected += i => { _place = place.GetItemId((int)i); };
        placeRow.AddChild(place);
        _scribe.AddChild(placeRow);

        // Spell levels: what each allows today.
        var tiers = new HFlowContainer();
        tiers.AddThemeConstantOverride("h_separation", 6);
        tiers.AddThemeConstantOverride("v_separation", 6);
        if (_tier < 0 || !s.Tiers.Any(t => t.Number == _tier && t.Open)) _tier = s.Tiers.FirstOrDefault(t => t.Open && t.Left > 0)?.Number ?? s.Tiers.FirstOrDefault(t => t.Open)?.Number ?? -1;
        foreach (var t in s.Tiers)
        {
            var b = new Button { ToggleMode = true, ButtonPressed = t.Number == _tier, Text = UiLanguage.F("Circle {0}", t.Number) + (t.Open ? $"  {t.Left}/{t.PerDay}" : ""), Name = "Tier" + t.Number };
            b.Disabled = !t.Open;
            b.TooltipText = !t.Open ? UiLanguage.T("You can't scribe runescars of that spell level yet.")
                : !t.WisdomOk ? UiLanguage.T("Your Wisdom is too low for that spell level.")
                : t.Left <= 0 ? UiLanguage.T("You have no runescar of that spell level left to scribe until you rest.")
                : UiLanguage.F("{0} left today", t.Left);
            int number = t.Number;
            b.Pressed += () => { _tier = number; _spell = -1; FillScribe(s); };
            tiers.AddChild(b);
        }
        _scribe.AddChild(tiers);
        if (s.Tiers.FirstOrDefault(t => t.Number == _tier) is not { } tier)
        {
            _scribe.AddChild(Ui.Text(UiLanguage.T("You can't scribe runescars of any spell level yet."), Ui.TextStyle.Secondary));
            return;
        }

        var spellRow = Ui.HBox(Palette.Space2);
        spellRow.AddChild(Label("Spell"));
        var spell = new OptionButton { Name = "ScribeSpell", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var f in tier.Spells) spell.AddItem(f.Name, f.Spell);
        if (!tier.Spells.Any(f => f.Spell == _spell)) _spell = tier.Spells.FirstOrDefault()?.Spell ?? -1;
        spell.Selected = tier.Spells.FindIndex(f => f.Spell == _spell);
        spell.ItemSelected += i => { _spell = spell.GetItemId((int)i); };
        spellRow.AddChild(spell);
        _scribe.AddChild(spellRow);

        var clRow = Ui.HBox(Palette.Space2);
        clRow.AddChild(Label("Caster level"));
        _casterLevel = Math.Clamp(_casterLevel <= 0 ? tier.MinCasterLevel : _casterLevel, tier.MinCasterLevel, Math.Max(tier.MinCasterLevel, tier.MaxCasterLevel));
        var cl = new SpinBox { MinValue = tier.MinCasterLevel, MaxValue = Math.Max(tier.MinCasterLevel, tier.MaxCasterLevel), Value = _casterLevel, Name = "ScribeCasterLevel" };
        clRow.AddChild(cl);
        var range = Ui.Text(UiLanguage.F("({0}–{1})", tier.MinCasterLevel, tier.MaxCasterLevel), Ui.TextStyle.Caption, Palette.TextMuted);
        clRow.AddChild(range);
        _scribe.AddChild(clRow);

        var cost = Ui.Text("", Ui.TextStyle.Body, Ink);
        cost.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _scribe.AddChild(cost);
        var go = Ui.Primary(UiLanguage.T("Scribe"), () =>
        {
            _message.Text = "";
            _session.Request("runescar-scribe", new { place = _place, spell = _spell, casterLevel = _casterLevel });
        });
        go.Name = "ScribeGo";
        void Price()
        {
            var (gold, xp, dice) = Cost(tier.Number, _casterLevel);
            cost.Text = UiLanguage.F("Costs {0} gold and {1} experience, deals {2}d6 damage to you, and takes an hour (alone, the calendar moves on an hour).", gold, xp, dice);
            go.Disabled = _spell < 0 || tier.Left <= 0 || !tier.WisdomOk || gold > s.Gold || xp > s.XpSpare;
            go.TooltipText = gold > s.Gold ? UiLanguage.T("You don't have the gold for the materials.")
                : xp > s.XpSpare ? UiLanguage.T("Scribing it would cost you a level.") : "";
        }
        cl.ValueChanged += v => { _casterLevel = (int)v; Price(); };
        Price();
        var buttons = Ui.HBox(Palette.Space2);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        buttons.AddChild(go);
        _scribe.AddChild(buttons);
    }

    static Label Label(string text)
    {
        var l = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(96, 0);
        return l;
    }
}
