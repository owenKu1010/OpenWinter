using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 场地标记页（接口 687 补四）：新系统里靠 OW_ / PRC_ 标记才生效的地形、水、气候、魔法、位面、地点与物件，
/// 在这里自己标。cheat-mark {scope: area|here|object|module, name, type, value?, radius?, target?}；
/// 不带 value 是拿掉；cheat-mark {} 回本区域已有的标记，{clear:true} 清掉本台标的。
/// </summary>
public partial class CheatWindow
{
    [Flags] enum Where { Area = 1, Here = 2, Object = 4, Ground = Area | Here }

    /// <summary>One mark: the group chip, its label, the local's name, where it may go and the values offered.</summary>
    sealed record Mark(string Group, string Label, string Name, Where Where, (string Label, object Value)[] Values);

    static (string, object)[] Switch => [("On", 1)];
    static (string, object)[] PlaneValues(params string[] planes) => planes.Select(p => ("Plane: " + p, (object)p.ToLowerInvariant())).ToArray();
    static (string, object)[] Named(params (string, object)[] values) => values;

    static readonly string[] MarkGroups = ["Terrain", "Water", "Weather and hazards", "Light and magic", "Planes", "Places", "Objects"];

    static readonly Mark[] MarkList =
    [
        new("Terrain", "Kind of terrain", "OW_TERRAIN", Where.Ground, new[] { "Forest", "Marsh", "Hills", "Mountain", "Desert", "Frozen", "Plains", "Beach", "Rock", "Underground", "Aquatic", "City", "Cliff", "River", "Lake", "None" }.Select(t => (t, (object)t)).ToArray()),
        new("Terrain", "Difficult ground", "OW_DIFFICULT", Where.Ground, Named(("Difficult", 1), ("Very difficult", 2))),
        new("Terrain", "Undergrowth", "OW_UNDERGROWTH", Where.Ground, Switch),
        new("Terrain", "Quicksand", "OW_QUICKSAND", Where.Ground, Switch),
        new("Terrain", "Narrow footing (DC)", "OW_BALANCE_DC", Where.Ground, Named(("10", 10), ("15", 15), ("20", 20))),
        new("Terrain", "Climbable face (DC)", "OW_CLIMB_DC", Where.Ground, Named(("10", 10), ("15", 15), ("25", 25))),

        new("Water", "Running water", "OW_RUNNING_WATER", Where.Ground, Switch),
        new("Water", "Waves", "OW_WAVES", Where.Ground, Named(("Calm", 1), ("Rough", 2), ("Stormy", 3))),
        new("Water", "No air", "OW_NO_AIR", Where.Ground, Switch),

        new("Weather and hazards", "Cold", "OW_COLD", Where.Ground, Named(("1", 1), ("2", 2), ("3", 3), ("4", 4))),
        new("Weather and hazards", "Heat", "OW_HEAT", Where.Ground, Named(("1", 1), ("2", 2), ("3", 3))),
        new("Weather and hazards", "Wind (mph)", "OW_WIND", Where.Ground, Named(("15", 15), ("25", 25), ("40", 40), ("60", 60), ("100", 100), ("200", 200))),
        new("Weather and hazards", "Dust storm", "OW_DUST", Where.Ground, Switch),
        new("Weather and hazards", "Smoke", "OW_SMOKE", Where.Ground, Switch),
        new("Weather and hazards", "Altitude", "OW_ALTITUDE", Where.Ground, Named(("High pass", 1), ("High peak", 2))),
        new("Weather and hazards", "Sunburn", "OW_SUN", Where.Ground, Switch),
        new("Weather and hazards", "Glare", "OW_GLARE", Where.Ground, Named(("White sand", 1), ("Snow", 2))),
        new("Weather and hazards", "No water to be had", "OW_DRY", Where.Ground, Switch),
        new("Weather and hazards", "No food to be had", "OW_BARREN", Where.Ground, Switch),
        new("Weather and hazards", "Lava", "OW_LAVA", Where.Ground, Named(("Contact", 1), ("Immersion", 2))),
        new("Weather and hazards", "Shelter", "OW_SHELTER", Where.Ground, Switch),
        new("Weather and hazards", "Keep the weather as set", "OW_WEATHER_FIXED", Where.Area, Switch),

        new("Light and magic", "Lighting", "OW_LIGHT_LEVEL", Where.Area, Named(("Dark", 0), ("Dim", 1), ("Bright", 2))),
        new("Light and magic", "Dead zone", "OW_NULLFIELD", Where.Area, Named(("Magic", 1), ("Psionics", 2), ("Both", 3))),
        new("Light and magic", "Magic of the plane", "OW_PLANE_MAGIC", Where.Area, Named(("Wild magic", "wild"), ("Dead magic", "dead"), ("Limited magic", "limited"), ("Normal magic", "normal"))),
        new("Light and magic", "Concentration to cast (DC)", "OW_CAST_DC", Where.Ground, Named(("10", 10), ("15", 15), ("20", 20))),
        new("Light and magic", "Holy or unholy ground", "OW_ZONE_TURN", Where.Here, Named(("Hallowed", 4), ("Desecrated", -4))),

        new("Planes", "Plane", "OW_PLANE", Where.Area, PlaneValues("Material", "Ethereal", "Shadow", "Astral", "Air", "Earth", "Fire", "Water", "Positive", "Negative", "Ysgard", "Limbo", "Pandemonium", "Abyss", "Carceri", "Hades", "Gehenna", "Baator", "Acheron", "Mechanus", "Arcadia", "Celestia", "Bytopia", "Elysium", "Beastlands", "Arborea", "Outlands")),
        new("Planes", "Gravity", "OW_GRAVITY", Where.Ground, Named(("Heavy", 1), ("Light gravity", 2), ("No gravity", 3), ("Objective", 4), ("Subjective", 5))),
        new("Planes", "Stable spot (Limbo)", "OW_PLANE_STABLE", Where.Ground, Switch),
        new("Planes", "Shelter from the plane", "OW_PLANE_SHELTER", Where.Ground, Switch),

        new("Places", "Graft laboratory", "OW_GRAFT_LAB", Where.Area, Switch),
        new("Places", "No crafting here", "PRC_AREA_DISABLE_CRAFTING", Where.Area, Switch),
        new("Places", "No teleporting here", "PRC_DISABLE_TELEPORTATION_IN_AREA", Where.Area, Named(("On", 3))),
        new("Places", "No mounting here", "OW_NO_MOUNTING", Where.Area, Switch),
        new("Places", "No turn-based mode here", "OW_NO_TURN_BASED", Where.Area, Switch),

        new("Objects", "Chain (a chain devil can use it)", "ZH_CHAIN", Where.Object, Switch),
        new("Objects", "Bed to rest in", "OW_REST", Where.Object, Switch),
        new("Objects", "Door or container", "OW_DOOR_STATE", Where.Object, Named(("Stuck", 1), ("Barred", 2), ("Secret", 4))),
        new("Objects", "Hidden (search DC)", "OW_SECRET", Where.Object, Named(("15", 15), ("20", 20), ("30", 30))),
        new("Objects", "Bars to squeeze through", "OW_BARS", Where.Object, Switch),
        new("Objects", "Airtight", "OW_AIRTIGHT", Where.Object, Switch),
    ];

