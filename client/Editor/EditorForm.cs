using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A few fields to fill in over the dimmed editor, with a line under them that says what the
/// answer comes to or why it cannot be taken. Enter takes it, Esc leaves.
/// </summary>
public partial class EditorForm : Control
{
    GridContainer _rows = null!;
    Label _note = null!;

    /// <summary>Asked when the form is taken: the reason it cannot be (in the user's language), or null to close it.</summary>
    public Func<string?>? Accept;

    /// <param name="title">English, translated by the label.</param>
    /// <param name="ok">English text of the button that takes the form.</param>
    public static EditorForm Show(Control host, string title, string ok)
    {
        var form = new EditorForm { MouseFilter = MouseFilterEnum.Stop, ZIndex = 100, Theme = GameTheme.Theme };
        form.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        form.AddChild(new ColorRect { Color = Palette.Scrim, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, Palette.LineStrong, 1, 24, 20));
        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        center.AddChild(panel);
        form.AddChild(center);

        var col = Ui.VBox(Palette.Space3);
        panel.AddChild(col);
        col.AddChild(Ui.Text(title, Ui.TextStyle.Title));
        form._rows = new GridContainer { Columns = 2 };
        form._rows.AddThemeConstantOverride("h_separation", 16);
        form._rows.AddThemeConstantOverride("v_separation", 8);
        col.AddChild(form._rows);
        form._note = Ui.Text("", Ui.TextStyle.Secondary);
        form._note.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        form._note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        form._note.CustomMinimumSize = new Vector2(472, 44);
        col.AddChild(form._note);

        var buttons = Ui.HBox(Palette.Space2);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        col.AddChild(buttons);
        var cancel = Ui.Button("Cancel", form.QueueFree);
        var take = Ui.Primary(ok, form.Take);
        cancel.CustomMinimumSize = take.CustomMinimumSize = new Vector2(104, 38);
        buttons.AddChild(cancel);
        buttons.AddChild(take);
        host.AddChild(form);
        return form;
    }

    /// <summary>Adds a field under the ones already there; the label is English.</summary>
    public T Row<T>(string label, T field) where T : Control
    {
        _rows.AddChild(Ui.Text(label, Ui.TextStyle.Secondary));
        field.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        field.CustomMinimumSize = new Vector2(Math.Max(280, field.CustomMinimumSize.X), field.CustomMinimumSize.Y); // a list keeps the height it asks for
        _rows.AddChild(field);
        return field;
    }

    /// <summary>A whole number to type or step.</summary>
    public SpinBox Number(string label, int from, int to, int value, Action? changed = null)
    {
        var box = Row(label, new SpinBox { MinValue = from, MaxValue = to, Step = 1, Rounded = true, Value = value });
        if (changed != null) box.ValueChanged += _ => changed();
        return box;
    }

    /// <summary>The line under the fields; text already in the user's language.</summary>
    public void Note(string text, bool refused = false)
    {
        _note.Text = text;
        _note.AddThemeColorOverride("font_color", refused ? Palette.Danger : Palette.TextSecondary);
    }

    void Take()
    {
        if (IsQueuedForDeletion()) return;
        // A number being typed counts as typed.
        foreach (var box in _rows.FindChildren("*", "SpinBox", true, false).OfType<SpinBox>().Concat(_rows.GetChildren().OfType<SpinBox>()).Distinct()) box.Apply();
        if (Accept?.Invoke() is { } refused) Note(refused, true);
        else QueueFree();
    }

    /// <summary>Development: takes the form as the button would. False when it was refused.</summary>
    public bool DevTake()
    {
        Take();
        return IsQueuedForDeletion();
    }

    public string DevNote => _note.Text;

    /// <summary>Development: fills in the field of a row (0 is the first). A list takes the entry whose text ends with the value, or the one at #n.</summary>
    public bool DevSet(int row, string value)
    {
        switch (_rows.GetChildOrNull<Control>(row * 2 + 1))
        {
            case SpinBox box: box.Value = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture); return true;
            case CheckBox tick: tick.ButtonPressed = value is "1" or "true"; return true;
            case TextEdit edit: edit.Text = value; return true;
            case LineEdit line: line.Text = value; line.EmitSignal(LineEdit.SignalName.TextChanged, value); return true; // as typing does
            case OptionButton list when value.StartsWith('#') && int.TryParse(value[1..], out int at) && at >= 0 && at < list.ItemCount:
                list.Selected = at;
                list.EmitSignal(OptionButton.SignalName.ItemSelected, at);
                return true;
            case OptionButton list:
                for (int i = 0; i < list.ItemCount; i++)
                    if (list.GetItemText(i).EndsWith(value, StringComparison.OrdinalIgnoreCase)) { list.Selected = i; return true; }
                return false;
            case ItemList items: // a list to tick or click: the entry whose text has the value
                for (int i = 0; i < items.ItemCount; i++)
                    if (items.GetItemText(i).Contains(value, StringComparison.OrdinalIgnoreCase))
                    {
                        if (items.SelectMode == ItemList.SelectModeEnum.Toggle && items.IsSelected(i)) items.Deselect(i); else items.Select(i, false);
                        if (items.SelectMode == ItemList.SelectModeEnum.Toggle) items.EmitSignal(ItemList.SignalName.MultiSelected, i, items.IsSelected(i));
                        else items.EmitSignal(ItemList.SignalName.ItemSelected, i);
                        return true;
                    }
                return false;
            case BoxContainer boxes when boxes.GetChildren().OfType<SpinBox>().ToArray() is { Length: > 0 } spins: // several numbers in a row: "a,b"
                string[] parts = value.Split(',');
                for (int i = 0; i < parts.Length && i < spins.Length; i++)
                    if (parts[i].Trim().Length > 0) { spins[i].Value = double.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture); spins[i].GetLineEdit().Text = parts[i].Trim(); }
                return true;
            default: return false;
        }
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Enter or Key.KpEnter } key) return;
        GetViewport().SetInputAsHandled();
        if (key.Keycode == Key.Escape) QueueFree();
        else Take();
    }
}
