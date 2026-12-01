using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.Views;
using OpenWinter.Editor.Browse;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module editor's 3D view: one area of the module as the game draws it, under a camera
/// the user moves, with a marker on every object placed in the area. The tiles and models
/// are read from the module file; the markers follow the editor's own data, edits included.
/// The view never writes.
/// </summary>
public partial class EditorStage : Node3D
{
    /// <summary>Raised on the main thread when an area has been built (null: it could not be).</summary>
    public event Action<string, string?>? Shown;

    /// <summary>How near a click must be to a marker to pick it, in screen pixels.</summary>
    const float PickRadius = 22;
    /// <summary>How far above an object's position its marker's head stands, in metres.</summary>
    const float PinHeight = 1.7f;

    ResMan? _rm;
    ClientContent? _content;
    readonly object _reading = new(); // one area at a time reads through the shared resources

    Node3D? _built, _space, _markers;
    AreaView? _area;
    Godot.Environment? _env;
    Camera3D _camera = null!;
    DirectionalLight3D _work = null!;
    Vector3 _target;
    float _yaw = 0.6f, _pitch = 0.9f, _distance = 60;
    float _areaWidth = 10, _areaHeight = 10, _ground;
    int _request;

    IReadOnlyList<AreaObject> _objects = [];
    readonly Dictionary<AreaObject, Node3D> _pins = new();
    readonly HashSet<AreaObjectKind> _hidden = new();
    readonly Dictionary<AreaObjectKind, StandardMaterial3D> _materials = new();
    StandardMaterial3D? _selectedMaterial;
    Mesh? _stem, _head;
    AreaObject? _selected;

    public override void _Ready()
    {
        _camera = new Camera3D { Current = true, Fov = 50, Far = 600 };
        AddChild(_camera);
        // Areas are lit for play: a cellar at night is black. The work light shines from the camera so every area can be read.
        _work = new DirectionalLight3D { LightEnergy = 0.9f, LightColor = new Color(1f, 0.97f, 0.92f), ShadowEnabled = false, Name = "WorkLight" };
        _camera.AddChild(_work);
        ProcessPriority = 100; // after the area view, which sets its fog every frame
        Place();
    }

    public override void _ExitTree() => Release();

    public override void _Process(double delta)
    {
        // With the work light on the area is shown plainly: no fog or haze between the camera and the tiles.
        if (_env != null && _work.Visible) _env.FogEnabled = false;
    }

    /// <summary>A plain light from the camera, on top of the area's own lighting.</summary>
    public bool WorkLight
    {
        get => _work.Visible;
        set => _work.Visible = value;
    }

    // ---- resources ----

    /// <summary>
    /// The module's resources, opened once and read for every area shown. The stage owns them
    /// from here on and closes them in <see cref="Release"/>.
    /// </summary>
    public void Use(ResMan rm)
    {
        Release();
        _rm = rm;
        _content = new ClientContent(rm);
    }

    /// <summary>
    /// Clears the view and closes the module's resources, so the module file can be replaced
    /// by a save. <see cref="Use"/> opens the view again.
    /// </summary>
    public void Release()
    {
        _request++;
        Clear();
        var rm = _rm;
        _rm = null;
        _content = null;
        if (rm == null) return;
        // An area still being read in the background finishes first.
        lock (_reading) rm.Dispose();
    }

    void Clear()
    {
        if (_built != null && IsInstanceValid(_built))
        {
            // Out of the tree now, not at the end of the frame: its models must let go before the files close.
            if (_built.GetParent() == this) RemoveChild(_built);
            _built.QueueFree();
        }
        _built = _space = _markers = null;
        _area = null;
        _env = null;
        _pins.Clear();
    }

    // ---- showing an area ----

