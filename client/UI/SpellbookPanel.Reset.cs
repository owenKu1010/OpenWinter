using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The handbook's "wipe the PRC spellbook" (card 12) as the spellbook's own reset (P, 暫存/p-card12/協定.md; request 682):
/// a button on the class line clears that one class's known spells (or the prepared list) after a preview and a second
/// yes; a spontaneous caster then picks again, now or later ("spellbook-reset" {class, action:"offer"/"learn"}). Out of
/// combat only; no limit; both rule sides. The button shows once the server answered (a server without 682 never does).
/// </summary>
public partial class SpellbookPanel
{
    public const string ResetRequest = "spellbook-reset";
    /// <summary>The server answers spellbook-reset (learned from its first answer).</summary>
    public static bool ResetNative { get; private set; }
    bool _resetAsked;
    SpellResetPicker? _resetPicker;

    /// <summary>Once, with the first spellbook: ask for class -1's offer, which only a server with the reset answers.</summary>
    void ProbeReset()
    {
        if (_resetAsked || ResetNative) return;
        _resetAsked = true;
        Session.Request(ResetRequest, new { @class = -1, action = "offer" });
    }

    /// <summary>The reset's answers; true when the message was one.</summary>
    bool OnResetNotify(NotifyMessage m)
    {
        if (m.Kind is not ("spellbook-reset-result" or "spellbook-reset-offer")) return false;
        bool first = !ResetNative;
        ResetNative = true;
        using var doc = JsonDocument.Parse(m.Json);
        var r = doc.RootElement;
        int cls = r.TryGetProperty("class", out var c) && c.TryGetInt32(out int ci) ? ci : -1;
        if (m.Kind == "spellbook-reset-result")
        {
            int code = r.TryGetProperty("code", out var k) && k.TryGetInt32(out int kc) ? kc : 0;
            // J2: a refused learn answers only code 2; say so, and ask what is still owed.
            bool learning = _resetPicker != null && IsInstanceValid(_resetPicker) && _resetPicker.Learning && _resetPicker.Class == cls;
            if (learning) _resetPicker!.Learning = false;
            _hint.Text = UiLanguage.T(learning && code == 2 ? "Those spells don't fit what this class is owed." : ResetResultText(code));
            if (learning && code == 2) Session.Request(ResetRequest, new { @class = cls, action = "offer" });
            _hint.AddThemeColorOverride("font_color", code == 0 ? Palette.Success : Palette.Danger);
            if (code == 0 && cls >= 0) Session.Request(ResetRequest, new { @class = cls, action = "offer" });
        }
        else if (cls >= 0)
        {
            var offer = SpellResetPicker.Parse(r);
            if (_resetPicker != null && IsInstanceValid(_resetPicker)) _resetPicker.Learning = false;
            if (offer.Levels.Count > 0 || offer.Advanced.Count > 0)
            {
                if (_resetPicker == null || !IsInstanceValid(_resetPicker))
                {
                    _resetPicker = SpellResetPicker.Create(Session);
                    (GetParent() ?? this).AddChild(_resetPicker);
                }
                _resetPicker.Show(cls, ClassName(cls), offer);
            }
            else
            {
                if (_resetPicker != null && IsInstanceValid(_resetPicker) && _resetPicker.Class == cls) _resetPicker.Done();
                _hint.Text = UiLanguage.T("No spells are owed to this class.");
                _hint.AddThemeColorOverride("font_color", Palette.TextSecondary);
            }
        }
        if (first) Render();
        return true;
    }

    public static string ResetResultText(int code) => code switch
    {
        0 => "The spellbook was reset.",
        1 => "Not during a fight.",
        2 => "This class has no spellbook to reset.",
        _ => "Busy: try again in a moment.",
    };

    string ClassName(int classId)
    {
        if (_doc == null) return "";
        foreach (var cl in _doc.RootElement.GetProperty("classes").EnumerateArray())
            if (I(cl, "class") == classId) return NwnText.Strip(S(cl, "name"));
        return "";
    }

    /// <summary>The class line's reset button (spellcasting classes; the server says which it can reset).</summary>
    void ResetButton(JsonElement cls, int classId, bool memorizes)
    {
        if (!ResetNative) return;
        var known = new List<string>();
        foreach (var l in cls.GetProperty("levels").EnumerateArray())
        {
            int n = l.TryGetProperty("spells", out var sp) && sp.ValueKind == JsonValueKind.Array ? sp.GetArrayLength() : 0;
            if (n > 0) known.Add(UiLanguage.F("{0}: {1}", I(l, "level") == 0 ? UiLanguage.T("Cantrips") : Ordinal(I(l, "level")), n));
        }
        string name = NwnText.Strip(S(cls, "name"));
        var b = Ui.Ghost(UiLanguage.T("Reset spellbook"), () =>
        {
            string what = UiLanguage.T(memorizes
                ? "This clears the spells prepared for this class. Spells copied or learned stay, and so do today's uses."
                : "This clears the spells this class knows; you then choose them again (now, or later from this button or at your next level). Today's uses stay.");
            string list = known.Count > 0 ? "\n\n" + string.Join("　", known) : "";
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.F("Reset {0}'s spellbook?", name), what + list, UiLanguage.T("Continue"), () =>
                Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Reset for good?"), UiLanguage.T("This cannot be undone."), UiLanguage.T("Reset"),
                    () => Session.Request(ResetRequest, new { @class = classId }), danger: true), danger: true);
        });
        b.Name = "ResetSpellbook";
        b.TooltipText = UiLanguage.T("Clear this class's spells and choose them again (out of combat).");
        var pick = Ui.Ghost(UiLanguage.T("Choose spells"), () => Session.Request(ResetRequest, new { @class = classId, action = "offer" }));
        pick.Name = "ResetChoose";
        pick.TooltipText = UiLanguage.T("Choose the spells still owed after a reset.");
        _classInfo.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (!memorizes) _classInfo.AddChild(pick);
        _classInfo.AddChild(b);
    }
}

