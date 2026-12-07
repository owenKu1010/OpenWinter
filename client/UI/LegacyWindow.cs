using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Weapons of Legacy, the handbook's card 35 done by the engine (K2 6de3692c; in place of PRC8's wol pages): every weapon
/// of wol_items.2da with its price and, for those the character can't take, why (the user: the requirements are shown to
/// everyone); the character's own legacy item and its next ritual (least, lesser, greater). legacy-open asks, legacy-take
/// {row} takes one (after a second look at its text), legacy-ritual performs the next ritual; a success sends legacy-open
/// again, a failure only a message. The same server does card 4 (identify-all), so one quiet legacy-open tells both.
/// </summary>
public partial class LegacyWindow : UiTheme.Window
{
    public sealed record Weapon(int Row, string Name, string Text, int Cost, bool Can, IReadOnlyList<string> Why, string ResRef = "");
    public sealed record RitualInfo(int Tier, int Cost, bool Can, IReadOnlyList<string> Why);
    public sealed record State(bool Enabled, int Owned, string OwnedName, RitualInfo? Ritual, IReadOnlyList<Weapon> Weapons, bool Custom = false);

    /// <summary>The server answers legacy-open (and so identify-all): learned from its first answer.</summary>
    public static bool Native { get; private set; }
    /// <summary>The last state (null until one came); the handbook hides card 35 when it says not enabled.</summary>
    public static State? Last { get; private set; }
    static bool _asked;

    ClientSession _session = null!;
    bool _wanted;
    int _selected = -1;
    VBoxContainer _own = null!, _rows = null!, _detail = null!;
    LineEdit _find = null!;
    string _search = "";

    /// <summary>Once: ask quietly, so the handbook knows whether cards 4 and 35 are the engine's.</summary>
    public static void Probe(ClientSession session)
    {
        if (_asked) return;
        _asked = true;
        session.Request("legacy-open", new { });
    }

    public static LegacyWindow Create(ClientSession session)
    {
        var w = Create<LegacyWindow>(UiLanguage.T("Weapons of Legacy"), new Vector2(820, 600), "weapon");
        w._session = session;
        w.MinSize = new Vector2(620, 380);
        w.MaxSize = new Vector2(1400, 1200);
        w.AddResizeHandle();
        w._own = Ui.VBox(Palette.Space1);
        w.Body.AddChild(w._own);
        var split = Ui.HBox(Palette.Space3);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = Ui.VBox(Palette.Space1);
        left.CustomMinimumSize = new Vector2(320, 0);
        w._find = new LineEdit { PlaceholderText = UiLanguage.T("Search"), ClearButtonEnabled = true, Name = "LegacySearch" };
        w._find.TextChanged += t => { w._search = t.Trim(); w.Fill(); };
        left.AddChild(w._find);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        left.AddChild(scroll);
        split.AddChild(left);
        var right = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._detail = Ui.VBox(Palette.Space2);
        w._detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.AddChild(w._detail);
        split.AddChild(right);
        w.Body.AddChild(split);
        w.Visible = false;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    /// <summary>The handbook's card: ask, and show the window when the answer comes.</summary>
    public void Open()
    {
        _wanted = true;
        _session.Request("legacy-open", new { });
        if (Last != null) { Fill(); Visible = true; WindowStack.Activate(this); }
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "identify-all") { Native = true; return; }
        if (m.Kind == "legacy-swap-list") { using var list = JsonDocument.Parse(m.Json); SwapListed(list.RootElement); return; }
        if (m.Kind == "legacy-transfer-list") { using var items = JsonDocument.Parse(m.Json); MoveListed(items.RootElement); return; }
        if (m.Kind != "legacy-open") return;
        using var doc = JsonDocument.Parse(m.Json);
        Native = true;
        Last = Parse(doc.RootElement);
        ReadAbilities(doc.RootElement);
        if (!_wanted && !Visible) return;
        Fill();
        if (_wanted) { _wanted = false; Visible = true; WindowStack.Activate(this); }
    }

