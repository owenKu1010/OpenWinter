using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A placeable's look and seat (request 394): turned over or on its side, scaled as a whole or along each axis,
/// shifted from where it stands, and whether a character can sit on it, where and how. Furniture and chairs are
/// placeables, so one form serves both. The look is stored in the area's object file, the seat as the placeable's
/// local variables.
/// </summary>
public partial class EditorScreen
{
    Button _look = null!;

    Button LookTool(Container row) =>
        _look = Tool(row, "Look and seat…", LookForm, "Turns, scales and shifts the selected placeable, and makes it a seat to sit on.");

    void RefreshLookTool() =>
        _look.Disabled = _module == null || _readOnly || _saving || _selectedObject is not { Kind: AreaObjectKind.Placeable };

    static SpinBox Spin(double value, double min, double max, double step) =>
        new() { MinValue = min, MaxValue = max, Step = step, AllowGreater = false, AllowLesser = false, Value = value, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(90, 0) };

    static HBoxContainer Three(SpinBox a, SpinBox b, SpinBox c)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(a); row.AddChild(b); row.AddChild(c);
        return row;
    }

    void LookForm()
    {
        if (_module == null || _readOnly || _saving || _selectedObject is not { Kind: AreaObjectKind.Placeable } o) return;
        var node = o.Node;
        var look = PlaceableLook.Read(node);
        var seat = PlaceableSeat.Read(node, _module.Text);
        var form = _form = EditorForm.Show(this, "Look and seat", "Apply");
        const double Turn = 360, Far = 100;
        var rx = Spin(look.RotateX, -Turn, Turn, 1); var ry = Spin(look.RotateY, -Turn, Turn, 1); var rz = Spin(look.RotateZ, -Turn, Turn, 1);
        form.Row("Turn about X, Y, Z (degrees; 180 about X or Y turns it over)", Three(rx, ry, rz));
        var scale = form.Row("Scale, the whole (1 = as it is)", Spin(look.Scale, 0.05, 20, 0.05));
        var sx = Spin(look.ScaleX, 0.05, 20, 0.05); var sy = Spin(look.ScaleY, 0.05, 20, 0.05); var sz = Spin(look.ScaleZ, 0.05, 20, 0.05);
        form.Row("Scale along X, Y, Z (times the whole)", Three(sx, sy, sz));
        var tx = Spin(look.TranslateX, -Far, Far, 0.05); var ty = Spin(look.TranslateY, -Far, Far, 0.05); var tz = Spin(look.TranslateZ, -Far, Far, 0.05);
        form.Row("Shift X, Y, Z (metres, from where it stands)", Three(tx, ty, tz));
        var sittable = form.Row("Seat", new CheckBox { Text = T("A character can sit on it (use it)"), ButtonPressed = seat.Sittable });
        var ox = Spin(seat.X, -Far, Far, 0.05); var oy = Spin(seat.Y, -Far, Far, 0.05); var oz = Spin(seat.Z, -Far, Far, 0.05);
        form.Row("Seat X, Y, Z (metres from the placeable, turning with it)", Three(ox, oy, oz));
        var face = form.Row("Sitter faces (degrees from the placeable's facing; 180 turns its back to it)", Spin(seat.Face, -Turn, Turn, 5));
        var how = form.Row("Sitting how", new OptionButton());
        how.AddItem("Chair");
        how.AddItem("On the ground");
        how.AddItem("Lying (a bed)");
        how.Selected = Math.Max(0, Array.IndexOf(PlaceableSeat.Anims, seat.Anim));
        form.Note(T("The model shows the look at once. The seat only works in the game once the placeable can be used."));
        form.Accept = () =>
        {
            var newLook = new PlaceableLook((float)scale.Value, (float)sx.Value, (float)sy.Value, (float)sz.Value,
                (float)rx.Value, (float)ry.Value, (float)rz.Value, (float)tx.Value, (float)ty.Value, (float)tz.Value);
            var newSeat = new PlaceableSeat(sittable.ButtonPressed, (float)ox.Value, (float)oy.Value, (float)oz.Value, (float)face.Value, PlaceableSeat.Anims[Math.Max(0, how.Selected)]);
            try
            {
                var label = ObjectLabel("Look and seat", o);
                var parts = new List<IEditCommand>();
                if (newLook.Write(node, label) is { } a) parts.Add(a);
                if (newSeat.Write(node, t => TextCodec.Encode(t, _module!.TextEncoding), _module!.Text, label) is { } b) parts.Add(b);
                if (parts.Count == 0) return null;
                _history.Do(new CompositeCommand(label, parts));
                _status.Text = F("Changed the look and seat of {0}. Not saved yet.", o.Tag.Length > 0 ? o.Tag : T("the placeable"));
                return null;
            }
            catch (FieldEditException e) { return T(e.Message); }
        };
    }

    public void DevLookForm() => LookForm();
    public string DevLook => _selectedObject == null || _module == null ? "" : $"{PlaceableLook.Read(_selectedObject.Node)}; seat {PlaceableSeat.Read(_selectedObject.Node, _module.Text)}";
}
