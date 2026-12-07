using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The initiative order of a turn-based encounter: a row of portraits, the one acting in the middle (larger, gold frame), those
/// that already acted this round to its left (greyed), those still to act to its right; dead ones are left out. Names show only
/// in the pointer's card. The rows come from the status channel (<see cref="TurnFeed"/>; the server's ForkTurnBased.Status.cs).
/// Under it, the "End turn" button while the turn under way is this player's to end (ForkTurnBased.Players.cs).
/// Idea and layout after woodheader358's initiative bar (the contributor's fork), written anew on the status channel.
/// </summary>
public partial class InitiativeBar : Control
{
    public required ClientSession Session;
    /// <summary>The one acting changes: the camera goes to it (0: the encounter is over).</summary>
    public Action<uint>? FocusOn;
    /// <summary>A right click on a portrait is a right click on that creature (the radial menu).</summary>
    public Action<uint>? OpenRadial;
    /// <summary>The one acting stays highlighted.</summary>
    public Action<ObjectView?>? SetTurnHighlight;
    /// <summary>The creature of the portrait under the pointer lights up.</summary>
    public Action<ObjectView?>? SetHoverHighlight;

    HBoxContainer _row = null!;
    Label? _round;
    Button? _end;
    uint _shownCurrent;
    bool _active;
    string _builtKey = "";

    /// <summary>How many portraits fit on each side of the one acting.</summary>
    const int SideSlots = 5;
    const int CurrentSize = 60, OtherSize = 44, EndHeight = 40;

    public InitiativeBar()
    {
        CustomMinimumSize = new Vector2(0, CurrentSize + 22 + EndHeight);
        // The slot is far wider than the portraits: only they, the gaps between them and the button take the pointer (a
        // click between the portraits must not walk the character); the rest lets clicks through to the world and the strip.
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        TurnFeed.Changed += Refresh;
        var box = Ui.VBox(3);
        box.MouseFilter = MouseFilterEnum.Ignore;
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(box);
        _round = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        _round.HorizontalAlignment = HorizontalAlignment.Center;
        _round.MouseFilter = MouseFilterEnum.Ignore;
        box.AddChild(_round);
        var center = new CenterContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(center);
        _row = Ui.HBox(6);
        _row.MouseFilter = MouseFilterEnum.Stop;
        _row.Alignment = BoxContainer.AlignmentMode.Center;
        center.AddChild(_row);
        // Ending the turn: a plain, large button right under the one acting, so that it is not missed among the chips.
        _end = Ui.Primary(UiLanguage.T("End turn"), PressEnd);
        _end.CustomMinimumSize = new Vector2(160, 34);
        _end.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _end.MouseDefaultCursorShape = CursorShape.PointingHand;
        _end.Visible = false;
        box.AddChild(_end);
        Visible = false;
        Refresh();
    }

    public override void _ExitTree() => TurnFeed.Changed -= Refresh;

    void PressEnd()
    {
        if (TurnFeed.EndTurn is { Disabled.Length: 0 } r) Session.Request("status-act", new { act = r.Act, id = r.Id, arg = r.Arg });
    }

    void ShowEnd()
    {
        if (_end == null) return;
        var r = TurnFeed.EndTurn;
        _end.Visible = r != null;
        if (r == null) return;
        _end.Disabled = r.Disabled.Length > 0;
        // Under party control it may be a companion's turn: its name says whose.
        _end.TooltipText = r.Value.Length > 0 ? UiLanguage.T("End turn") + "  ·  " + NwnText.Strip(r.Value) : "";
    }

    static bool Flag(StatusEntry e, int flag) => (e.Arg & flag) != 0;
    static uint IdOf(StatusEntry e) => e.Objects.Length > 0 ? e.Objects[0] : 0;

    void Refresh()
    {
        var entries = TurnFeed.Order.ToList();
        if (entries.Count == 0)
        {
            if (_end != null) _end.Visible = false;
            if (_active) { _active = false; Visible = false; _shownCurrent = 0; _builtKey = ""; Clear(); HighlightTurn(0); FocusOn?.Invoke(0); }
            return;
        }
        bool wasActive = _active;
        _active = true;
        Visible = true;
        ShowEnd();
        uint current = entries.Where(e => Flag(e, TurnFeed.RowCurrent)).Select(IdOf).FirstOrDefault();
        int round = Math.Max(1, entries[0].Sub);
        bool surprise = entries[0].Max > 0;
        // The first look at an encounter: every combatant shows its roll over its head, the enemy's too.
        if (!wasActive)
            foreach (var e in entries)
                if (IdOf(e) is var who && who != 0 && int.TryParse(e.Value, out int value))
                    HudParts.CombatText.Instance?.Float(who, UiLanguage.F("Initiative: {0}", value));
        if (_round != null)
            _round.Text = surprise ? UiLanguage.F("Initiative  ·  surprise round ({0})", round) : UiLanguage.F("Initiative  ·  round {0}", round);
        string key = round + ":" + surprise + ":" + string.Join("|", entries.Select(e => $"{e.Id}/{e.Arg}/{e.Value}/{e.Title}/{e.Icon}"));
        if (key != _builtKey) { _builtKey = key; Build(entries, current); }
        if (current != _shownCurrent)
        {
            _shownCurrent = current;
            FocusOn?.Invoke(current);
            HighlightTurn(current);
        }
    }