    string _markGroup = "Terrain", _ownName = "OW_", _ownValue = "1";
    bool _markHere;
    int _markRadius = 5;
    VBoxContainer? _markList;
    uint _picked;   // an object clicked in the world (doors and things on the ground are not in the nearby list)

    readonly HashSet<string> _typed = [];   // names typed by hand, so the list shows them too
    static readonly (string Name, string Label)[] VehicleMarks = [("OW_WATER_ROUTE", "Water route"), ("OW_RAIL_STATION", "Rail station")];

    void SetMark(Where where, string name, object? value)
    {
        string scope = where == Where.Object ? "object" : where == Where.Here ? "here" : "area";
        string type = value is string ? "string" : "int";
        var data = new Dictionary<string, object> { ["scope"] = scope, ["name"] = name, ["type"] = type, ["radius"] = _markRadius, ["target"] = where == Where.Object && _picked != 0 ? _picked : At };
        if (value != null) data["value"] = value;   // without a value the mark is taken off
        Do("cheat-mark", data);
        _session.Request("cheat-mark", new { });
    }

    void BuildMarks()
    {
        _body.AddChild(Note("The new rules that only work where something is marked. Most need the tabletop rules to be on.", Palette.TextSecondary));
        var chips = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var group in MarkGroups)
        {
            var chip = Ui.Button(group, () => { _markGroup = group; Rebuild(); });
            chip.Name = $"CheatMarkGroup_{group.Replace(' ', '_')}";
            chip.ToggleMode = true;
            chip.SetPressedNoSignal(group == _markGroup);
            chips.AddChild(chip);
        }
        _body.AddChild(chips);

        if (_markGroup == "Objects")
        {
            TargetPicker("Which object");
            var click = Line("Or click it");
            var pick = Ui.Button("Choose in the world", () =>
            {
                if (PickInWorld == null) return;
                Say(UiLanguage.T("Click the object; right click cancels."), Palette.Warning);
                PickInWorld((id, _) =>
                {
                    if (id is { } chosen) { _picked = chosen; Rebuild(); }
                    else Say(UiLanguage.T("Nothing chosen."), Palette.TextSecondary);
                });
            });
            pick.Name = "CheatMarkPick";
            click.AddChild(pick);
            if (_picked != 0)
            {
                string chosen = _session.Objects.TryGetValue(_picked, out var o) && o.DisplayName.Length > 0 ? o.DisplayName : $"#{_picked}";
                click.AddChild(Ui.Text(chosen, Ui.TextStyle.Body, Palette.Success));
                click.AddChild(Ui.Ghost("Use the list instead", () => { _picked = 0; Rebuild(); }));
            }
        }
        else
        {
            var how = Line("Mark");
            var scope = new OptionButton { Name = "CheatMarkScope", FocusMode = FocusModeEnum.None };
            scope.AddItem(UiLanguage.T("The whole area"), 0);
            scope.AddItem(UiLanguage.T("A circle around you"), 1);
            scope.Select(_markHere ? 1 : 0);
            scope.ItemSelected += i => { _markHere = i == 1; Rebuild(); };
            how.AddChild(scope);
            how.AddChild(Ui.Text("Radius (m)", Ui.TextStyle.Body));
            Number(how, "CheatMarkRadius", 1, 100, _markRadius, v => _markRadius = v);
        }

