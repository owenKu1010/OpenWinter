using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.Views;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module editor's 3D view: one area of the module as the game draws it, under a camera
/// the user moves, with a marker on every object placed in the area. The tiles are read
/// from the module file; the markers, and the models of placeables and doors, follow the
/// editor's own data, edits included. The view never writes.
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

    Node3D? _built, _space, _markers, _models;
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

    /// <summary>What the model of a placeable or a door was built from; a change of any of it builds the model again.</summary>
    readonly record struct Look(int Appearance, int Generic, int State, int Extra = 0);
    readonly Dictionary<GffStruct, (Node3D? View, Look Look)> _views = new(ReferenceEqualityComparer.Instance);
    GffStruct? _moving;
    Vector3 _movingTo;

    // The selected trigger's or encounter's outline: its corners are handles.
    /// <summary>How near a click must be to a corner to take hold of it, in screen pixels.</summary>
    const float CornerRadius = 16;
    /// <summary>How far outlines are lifted off the ground, where the tiles would otherwise hide them.</summary>
    const float OutlineLift = 0.15f;
    int? _activePoint, _movingPoint;
    Vector3 _movingPointTo;
    Node3D? _draft;
    StandardMaterial3D? _cornerMaterial;
    Mesh? _corner;

    /// <summary>Back from a test play: this camera shows the view again.</summary>
    public void TakeCamera() { if (_camera != null && IsInstanceValid(_camera)) _camera.MakeCurrent(); }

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
        if (_modelsPending) RefreshModels(); // creatures and items are built a few each frame
        if (_env == null || !_work.Visible) return;
        _env.FogEnabled = false;
        Rendering.FarCut.Set(null, 0f);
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
    /// <summary>Reads from the module's and the game's resources, one reader at a time; default when they are closed.</summary>
    public T? Read<T>(Func<ResMan, T> read)
    {
        var rm = _rm;
        if (rm == null) return default;
        lock (_reading) return read(rm);
    }

    public void Use(ResMan rm)
    {
        Release();
        _rm = rm;
        rm.AddFirst(_unsaved); // what the editor changed and has not saved comes before the file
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
        _unsaved.Files.Clear();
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
        _built = _space = _markers = _models = _draft = _groundMark = null;
        _sky = null;
        _sun = null;
        _plan = null;
        _movingPoint = null;
        _movingSpawn = _activeSpawn = null;
        _area = null;
        _env = null;
        _pins.Clear();
        _views.Clear();
        _itemLooks.Clear();
        _modelsPending = false;
        _moving = null;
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
            _sky = new WorldEnvironment { Environment = env };
            root.AddChild(_sky);
            root.AddChild(sun);
            _sun = sun;
            _plan = plan;
            area.Bind(env, sun, content);
            area.SetAllExplored(true); // an editor has no fog of war
            // Placeables and doors are drawn from the editor's data, in RefreshObjects, not from the file.
            _models = new Node3D { Name = "Models" };
            space.AddChild(_models);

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

    /// <summary>
    /// Marks the objects of the area now shown; given again whenever objects were added or
    /// taken away. The selection is kept by the caller, across the change.
    /// </summary>
    public void SetObjects(IReadOnlyList<AreaObject> objects, AreaObject? selected = null)
    {
        _objects = objects;
        _selected = selected;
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
        RefreshModels();
        _stem ??= new BoxMesh { Size = new Vector3(0.07f, 0.07f, PinHeight) };
        _head ??= new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 10, Rings = 5 };
        foreach (var o in _objects)
        {
            var at = Where(o);
            var pin = new Node3D { Position = at, Visible = !_hidden.Contains(o.Kind) };
            var material = o == _selected ? SelectedMaterial() : Material(o.Kind);
            // What already shows as a model keeps a small marker.
            float size = _views.TryGetValue(o.Node, out var model) && model.View != null ? 0.6f : 1f;
            pin.AddChild(new MeshInstance3D { Mesh = _stem, MaterialOverride = material, Position = new Vector3(0, 0, PinHeight / 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            pin.AddChild(new MeshInstance3D { Mesh = _head, MaterialOverride = material, Position = new Vector3(0, 0, PinHeight), Scale = Vector3.One * size * (o == _selected ? 1.7f : 1f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _markers.AddChild(pin);
            _pins[o] = pin;

            var shift = at - new Vector3(o.X, o.Y, o.Z); // an object being dragged takes its outline along
            var outline = o.Outline().Select(p => new Vector3(p.X, p.Y, p.Z + OutlineLift) + shift).ToList();
            if (o == _selected && _movingPoint is { } held && held < outline.Count) outline[held] = _movingPointTo + new Vector3(0, 0, OutlineLift);
            AddSpawnMarkers(o, at, shift, pin.Visible, material);
            if (outline.Count < 2) continue;
            var lines = new ImmediateMesh();
            lines.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            foreach (var point in outline.Append(outline[0])) lines.SurfaceAddVertex(point);
            lines.SurfaceEnd();
            _markers.AddChild(new MeshInstance3D { Mesh = lines, MaterialOverride = material, Visible = pin.Visible, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            if (o != _selected || !pin.Visible || !OutlineEdit.Has(o.Kind)) continue;
            // The selected outline's corners are handles: the chosen one larger and in the accent colour.
            for (int i = 0; i < outline.Count; i++)
                _markers.AddChild(Corner(outline[i], i == _activePoint));
        }
    }

    /// <summary>The size of a corner handle: it keeps about the same size on the screen as the camera moves away.</summary>
    float CornerSize => Math.Clamp(_distance * 0.011f, 0.22f, 3f);

    MeshInstance3D Corner(Vector3 at, bool active)
    {
        _corner ??= new BoxMesh { Size = Vector3.One };
        _cornerMaterial ??= new StandardMaterial3D { AlbedoColor = new Color("ffd24a"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };
        return new MeshInstance3D
        {
            Mesh = _corner, Position = at, Scale = Vector3.One * CornerSize * (active ? 1.7f : 1f),
            MaterialOverride = active ? _cornerMaterial : SelectedMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>The chosen corner of the selected outline, drawn larger; null for none.</summary>
    public int? ActivePoint
    {
        get => _activePoint;
        set
        {
            if (_activePoint == value) return;
            _activePoint = value;
            RefreshObjects();
        }
    }

    /// <summary>The corner of the selected object's outline under a point of the screen; null for none.</summary>
    public int? PickPoint(Vector2 screen)
    {
        if (_space == null || !IsInstanceValid(_space) || _selected is not { } o || !OutlineEdit.Has(o.Kind) || _hidden.Contains(o.Kind)) return null;
        int? best = null;
        float bestDistance = CornerRadius;
        var toWorld = _space.GlobalTransform;
        var outline = o.Outline();
        for (int i = 0; i < outline.Count; i++)
        {
            var world = toWorld * new Vector3(outline[i].X, outline[i].Y, outline[i].Z + OutlineLift);
            if (_camera.IsPositionBehind(world)) continue;
            float d = _camera.UnprojectPosition(world).DistanceTo(screen);
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        PickDistance = bestDistance;
        return best;
    }

    /// <summary>How far, on the screen, the last picked corner or spawn point was from the click.</summary>
    public float PickDistance { get; private set; }

    /// <summary>Where a corner of the selected outline is on the screen; null when there is none or it is behind the camera.</summary>
    public Vector2? ScreenOfPoint(int index)
    {
        if (_space == null || !IsInstanceValid(_space) || _selected is not { } o || o.Outline() is not { } outline || index < 0 || index >= outline.Count) return null;
        var world = _space.GlobalTransform * new Vector3(outline[index].X, outline[index].Y, outline[index].Z + OutlineLift);
        return _camera.IsPositionBehind(world) ? null : _camera.UnprojectPosition(world);
    }

    /// <summary>Where a point of the area is on the screen.</summary>
    public Vector2? ScreenOfSpot(Vector3 area)
    {
        if (_space == null || !IsInstanceValid(_space)) return null;
        var world = _space.GlobalTransform * area;
        return _camera.IsPositionBehind(world) ? null : _camera.UnprojectPosition(world);
    }

    /// <summary>Shows a corner of the selected outline at another place while it is dragged; null puts it back.</summary>
    public void ShowPointMoving(int? index, Vector3 to = default)
    {
        _movingPoint = index;
        _movingPointTo = to;
        RefreshObjects();
    }

    /// <summary>
    /// The outline being drawn: the corners clicked so far, and where the pointer now is.
    /// Null corners end the drawing.
    /// </summary>
    public void SetDraft(IReadOnlyList<Vector3>? corners, Vector3? pointer)
    {
        if (_draft != null && IsInstanceValid(_draft)) _draft.QueueFree();
        _draft = null;
        if (corners == null || _space == null || !IsInstanceValid(_space)) return;
        _draft = new Node3D { Name = "Draft" };
        _space.AddChild(_draft);
        var lift = new Vector3(0, 0, OutlineLift);
        var line = corners.Select(c => c + lift).ToList();
        foreach (var c in line) _draft.AddChild(Corner(c, true));
        if (pointer is { } p) line.Add(p + lift);
        if (line.Count < 2) return;
        if (line.Count > 2) line.Add(line[0]); // closed, as it will be
        var lines = new ImmediateMesh();
        lines.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        foreach (var c in line) lines.SurfaceAddVertex(c);
        lines.SurfaceEnd();
        _draft.AddChild(new MeshInstance3D { Mesh = lines, MaterialOverride = _cornerMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>Where an object is drawn: where its data says, or where a drag now holds it.</summary>
    Vector3 Where(AreaObject o) => ReferenceEquals(o.Node, _moving) ? _movingTo : new Vector3(o.X, o.Y, o.Z);

    static int Number(GffStruct node, string label) => node.Find(label)?.Value is uint v ? (int)v : 0;

    /// <summary>
    /// Brings the models of placeables and doors in line with the data: one for each object,
    /// where the object now is, built again when its appearance changed, gone when the object is.
    /// </summary>
    void RefreshModels()
    {
        if (_models == null || !IsInstanceValid(_models) || _content == null) return;
        var seen = new HashSet<GffStruct>(ReferenceEqualityComparer.Instance);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _modelsPending = false;
        foreach (var o in _objects)
        {
            if (Modelled(o.Kind))
            {
                seen.Add(o.Node);
                if (!RefreshModelled(o, clock)) _modelsPending = true;
                continue;
            }
            if (o.Kind is not (AreaObjectKind.Placeable or AreaObjectKind.Door)) continue;
            seen.Add(o.Node);
            var look = new Look(Number(o.Node, "Appearance"), Number(o.Node, "GenericType"), Number(o.Node, "AnimationState"));
            var at = Where(o);
            var position = new System.Numerics.Vector3(at.X, at.Y, at.Z);
            float facing = ObjectEdit.Facing(o.Node) ?? 0;
            if (_views.TryGetValue(o.Node, out var had) && had.Look == look)
            {
                (had.View as ObjectView)?.ApplyUpdate(new UpdateMessage { Position = position, Facing = facing });
                if (had.View != null) had.View.Visible = !_hidden.Contains(o.Kind);
                if (o.Kind == AreaObjectKind.Placeable && had.View != null) ApplyLook(had.View, o.Node);
                continue;
            }
            had.View?.QueueFree();
            StaticObjectView? view = null;
            try
            {
                view = StaticObjectView.Create(new SpawnMessage
                {
                    ObjectId = (uint)(_views.Count + 1), Kind = o.Kind == AreaObjectKind.Door ? ObjectKind.Door : ObjectKind.Placeable,
                    Position = position, Facing = facing,
                    Appearance = new Appearance { Type = look.Appearance, GenericDoorType = look.Generic },
                    // AnimationState: 1 open, 3 destroyed, 4 activated (as the server reads it).
                    Flags = o.Kind == AreaObjectKind.Placeable ? look.State switch { 1 => ObjectFlags.Open, 3 => ObjectFlags.Dead, 4 => ObjectFlags.Activated, _ => 0 } : 0,
                }, _content);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or ArgumentException or IndexOutOfRangeException)
            {
                GD.PrintErr($"[editor] model of {o.Kind} [{o.Index}]: {e.Message}"); // the marker still shows where it is
            }
            if (view != null) { view.Visible = !_hidden.Contains(o.Kind); _models.AddChild(view); }
            if (o.Kind == AreaObjectKind.Placeable && view != null) ApplyLook(view, o.Node);
            _views[o.Node] = (view, look);
        }
        foreach (var gone in _views.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _views[gone].View?.QueueFree();
            _views.Remove(gone);
        }
    }

    /// <summary>
    /// Shows an object at another place while it is dragged, without changing its data;
    /// null puts everything back where the data says.
    /// </summary>
    public void ShowMoving(AreaObject? o, Vector3 to = default)
    {
        _moving = o?.Node;
        _movingTo = to;
        RefreshObjects();
    }

    /// <summary>
    /// The point of the area under a point of the screen, in area coordinates: on the walkable
    /// ground where the ray meets it, else on the level plane at <paramref name="fallbackZ"/>.
    /// </summary>
    public Vector3? Ground(Vector2 screen, float fallbackZ)
    {
        if (_space == null || !IsInstanceValid(_space)) return null;
        var toArea = _space.GlobalTransform.AffineInverse();
        var from = toArea * _camera.ProjectRayOrigin(screen);
        var dir = (toArea.Basis * _camera.ProjectRayNormal(screen)).Normalized();
        float best = float.MaxValue;
        if (_area != null && IsInstanceValid(_area))
        {
            var tris = _area.WalkTriangles;
            for (int i = 0; i + 2 < tris.Count; i += 3)
                if (RayTriangle(from, dir, tris[i], tris[i + 1], tris[i + 2]) is { } t && t < best) best = t;
        }
        if (best < float.MaxValue) return from + dir * best;
        float plane = Math.Abs(dir.Z) > 1e-6f ? (fallbackZ - from.Z) / dir.Z : -1;
        return plane >= 0 && plane < 2000 ? from + dir * plane : null;
    }

    /// <summary>The distance along a ray to a triangle, either side of it; null when the ray misses.</summary>
    static float? RayTriangle(Vector3 from, Vector3 dir, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var p = dir.Cross(ac);
        float det = ab.Dot(p);
        if (Math.Abs(det) < 1e-7f) return null;
        float inv = 1 / det;
        var s = from - a;
        float u = s.Dot(p) * inv;
        if (u < 0 || u > 1) return null;
        var q = s.Cross(ab);
        float v = dir.Dot(q) * inv;
        if (v < 0 || u + v > 1) return null;
        float t = ac.Dot(q) * inv;
        return t > 1e-4f ? t : null;
    }

    /// <summary>The middle of the view on the screen: where new objects are put.</summary>
    public Vector2 ScreenCentre => _camera.UnprojectPosition(_target);

    StandardMaterial3D Material(AreaObjectKind kind)
    {
        if (!_materials.TryGetValue(kind, out var m))
            _materials[kind] = m = new StandardMaterial3D { AlbedoColor = KindColor(kind), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        return m;
    }

    StandardMaterial3D SelectedMaterial() =>
        _selectedMaterial ??= new StandardMaterial3D { AlbedoColor = Colors.White, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };

    /// <summary>Shows or hides one kind: its markers, outlines and models. Hidden kinds cannot be picked.</summary>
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
        if (_selected != null && OutlineEdit.Has(_selected.Kind)) RefreshObjects(); // corner and spawn point handles keep their size on the screen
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