/// <summary>The spells to choose again after a reset: each circle's count and choices, and the advanced learning ones.</summary>
public partial class SpellResetPicker : UiTheme.Window
{
    public sealed record Circle(int Level, int Count, IReadOnlyList<int> Choices);
    public sealed record Offer(IReadOnlyList<Circle> Levels, IReadOnlyList<Circle> Advanced);

    ClientSession _session = null!;
    public int Class { get; private set; } = -1;
    /// <summary>A learn was sent and not answered yet.</summary>
    public bool Learning { get; set; }
    Offer _offer = new([], []);
    readonly HashSet<(int Level, int Spell)> _picked = [];
    VBoxContainer _rows = null!;
    Label _note = null!;
    Button _learn = null!;

    public static Offer Parse(JsonElement r)
    {
        static int I(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : 0;
        static List<int> Ids(JsonElement e) => e.TryGetProperty("choices", out var c) && c.ValueKind == JsonValueKind.Array
            ? c.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32()).ToList() : [];
        var levels = new List<Circle>();
        if (r.TryGetProperty("levels", out var ls) && ls.ValueKind == JsonValueKind.Array)
            foreach (var l in ls.EnumerateArray())
                if (I(l, "count") > 0) levels.Add(new Circle(I(l, "level"), I(l, "count"), Ids(l)));
        var adv = new List<Circle>();
        if (r.TryGetProperty("advanced", out var a) && a.ValueKind == JsonValueKind.Object && I(a, "count") > 0)
            adv.Add(new Circle(-1, I(a, "count"), Ids(a)));
        return new Offer(levels, adv);
    }

    public static SpellResetPicker Create(ClientSession session)
    {
        var w = Create<SpellResetPicker>(UiLanguage.T("Choose spells again"), new Vector2(560, 560), "magic");
        w._session = session;
        w.MinSize = new Vector2(440, 320);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();
        w._note = Ui.Text("", Ui.TextStyle.Secondary);
        w._note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._note);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space2);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        w.Body.AddChild(scroll);
        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        bottom.AddChild(Ui.Ghost(UiLanguage.T("Later"), () => w.Close()));
        w._learn = Ui.Primary(UiLanguage.T("Learn these"), w.Learn);
        w._learn.Name = "ResetLearn";
        bottom.AddChild(w._learn);
        w.Body.AddChild(bottom);
        w.Visible = false;
        return w;
    }

    public void Show(int cls, string className, Offer offer)
    {
        Class = cls;
        _offer = offer;
        _picked.RemoveWhere(p => !offer.Levels.Concat(offer.Advanced).Any(c => c.Level == p.Level && c.Choices.Contains(p.Spell)));
        _note.Text = UiLanguage.F("{0}: choose the spells you know again. What you leave now stays owed: this window, the spellbook's button or your next level offers it again.", className);
        Fill();
        Visible = true;
        WindowStack.Activate(this);
    }

    public void Done() { _picked.Clear(); Visible = false; }

    void Learn()
    {
        if (_picked.Count == 0) return;
        Learning = true;
        _session.Request(SpellbookPanel.ResetRequest, new { @class = Class, action = "learn", spells = _picked.Select(p => p.Spell).Distinct().ToArray() });
        _picked.Clear();
    }

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        foreach (var circle in _offer.Levels.Concat(_offer.Advanced))
        {
            int have = _picked.Count(p => p.Level == circle.Level);
            string title = circle.Level < 0 ? UiLanguage.T("Advanced learning")
                : circle.Level == 0 ? UiLanguage.T("Cantrips") : UiLanguage.F("Level {0}", circle.Level);
            _rows.AddChild(Ui.Text(UiLanguage.F("{0}: {1}/{2}", title, have, circle.Count), Ui.TextStyle.Strong, have == circle.Count ? Palette.Success : Palette.Magic));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            foreach (int spell in circle.Choices.OrderBy(SpellName, StringComparer.CurrentCulture))
            {
                var key = (circle.Level, spell);
                bool on = _picked.Contains(key);
                var b = new Button { Text = SpellName(spell), ToggleMode = true, ButtonPressed = on, Disabled = !on && have >= circle.Count, FocusMode = FocusModeEnum.None, Name = $"Pick{circle.Level}_{spell}" };
                if (SpellIcon(spell) is { } icon) { b.Icon = icon; b.ExpandIcon = false; b.AddThemeConstantOverride("icon_max_width", 22); }
                b.Toggled += t => { if (t) _picked.Add(key); else _picked.Remove(key); Fill(); };
                flow.AddChild(b);
            }
            _rows.AddChild(flow);
        }
        _learn.Disabled = _picked.Count == 0;
    }

    string SpellName(int spell)
    {
        var res = _session.Content?.Resources;
        if (res == null) return spell.ToString();
        string strref = res.TwoDA("spells").Get(spell, "Name");
        return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } name ? name : res.TwoDA("spells").Get(spell, "Label");
    }

    Texture2D? SpellIcon(int spell)
    {
        if (_session.Content is not { } content) return null;
        string icon = content.Resources.TwoDA("spells").Get(spell, "IconResRef");
        return icon.Length > 0 && icon != "****" ? content.Textures.Get(icon)?.Texture : null;
    }
}