    public static State Parse(JsonElement r)
    {
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : 0;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        static List<string> Why(JsonElement o) => o.TryGetProperty("why", out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
        RitualInfo? ritual = r.TryGetProperty("ritual", out var rt) && rt.ValueKind == JsonValueKind.Object
            ? new RitualInfo(I(rt, "tier"), I(rt, "cost"), B(rt, "can"), Why(rt)) : null;
        var weapons = new List<Weapon>();
        if (r.TryGetProperty("weapons", out var ws) && ws.ValueKind == JsonValueKind.Array)
            foreach (var x in ws.EnumerateArray())
                weapons.Add(new Weapon(I(x, "row"), S(x, "name"), S(x, "text"), I(x, "cost"), B(x, "can"), Why(x), S(x, "resref")));
        return new State(B(r, "enabled"), I(r, "owned"), S(r, "ownedName"), ritual, weapons, B(r, "custom"));
    }

    /// <summary>A reason from the server, in the player's language ("You need 5000 gold." is formatted there).</summary>
    public static string Reason(string why) =>
        Regex.Match(why, @"^You need (\d+) gold\.$") is { Success: true } g ? UiLanguage.F("You need {0} gold.", int.Parse(g.Groups[1].Value)) : UiLanguage.T(why);

    static string TierName(int tier) => tier switch { 1 => "Least ritual", 2 => "Lesser ritual", _ => "Greater ritual" };

    void Fill()
    {
        if (Last is not { } st) return;
        foreach (var c in _own.GetChildren()) c.QueueFree();
        if (!st.Enabled) _own.AddChild(Ui.Text(UiLanguage.T("Legacy weapons can't be gained in this game."), Ui.TextStyle.Secondary, Palette.Danger));
        if (st.Owned != 0)
        {
            var box = new PanelContainer();
            box.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0.1f, 0.08f, 0.04f, 0.6f), 5, Palette.Accent with { A = 0.5f }, 1, 10, 6));
            var row = Ui.HBox(Palette.Space2);
            var words = Ui.VBox(0);
            words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            words.AddChild(Ui.Text(UiLanguage.F(st.Custom ? "Your legacy item: {0}" : "Your legacy weapon: {0}", st.OwnedName), Ui.TextStyle.Strong, Palette.Accent));
            if (st.Ritual is { } rt)
            {
                words.AddChild(Ui.Text(UiLanguage.F("Next: {0}, {1} gold.", UiLanguage.T(TierName(rt.Tier)), rt.Cost), Ui.TextStyle.Caption));
                foreach (var w in rt.Why) words.AddChild(Ui.Text(Reason(w), Ui.TextStyle.Caption, Palette.Danger));
                row.AddChild(words);
                var go = Ui.Primary(UiLanguage.T("Perform the ritual"), () =>
                    Dialogs.Confirm(GetParent() ?? this, UiLanguage.T(TierName(rt.Tier)), UiLanguage.F("Pay {0} gold to perform the ritual and wake more of the weapon's powers?", rt.Cost),
                        UiLanguage.T("Perform the ritual"), () => _session.Request("legacy-ritual", new { })));
                go.Name = "LegacyRitual";
                go.Disabled = !rt.Can;
                row.AddChild(go);
            }
            else
            {
                words.AddChild(Ui.Text(UiLanguage.T("Every ritual of this weapon is done."), Ui.TextStyle.Caption, Palette.TextMuted));
                row.AddChild(words);
            }
            if (st.Custom)
            {
                var drop = Ui.Ghost(UiLanguage.T("Give up the legacy"), () =>
                    Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Give up the legacy"),
                        UiLanguage.T("Pay 1000 gold and spend 24 hours? The legacy abilities end and your personal costs come back; the rituals' prices don't."),
                        UiLanguage.T("Give up the legacy"), () => _session.Request("legacy-abandon", new { })));
                drop.Name = "LegacyAbandon";
                row.AddChild(drop);
            }
            box.AddChild(row);
            _own.AddChild(box);
        }
        FillRemains();
        FillAbilities();
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        var shown = st.Weapons.Where(x => _search.Length == 0 || x.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Can).ThenBy(x => x.Name, StringComparer.CurrentCulture).ToList();
        if (_selected < 0 || !st.Weapons.Any(x => x.Row == _selected)) _selected = shown.FirstOrDefault()?.Row ?? -1;
        foreach (var x in shown)
        {
            var b = new Button { Text = x.Name, ToggleMode = true, ButtonPressed = x.Row == _selected, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None, Name = "Legacy" + x.Row, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            if (!x.Can) b.Modulate = new Color(1, 1, 1, 0.55f);
            int row = x.Row;
            b.Pressed += () => { _selected = row; Fill(); };
            _rows.AddChild(b);
        }
        if (shown.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T("Nothing matches."), Ui.TextStyle.Secondary));
        Detail(st);
    }

    const int LongswordBase = 1;
    DM.DmBlueprintPreview? _stand;
    PanelContainer? _standBox;

    void Detail(State st)
    {
        foreach (var c in _detail.GetChildren()) { if (c == _standBox) { _detail.RemoveChild(c); continue; } c.QueueFree(); }
        if (st.Weapons.FirstOrDefault(x => x.Row == _selected) is not { } wpn) return;
        _detail.AddChild(Ui.Text(wpn.Name, Ui.TextStyle.Title));
        // Every item in 3D (the user, 12-07): the weapon's blueprint when the server names it (resref), else a longsword stands in.
        if (_session.Content is { } content)
        {
            if (_stand == null)
            {
                _stand = DM.DmBlueprintPreview.Make(content);
                _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
                _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 170), Name = "LegacyStand" };
                _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, Palette.AccentDim with { A = 0.5f }, 1, 2));
                _standBox.AddChild(_stand);
            }
            _standBox!.GetParent()?.RemoveChild(_standBox);
            _detail.AddChild(_standBox);
            if (wpn.ResRef.Length > 0) _stand.ShowItem(wpn.ResRef); else _stand.ShowBaseItem(LongswordBase);
        }
        _detail.AddChild(Ui.Text(UiLanguage.F("Price: {0} gold", wpn.Cost), Ui.TextStyle.Strong, Palette.Accent));
        foreach (var w in wpn.Why) _detail.AddChild(Ui.Text("· " + Reason(w), Ui.TextStyle.Caption, Palette.Danger));
        var take = Ui.Primary(UiLanguage.T("Take up this weapon"), () =>
            Dialogs.Confirm(GetParent() ?? this, wpn.Name, UiLanguage.F("Take up {0} for {1} gold? A character has one legacy item at most.", wpn.Name, wpn.Cost),
                UiLanguage.T("Take up this weapon"), () => _session.Request("legacy-take", new { row = wpn.Row })));
        take.Name = "LegacyTake";
        take.Disabled = !wpn.Can;
        _detail.AddChild(take);
        var text = Ui.Text(NwnText.Strip(wpn.Text), Ui.TextStyle.Reading);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.AddChild(text);
    }
}