    void HighlightTurn(uint id) =>
        SetTurnHighlight?.Invoke(id != 0 && Session.Objects.TryGetValue(id, out var view) && IsInstanceValid(view) ? view : null);

    void Clear()
    {
        foreach (var child in _row.GetChildren()) { _row.RemoveChild(child); child.QueueFree(); }
    }

    enum CellState { Acted, Current, Upcoming }

    // The one acting in the middle, up to five that acted on the left and five to come on the right; transparent spacers fill
    // the sides, so that the one acting stays in the middle. No one is shown twice.
    void Build(List<StatusEntry> entries, uint current)
    {
        var living = entries.Where(e => !Flag(e, TurnFeed.RowDown)).ToList();
        if (living.Count == 0) living = entries;
        var acted = living.Where(e => Flag(e, TurnFeed.RowActed)).ToList();
        var upcoming = living.Where(e => !Flag(e, TurnFeed.RowActed) && IdOf(e) != current).ToList();
        var left = acted.Count > SideSlots ? acted.Skip(acted.Count - SideSlots).ToList() : acted;
        var made = new List<Control>();
        for (int i = left.Count; i < SideSlots; i++) made.Add(Spacer());
        foreach (var e in left) made.Add(Cell(e, CellState.Acted));
        var me = living.FirstOrDefault(e => IdOf(e) == current);
        if (me != null) made.Add(Cell(me, CellState.Current));
        else if (upcoming.Count > 0) { made.Add(Cell(upcoming[0], CellState.Current)); upcoming.RemoveAt(0); }
        int right = 0;
        foreach (var e in upcoming.Take(SideSlots)) { made.Add(Cell(e, CellState.Upcoming)); right++; }
        for (int i = right; i < SideSlots; i++) made.Add(Spacer());
        Clear();
        foreach (var c in made) _row.AddChild(c);
    }

    void HoverLook(uint id, bool on)
    {
        if (id == 0 || !Session.Objects.TryGetValue(id, out var view) || !IsInstanceValid(view)) return;
        SetHoverHighlight?.Invoke(on ? view : null);
    }

    static Control Spacer() => new Control { CustomMinimumSize = new Vector2(OtherSize + 8, OtherSize + 8), MouseFilter = MouseFilterEnum.Ignore };

    Control Cell(StatusEntry e, CellState state)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        uint id = IdOf(e);
        string name = NwnText.Strip(e.Title);
        bool here = state == CellState.Current, mine = Flag(e, TurnFeed.RowMine);
        int size = here ? CurrentSize : OtherSize;
        // The pointer card (TipPanel) is what this theme shows; a plain tooltip text does not appear.
        var cell = new TipPanel
        {
            CustomMinimumSize = new Vector2(size + 8, size + 8),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
        };
        cell.AddThemeStyleboxOverride("panel", Styles.Box(
            here ? new Color(0.24f, 0.19f, 0.10f) : Palette.Bg2, Palette.RadiusSmall,
            here ? Palette.AccentBright : mine ? Palette.AccentDim : Palette.Line, here ? 2 : 1, 2, 2));
        if (state == CellState.Acted) cell.Modulate = new Color(1f, 1f, 1f, 0.4f);
        Texture2D? texture = null;
        if (e.Icon.Length > 0)
            try { texture = ChargenModel.Portrait(Session.Content, e.Icon, "m"); } catch { }
        if (texture != null)
            cell.AddChild(new TextureRect
            {
                Texture = texture, CustomMinimumSize = new Vector2(size, size),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        else
        {
            // No portrait (monsters often have none): the first letter of the name instead of an empty block.
            var letter = Ui.Text(name is { Length: > 0 } s ? s[..1] : "?", Ui.TextStyle.Strong, Palette.Text, here ? 22 : 16);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.VerticalAlignment = VerticalAlignment.Center;
            letter.CustomMinimumSize = new Vector2(size, size);
            letter.MouseFilter = MouseFilterEnum.Ignore;
            cell.AddChild(letter);
        }
        string sub = UiLanguage.F("Initiative {0}", e.Value) + (state == CellState.Acted ? "  ·  " + UiLanguage.T("Already acted") : "");
        cell.Tooltip = () => Tip.Card(name.Length > 0 ? name : "?", sub, icon: texture, width: 260);
        cell.MouseEntered += () => HoverLook(id, true);
        cell.MouseExited += () => HoverLook(id, false);
        cell.GuiInput += ev =>
        {
            if (ev is not InputEventMouseButton { Pressed: true } mb) return;
            if (mb.ButtonIndex == MouseButton.Left) FocusOn?.Invoke(id);
            else if (mb.ButtonIndex == MouseButton.Right) OpenRadial?.Invoke(id);
        };
        return cell;
    }
}
