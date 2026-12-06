using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Classic;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The Shadowsmith's Shadow Craft (PRC8 shd_smith_craft, first step): the weapons and armours offered as things on a
/// forge rather than words. The server's "rite-choices" notify gives each choice's value (a baseitems row, or 1001-1004
/// for the armours); picking one still answers PRC8's choice. The anvil (the user's pick of two drafts, 12-04):
/// a compact rack of icons beside an anvil that shows the piece held up, its damage and critical, and a
/// Forge button.
/// </summary>
public partial class DialogPanel
{
    string _riteScript = "";
    int _riteStage;
    readonly Dictionary<int, int> _riteValues = new();
    VBoxContainer? _forge;

    void ListenForRiteChoices()
    {
        if (Session == null) return;
        Session.NotifyReceived += n =>
        {
            if (n.Kind != "rite-choices") return;
            using var doc = JsonDocument.Parse(n.Json);
            var r = doc.RootElement;
            _riteScript = r.TryGetProperty("script", out var s) ? s.GetString() ?? "" : "";
            _riteStage = r.TryGetProperty("stage", out var st) ? st.GetInt32() : 0;
            _riteValues.Clear();
            if (r.TryGetProperty("values", out var v))
                foreach (var p in v.EnumerateObject())
                    if (int.TryParse(p.Name, out var index)) _riteValues[index] = p.Value.GetInt32();
        };
    }

    bool IsForge(DialogMessage m) =>
        (_riteScript.Equals("shd_smith_craft", StringComparison.OrdinalIgnoreCase) && _riteStage == 0 || IsArmoury)
        && m.Replies.Count(r => _riteValues.ContainsKey(r.Index)) >= 3;

    /// <summary>
    /// A one-time pick of a weapon (a War or Metal domain's, a Favoured Soul's, a Fist of Raziel's, Weapon Aptitude's): the
    /// forge's rack and anvil as an armoury, the button choosing rather than forging. Their values are baseitems rows, but
    /// Weapon Aptitude's are prc_weap_items rows + 1.
    /// </summary>
    static readonly HashSet<string> Armouries = new(StringComparer.OrdinalIgnoreCase)
        { "prc_domain_war", "prc_domain_metal", "prc_favsoulweap", "prc_sanc_raziel", "tob_aptitudeconv" };

    bool IsArmoury => Armouries.Contains(_riteScript)
        && _riteStage == (_riteScript.Equals("tob_aptitudeconv", StringComparison.OrdinalIgnoreCase) ? 1 : 0);

    /// <summary>The baseitems row a choice's value names, or -1 when it is no weapon (Weapon Aptitude's "main hand").</summary>
    int BaseItemOf(int value, OpenWinter.Aurora.Formats.TwoDA table, OpenWinter.Aurora.Formats.TwoDA? aptitude)
    {
        int row = value;
        if (_riteScript.Equals("tob_aptitudeconv", StringComparison.OrdinalIgnoreCase))
            row = aptitude?.GetInt(value - 1, "BaseItemsIndex", -1) ?? -1;
        return row >= 0 && table.GetInt(row, "WeaponType", 0) > 0 ? row : -1;
    }

    readonly record struct Piece(int Index, string Name, int BaseItem, int Armour);

    /// <summary>Lays out the forge in place of the tablets; false when this step is not the forge.</summary>
    bool ShowForge(DialogMessage m, RiteTheme theme)
    {
        if (_forge == null)
        {
            _forge = Ui.VBox(10);
            _riteScroll.GetParent().AddChild(_forge);
        }
        foreach (var c in _forge.GetChildren()) { _forge.RemoveChild(c); c.QueueFree(); }
        if (!IsForge(m) || Session?.Content is not { } content)
        {
            // Not the forge: another rite's own layout (DialogPanel.Layouts.cs), else the tablets.
            bool own = ShowRiteLayout(m, theme, _forge);
            _forge.Visible = own;
            _riteScroll.Visible = !own;
            if (own && IsHandbook) PinHandbookFooter(_forge);
            return own;
        }
        _forge.Visible = true;
        _riteScroll.Visible = false;

        var pieces = new List<Piece>();
        var others = new List<(int Index, string Text)>();
        var table = content.Resources.TwoDA("baseitems");
        OpenWinter.Aurora.Formats.TwoDA? aptitude = null;
        if (IsArmoury && _riteScript.Equals("tob_aptitudeconv", StringComparison.OrdinalIgnoreCase))
            try { aptitude = content.Resources.TwoDA("prc_weap_items"); } catch (Exception) { }
        foreach (var (index, text) in m.Replies)
        {
            if (!_riteValues.TryGetValue(index, out var v)) others.Add((index, text));
            else if (IsArmoury)
            {
                if (BaseItemOf(v, table, aptitude) is var row and >= 0) pieces.Add(new Piece(index, NameOf(text), row, 0));
                else others.Add((index, text));
            }
            else pieces.Add(new Piece(index, NameOf(text), v >= 1001 ? -1 : v, v >= 1001 ? v - 1000 : 0));
        }
        if (pieces.Count == 0)
        {
            bool own = ShowRiteLayout(m, theme, _forge);
            _forge.Visible = own;
            _riteScroll.Visible = !own;
            return own;
        }
        var assets = ClassicAssets.For(content);
        BuildAnvil(pieces, table, assets, theme);
        if (others.Count > 0)
        {
            var row = Ui.HBox(8);
            row.Alignment = BoxContainer.AlignmentMode.End;
            foreach (var (index, text) in others)
            {
                int choice = index;
                row.AddChild(Ui.Ghost(UiLanguage.T(ParseReply(text).Text), () => Reply?.Invoke(choice)));
            }
            _forge.AddChild(row);
        }
        return true;
    }