        foreach (var mark in MarkList.Where(m => m.Group == _markGroup))
        {
            var where = mark.Where == Where.Object ? Where.Object : _markHere ? Where.Here : Where.Area;
            bool allowed = (mark.Where & where) != 0;
            var title = Ui.HBox(Palette.Space2);
            var label = Ui.Text(mark.Label, Ui.TextStyle.Body);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.TooltipText = mark.Name;
            label.MouseFilter = MouseFilterEnum.Stop;
            title.AddChild(label);
            if (!allowed) title.AddChild(Ui.Text(mark.Where == Where.Here ? "Only as a circle" : "Only the whole area", Ui.TextStyle.Caption, Palette.TextMuted));
            else
            {
                var remove = Ui.Ghost("Remove", () => SetMark(where, mark.Name, null));
                remove.Name = $"CheatUnmark_{mark.Name}";
                title.AddChild(remove);
            }
            _body.AddChild(title);
            var values = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            for (int i = 0; i < mark.Values.Length; i++)
            {
                var (text, value) = mark.Values[i];
                var b = Ui.Button(text, () => SetMark(where, mark.Name, value));
                b.Name = $"CheatMark_{mark.Name}_{i}";
                b.Disabled = !allowed;
                values.AddChild(b);
            }
            _body.AddChild(values);
        }

        // any other mark, by its name
        _body.AddChild(Ui.Section("Another mark"));
        var own = Ui.HBox(Palette.Space2);
        var name = new LineEdit { Name = "CheatMarkName", Text = _ownName, PlaceholderText = "OW_…", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        name.TextChanged += t => _ownName = t.Trim();
        own.AddChild(name);
        var val = new LineEdit { Name = "CheatMarkValue", Text = _ownValue, CustomMinimumSize = new Vector2(110, 0) };
        val.TextChanged += t => _ownValue = t.Trim();
        own.AddChild(val);
        var here = _markGroup == "Objects" ? Where.Object : _markHere ? Where.Here : Where.Area;
        var set = Ui.Button("Set", () => { _typed.Add(_ownName); SetMark(here, _ownName, _ownValue.Length == 0 ? null : int.TryParse(_ownValue, out int n) ? n : _ownValue); });
        set.Name = "CheatMarkSet";
        own.AddChild(set);
        _body.AddChild(own);

        _body.AddChild(Ui.Section("Marked here now"));
        _markList = Ui.VBox(3);
        _body.AddChild(_markList);
        _markList.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary));
        var clear = Ui.Ghost("Remove everything marked here", () => { Do("cheat-mark", new { clear = true }); _session.Request("cheat-mark", new { }); });
        clear.Name = "CheatMarkClear";
        _body.AddChild(clear);
        _session.Request("cheat-mark", new { });
    }

    void ReadGroundMarks(string json)
    {
        if (_markList == null || !IsInstanceValid(_markList)) return;
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        Clear(_markList);
        if (r.TryGetProperty("pnp", out var pnp) && pnp.ValueKind == JsonValueKind.False)
            _markList.AddChild(Note("The tabletop rules are off here: most marks do nothing.", Palette.Warning));
        int n = 0;
        foreach (var m in Each(r, "marks"))
        {
            string name = Str(m, "name");
            // the area also carries what the engine itself writes there (traces, counters): only marks are listed
            string? label = MarkList.FirstOrDefault(x => x.Name == name) is { } known ? UiLanguage.T(known.Label)
                : VehicleMarks.Where(v => v.Name == name).Select(v => UiLanguage.T(v.Label)).FirstOrDefault()
                ?? (Str(m, "scope") == "here" || _typed.Contains(name) ? name : null);
            if (label == null) continue;
            string where = Str(m, "scope") == "here" ? UiLanguage.T("A circle around you") : UiLanguage.T("The whole area");
            _markList.AddChild(Ui.Text($"{label}  =  {Str(m, "value")}  ·  {where}", Ui.TextStyle.Small));
            n++;
        }
        if (n == 0) _markList.AddChild(Note("Nothing is marked here.", Palette.TextSecondary));
    }
}