    /// <summary>
    /// Builds the area in the background and shows it in place of the current one.
    /// <paramref name="keepCamera"/> leaves the camera where it is, as when the same area is shown again after a save.
    /// </summary>
    public void Show(string areaResRef, bool keepCamera = false)
    {
        int request = ++_request;
        var rm = _rm;
        if (rm == null) { Shown?.Invoke(areaResRef, "The module's resources are not open."); return; }
        _ = Task.Run(() =>
        {
            try
            {
                lock (_reading)
                {
                    if (request != _request) return (Plan: (MenuStage.Plan?)null, Error: (string?)null, Stale: true);
                    return (Plan: MenuStage.Prepare(rm, areaResRef, false), Error: null, Stale: false);
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException or ObjectDisposedException)
            {
                return (Plan: null, Error: e.Message, Stale: false);
            }
        }).ContinueWith(t => Callable.From(() =>
        {
            if (request != _request || !IsInsideTree()) return;
            var (plan, error, stale) = t.IsCompletedSuccessfully ? t.Result : (null, t.Exception?.GetBaseException().Message, false);
            if (!stale) Build(areaResRef, plan, error, keepCamera);
        }).CallDeferred());
    }

    void Build(string resref, MenuStage.Plan? plan, string? error, bool keepCamera)
    {
        Clear();
        if (plan == null || _content == null)
        {
            Shown?.Invoke(resref, error ?? "The area could not be read.");
            return;
        }
        try
        {
            var root = new Node3D { Name = "Area" };
            AddChild(root);
            _built = root;
            var content = _content;
            var space = new Node3D { Name = "AuroraSpace", RotationDegrees = new Vector3(-90, 0, 0) };
            root.AddChild(space);
            var area = AreaView.Build(plan.Area, content, out var env, out var sun);
            space.AddChild(area);
            root.AddChild(new WorldEnvironment { Environment = env });
            root.AddChild(sun);
            area.Bind(env, sun, content);
            area.SetAllExplored(true); // an editor has no fog of war
            foreach (var spawn in plan.Objects)
                if (StaticObjectView.Create(spawn, content) is { } view) space.AddChild(view);

            _areaWidth = plan.Area.Width * 10f;
            _areaHeight = plan.Area.Height * 10f;
            _ground = plan.Area.Tiles.Length > 0 ? (float)plan.Area.Tiles.Average(t => t.Height) * 5f : 0;
            _area = area;
            _env = env;
            _space = space;
            _objects = [];
            _selected = null;
            if (keepCamera) Place();
            else Frame();
            Shown?.Invoke(resref, null);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or ArgumentException or NullReferenceException or IndexOutOfRangeException)
        {
            Clear();
            Shown?.Invoke(resref, e.Message);
        }
    }

    // ---- object markers ----

    /// <summary>The colour each kind of object is marked in, on the view and in the lists.</summary>
    public static Color KindColor(AreaObjectKind kind) => kind switch
    {
        AreaObjectKind.Creature => new Color("e5484d"),
        AreaObjectKind.Door => new Color("c98a4b"),
        AreaObjectKind.Encounter => new Color("d264c8"),
        AreaObjectKind.Item => new Color("f2c94c"),
        AreaObjectKind.Placeable => new Color("8fa3b8"),
        AreaObjectKind.Sound => new Color("4cc9d6"),
        AreaObjectKind.Store => new Color("5fbf6b"),
        AreaObjectKind.Trigger => new Color("f08a3c"),
        _ => new Color("5b8def"),
    };

    /// <summary>Marks the objects of the area now shown. They are read again on every <see cref="RefreshObjects"/>.</summary>
    public void SetObjects(IReadOnlyList<AreaObject> objects)
    {
        _objects = objects;
        _selected = null;
        RefreshObjects();
    }

    /// <summary>Puts every marker where its object now is; called after each edit and undo.</summary>
    public void RefreshObjects()
    {
        if (_space == null || !IsInstanceValid(_space)) return;
        _markers?.QueueFree();
        _markers = new Node3D { Name = "Markers" };
        _space.AddChild(_markers);
        _pins.Clear();
        _stem ??= new BoxMesh { Size = new Vector3(0.07f, 0.07f, PinHeight) };
        _head ??= new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 10, Rings = 5 };
        foreach (var o in _objects)
        {
            var pin = new Node3D { Position = new Vector3(o.X, o.Y, o.Z), Visible = !_hidden.Contains(o.Kind) };
            var material = o == _selected ? SelectedMaterial() : Material(o.Kind);
            // Placeables and doors already show as models; their markers stay small.
            float size = o.Kind is AreaObjectKind.Placeable or AreaObjectKind.Door ? 0.6f : 1f;
            pin.AddChild(new MeshInstance3D { Mesh = _stem, MaterialOverride = material, Position = new Vector3(0, 0, PinHeight / 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            pin.AddChild(new MeshInstance3D { Mesh = _head, MaterialOverride = material, Position = new Vector3(0, 0, PinHeight), Scale = Vector3.One * size * (o == _selected ? 1.7f : 1f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _markers.AddChild(pin);
            _pins[o] = pin;

            var outline = o.Outline();
            if (outline.Count < 2) continue;
            var lines = new ImmediateMesh();
            lines.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            // Lifted off the ground a little, where the tiles would otherwise hide it.
            foreach (var (x, y, z) in outline.Append(outline[0])) lines.SurfaceAddVertex(new Vector3(x, y, z + 0.15f));
            lines.SurfaceEnd();
            _markers.AddChild(new MeshInstance3D { Mesh = lines, MaterialOverride = material, Visible = pin.Visible, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    StandardMaterial3D Material(AreaObjectKind kind)
    {
        if (!_materials.TryGetValue(kind, out var m))
            _materials[kind] = m = new StandardMaterial3D { AlbedoColor = KindColor(kind), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        return m;
    }

    StandardMaterial3D SelectedMaterial() =>
        _selectedMaterial ??= new StandardMaterial3D { AlbedoColor = Colors.White, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };

    /// <summary>Shows or hides the markers of one kind. Hidden kinds cannot be picked.</summary>
    public void SetKindShown(AreaObjectKind kind, bool shown)
    {
        if (shown) _hidden.Remove(kind);
        else _hidden.Add(kind);
        RefreshObjects();
    }

    public bool KindShown(AreaObjectKind kind) => !_hidden.Contains(kind);

    /// <summary>The marked object, drawn white and through walls; null for none.</summary>
    public AreaObject? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            RefreshObjects();
        }
    }

    /// <summary>The object whose marker is nearest a point of the screen, within reach of a click; null for none.</summary>
    public AreaObject? Pick(Vector2 screen)
    {
        if (_space == null || !IsInstanceValid(_space)) return null;
        AreaObject? best = null;
        float bestDistance = PickRadius;
        var toWorld = _space.GlobalTransform;
        foreach (var o in _objects)
        {
            if (_hidden.Contains(o.Kind)) continue;
            // The head or the foot of the marker, whichever is nearer the click.
            foreach (float lift in new[] { PinHeight, 0f })
            {
                var world = toWorld * new Vector3(o.X, o.Y, o.Z + lift);
                if (_camera.IsPositionBehind(world)) continue;
                float d = _camera.UnprojectPosition(world).DistanceTo(screen);
                if (d < bestDistance) { bestDistance = d; best = o; }
            }
        }
        return best;
    }

    /// <summary>Turns the camera to look at an object, coming closer when it is far.</summary>
    /// <summary>Where an object's marker head is on the screen; null when it is behind the camera.</summary>
    public Vector2? ScreenOf(AreaObject o)
    {
        if (_space == null || !IsInstanceValid(_space)) return null;
        var world = _space.GlobalTransform * new Vector3(o.X, o.Y, o.Z + PinHeight);
        return _camera.IsPositionBehind(world) ? null : _camera.UnprojectPosition(world);
    }

    public void LookAt(AreaObject o)
    {
        if (_space == null || !IsInstanceValid(_space)) return;
        _target = _space.GlobalTransform * new Vector3(o.X, o.Y, o.Z);
        _distance = Math.Min(_distance, 30f);
        Place();
    }

    // ---- camera ----

    /// <summary>Puts the whole area in view.</summary>
    public void Frame()
    {
        _target = new Vector3(_areaWidth / 2, _ground, -_areaHeight / 2);
        _distance = Math.Clamp(Math.Max(_areaWidth, _areaHeight) * 1.1f, 25f, 400f);
        _yaw = 0.6f;
        _pitch = 0.9f;
        Place();
    }

    /// <summary>Turns the camera around what it looks at; radians.</summary>
    public void Orbit(float yaw, float pitch)
    {
        _yaw += yaw;
        _pitch = Math.Clamp(_pitch + pitch, 0.12f, 1.55f);
        Place();
    }

    /// <summary>Slides what the camera looks at across the ground; in screen directions, scaled by distance.</summary>
    public void Pan(float right, float forward)
    {
        float scale = _distance * 0.0016f;
        var r = new Vector3(MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
        var f = new Vector3(-MathF.Cos(_yaw), 0, -MathF.Sin(_yaw));
        _target += (r * right + f * forward) * scale;
        _target.X = Math.Clamp(_target.X, -20, _areaWidth + 20);
        _target.Z = Math.Clamp(_target.Z, -_areaHeight - 20, 20);
        Place();
    }

    public void Zoom(float factor)
    {
        _distance = Math.Clamp(_distance * factor, 4f, 600f);
        Place();
    }

    void Place()
    {
        float flat = MathF.Cos(_pitch) * _distance;
        _camera.Position = _target + new Vector3(MathF.Cos(_yaw) * flat, MathF.Sin(_pitch) * _distance, MathF.Sin(_yaw) * flat);
        _camera.LookAt(_target);
        // An editor shows the whole area: the distance fog counts from beyond its far side.
        if (_area != null && IsInstanceValid(_area))
            _area.FogCentre = _camera.GlobalPosition + (_target - _camera.GlobalPosition).Normalized() * (_distance + _areaWidth + _areaHeight);
    }
}