    string NameOf(string raw) => ChatPhrases.Dialog(ParseReply(raw).Text, UiLanguage.T);

    /// <summary>Where a piece hangs on the rack: by its family (baseitems ItemClass), armour last.</summary>
    static int GroupOf(Piece p, OpenWinter.Aurora.Formats.TwoDA table)
    {
        if (p.Armour > 0) return 8;
        var cls = table.Get(p.BaseItem, "ItemClass");
        string family = cls.Length >= 3 ? cls.Substring(1, 2).ToLowerInvariant() : "";
        return family switch
        {
            "sw" => 0, "ax" => 1, "bl" => 2, "pl" => 3, "db" => 4, "sp" => 5, "th" or "bw" => 6, _ => 7,
        };
    }

    static readonly string[] Groups = ["Forge: blades", "Forge: axes", "Forge: maces and hammers", "Forge: polearms", "Forge: double weapons",
        "Forge: curved blades", "Forge: ranged and thrown", "Forge: other", "Forge: armour"];

    // ── the anvil ───────────────────────────────────────────────────────────────────────────────────────────────

    void BuildAnvil(List<Piece> pieces, OpenWinter.Aurora.Formats.TwoDA table, ClassicAssets assets, RiteTheme theme)
    {
        var row = Ui.HBox(14);
        _forge!.AddChild(row);
        var grid = new GridContainer { Columns = pieces.Count > 36 ? 9 : 6, SizeFlagsVertical = SizeFlags.ShrinkBegin };   // a long armoury (Weapon Aptitude's 59) in wider rows, so it fits the screen
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        row.AddChild(grid);

        var anvil = new PanelContainer { CustomMinimumSize = new Vector2(250, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        anvil.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.45f), 2, theme.Main with { A = 0.45f }, 1, 14, 12));
        row.AddChild(anvil);
        var side = Ui.VBox(6);
        anvil.AddChild(side);
        var held = new ForgeIcon(pieces[0], table, assets, theme, 2.6f) { CustomMinimumSize = new Vector2(0, 200), Lit = true, Anvil = true };
        side.AddChild(held);
        var name = Ui.Text("", Ui.TextStyle.Heading, theme.Main.Lightened(0.3f), 20);
        name.AddThemeFontOverride("font", Fonts.DisplayBold);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        side.AddChild(name);
        var group = Ui.Text("", Ui.TextStyle.Caption, theme.Ember, 12);
        group.HorizontalAlignment = HorizontalAlignment.Center;
        side.AddChild(group);
        side.AddChild(new Divider { Fade = Divider.FadeMode.Both, Color = theme.Main with { A = 0.45f }, CustomMinimumSize = new Vector2(0, 1) });
        var stats = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore };
        ReadingFonts(stats, 15);
        stats.AddThemeColorOverride("default_color", Palette.Text);
        side.AddChild(stats);
        int chosen = pieces[0].Index;
        var forge = Ui.Button(UiLanguage.T(IsArmoury ? "Choose this weapon" : "Forge from shadow"), () => Reply?.Invoke(chosen));
        forge.AddThemeStyleboxOverride("normal", Styles.Box(theme.Main with { A = 0.35f }, 2, theme.Main, 1, 12, 8));
        forge.AddThemeStyleboxOverride("hover", Styles.Box(theme.Main with { A = 0.55f }, 2, theme.Ember, 1, 12, 8));
        forge.AddThemeStyleboxOverride("pressed", Styles.Box(theme.Main with { A = 0.7f }, 2, theme.Ember, 1, 12, 8));
        forge.AddThemeColorOverride("font_color", theme.Ember);
        forge.AddThemeColorOverride("font_hover_color", Colors.White);
        side.AddChild(forge);

        var cells = new List<(PanelContainer Cell, Piece Piece)>();
        void Hold(Piece p)
        {
            chosen = p.Index;
            held.Piece = p;
            held.QueueRedraw();
            name.Text = p.Name;
            group.Text = UiLanguage.T(Groups[GroupOf(p, table)]);
            stats.Text = StatsMarkup(p, table, theme);
            foreach (var (cell, piece) in cells)
                cell.AddThemeStyleboxOverride("panel", piece.Index == p.Index
                    ? Styles.Box(theme.Main with { A = 0.25f }, 2, theme.Ember, 1, 2, 2)
                    : Styles.Box(new Color(0, 0, 0, 0.4f), 2, theme.Main with { A = 0.2f }, 1, 2, 2));
        }
        foreach (var p in pieces.OrderBy(p => GroupOf(p, table)))
        {
            var cell = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(58, 58), TooltipText = p.Name };
            cell.AddChild(new ForgeIcon(p, table, assets, theme, 0.95f) { MouseFilter = MouseFilterEnum.Ignore });
            var piece = p;
            cell.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b) return;
                if (b.DoubleClick) Reply?.Invoke(piece.Index);
                else Hold(piece);
            };
            cell.MouseEntered += () => { if (chosen != piece.Index) cell.Modulate = new Color(1.25f, 1.2f, 1.35f); };
            cell.MouseExited += () => cell.Modulate = Colors.White;
            cells.Add((cell, p));
            grid.AddChild(cell);
        }
        Hold(pieces.OrderBy(p => GroupOf(p, table)).First());
        Callable.From(FitRite).CallDeferred();
    }

    // ── the piece's numbers ──────────────────────────────────────────────────────────────────────────────────────

    static string DamageOf(Piece p, OpenWinter.Aurora.Formats.TwoDA table) =>
        $"{table.GetInt(p.BaseItem, "NumDice", 1)}d{table.GetInt(p.BaseItem, "DieToRoll", 4)}";

    static string CriticalOf(Piece p, OpenWinter.Aurora.Formats.TwoDA table)
    {
        int threat = table.GetInt(p.BaseItem, "CritThreat", 1), mult = table.GetInt(p.BaseItem, "CritHitMult", 2);
        return (threat <= 1 ? "20" : $"{21 - threat}-20") + $"/×{mult}";
    }

    static string TypeOf(Piece p, OpenWinter.Aurora.Formats.TwoDA table) => table.GetInt(p.BaseItem, "WeaponType", 0) switch
    {
        1 => UiLanguage.T("Piercing"), 2 => UiLanguage.T("Bludgeoning"), 3 => UiLanguage.T("Slashing"),
        4 => UiLanguage.T("Piercing") + "／" + UiLanguage.T("Slashing"), 5 => UiLanguage.T("Bludgeoning") + "／" + UiLanguage.T("Piercing"),
        _ => "",
    };

    static string Stats(Piece p, OpenWinter.Aurora.Formats.TwoDA table) => p.Armour > 0 ? p.Name
        : $"{p.Name}\n{UiLanguage.T("Damage")} {DamageOf(p, table)} {TypeOf(p, table)}\n{UiLanguage.T("Critical")} {CriticalOf(p, table)}";

    static string StatsMarkup(Piece p, OpenWinter.Aurora.Formats.TwoDA table, RiteTheme theme)
    {
        if (p.Armour > 0) return $"[center][color=#{theme.Ember.ToHtml(false)}]{UiLanguage.T("Forge: armour")}[/color][/center]";
        string k(string key) => $"[color=#{Palette.TextSecondary.ToHtml(false)}]{UiLanguage.T(key)}[/color]";
        return $"[center]{k("Damage")}  {DamageOf(p, table)}  {TypeOf(p, table)}\n{k("Critical")}  {CriticalOf(p, table)}[/center]";
    }

    /// <summary>A piece's icon (the weapon's three parts, or the armour sigil) over a pool of the system's shadow.</summary>
    sealed partial class ForgeIcon : Control
    {
        public Piece Piece;
        readonly OpenWinter.Aurora.Formats.TwoDA _table;
        readonly ClassicAssets _assets;
        readonly RiteTheme _theme;
        readonly float _scale;
        public bool Anvil;
        static readonly string[] PartNumbers = ["011", "111", "012", "021", "121", "001", "101"];
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public ForgeIcon(Piece piece, OpenWinter.Aurora.Formats.TwoDA table, ClassicAssets assets, RiteTheme theme, float scale)
        {
            Piece = piece; _table = table; _assets = assets; _theme = theme; _scale = scale;
            CustomMinimumSize = new Vector2(52, 52);
        }

        public override void _Draw()
        {
            // On the anvil the piece floats above it; the anvil fills the foot of the control.
            var area = Anvil ? new Vector2(Size.X, Size.Y - 34) : Size;
            var c = area / 2;
            float r = Math.Min(area.X, area.Y) * 0.42f;
            // The pool of shadow the piece rises from: rings fading out, brighter when lit.
            for (int i = 6; i >= 1; i--)
                DrawCircle(c + new Vector2(0, r * 0.15f), r * i / 6f, _theme.Main with { A = (_lit ? 0.075f : 0.04f) });
            if (Anvil)
            {
                // An anvil's silhouette: the face with its horn to the left, the waist, the foot.
                float y = Size.Y - 32, x = Size.X / 2;
                var face = new[] { new Vector2(x - 70, y), new Vector2(x + 52, y), new Vector2(x + 52, y + 10), new Vector2(x + 22, y + 12),
                    new Vector2(x - 40, y + 12), new Vector2(x - 70, y + 3) };
                DrawColoredPolygon(face, new Color(0.08f, 0.08f, 0.12f));
                DrawPolyline([.. face, face[0]], _theme.Main with { A = 0.7f }, 1);
                DrawLine(new Vector2(x - 66, y), new Vector2(x + 52, y), _theme.Ember with { A = 0.85f }, 1);
                DrawRect(new Rect2(x - 18, y + 12, 36, 10), new Color(0.06f, 0.06f, 0.09f));
                DrawRect(new Rect2(x - 32, y + 22, 64, 8), new Color(0.08f, 0.08f, 0.12f));
                DrawRect(new Rect2(x - 32, y + 22, 64, 8), _theme.Main with { A = 0.5f }, false, 1);
            }
            if (Piece.Armour > 0)
            {
                if (Icons.Get("armor", (int)(40 * _scale)) is { } a)
                    DrawTextureRect(a, new Rect2(c - a.GetSize() / 2, a.GetSize()), false, _theme.Ember);
                return;
            }
            string icon = _table.Get(Piece.BaseItem, "DefaultIcon").ToLowerInvariant();
            int model = _table.GetInt(Piece.BaseItem, "ModelType", 0);
            // A three-part weapon's icons by part (_b_, _m_, _t_) and model number: most start at 011, some haks' at 111
            // (the maul's iwxblma_b_111), so each part takes the first number its icons have.
            string[] layers = model == 2
                ? new[] { "b", "m", "t" }.Select(part => PartNumbers.Select(n => $"{icon}_{part}_{n}").FirstOrDefault(r => _assets.Texture(r) != null) ?? $"{icon}_{part}_011").ToArray()
                : [icon];
            Vector2? canvas = null;
            foreach (var layer in layers)
                if (_assets.Texture(layer) is { } t) { canvas = t.GetSize(); break; }
            if (canvas is not { } cv)
            {
                if (Icons.Get("attack", (int)(36 * _scale)) is { } fallback)
                    DrawTextureRect(fallback, new Rect2(c - fallback.GetSize() / 2, fallback.GetSize()), false, _theme.Ember);
                return;
            }
            // Icons are drawn at their own pixel size times the scale, shrunk to fit; nearest pixels stay crisp.
            var used = cv.Min(new Vector2(32 * _table.GetInt(Piece.BaseItem, "InvSlotWidth", 1), 32 * _table.GetInt(Piece.BaseItem, "InvSlotHeight", 1)));
            float s = Math.Min(_scale, Math.Min(Size.X * 0.92f / used.X, Size.Y * 0.92f / used.Y));
            var size = used * s;
            var rect = new Rect2((c - size / 2).Round(), size);
            if (_lit) foreach (var off in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
                foreach (var layer in layers)
                    if (_assets.Texture(layer) is { } t) DrawTextureRectRegion(t, new Rect2(rect.Position + off * 2, size), new Rect2(Vector2.Zero, used), _theme.Main with { A = 0.35f });
            foreach (var layer in layers)
                if (_assets.Texture(layer) is { } t) DrawTextureRectRegion(t, rect, new Rect2(Vector2.Zero, used), Colors.White);
        }
    }
}
