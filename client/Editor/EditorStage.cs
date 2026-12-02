using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.Views;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module editor's 3D view: one area of the module as the game draws it, under a camera
/// the user moves. The view reads the module file; it never writes.
/// </summary>
public partial class EditorStage : Node3D
{
    /// <summary>Raised on the main thread when an area has been built (null: it could not be).</summary>
    public event Action<string, string?>? Shown;

    Node3D? _built;
    AreaView? _area;
    Godot.Environment? _env;
    Camera3D _camera = null!;
    DirectionalLight3D _work = null!;
    Vector3 _target;
    float _yaw = 0.6f, _pitch = 0.9f, _distance = 60;
    float _areaWidth = 10, _areaHeight = 10, _ground;
    int _request;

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

    public override void _Process(double delta)
    {
        // With the work light on the area is shown plainly: no fog or haze between the camera and the tiles.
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

    /// <summary>Builds the area in the background and shows it in place of the current one.</summary>
    public void Show(GamePaths paths, string modulePath, string areaResRef)
    {
        int request = ++_request;
        _ = Task.Run(() =>
        {
            try { return (Plan: MenuStage.Prepare(paths, modulePath, areaResRef, false), Error: (string?)null); }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException)
            {
                return (Plan: null, Error: e.Message);
            }
        }).ContinueWith(t => Callable.From(() =>
        {
            if (request != _request || !IsInsideTree()) return;
            var (plan, error) = t.IsCompletedSuccessfully ? t.Result : (null, t.Exception?.GetBaseException().Message);
            Build(areaResRef, plan, error);
        }).CallDeferred());
    }

    void Build(string resref, MenuStage.Plan? plan, string? error)
    {
        _built?.QueueFree();
        _built = null;
        _area = null;
        _env = null;
        if (plan == null)
        {
            Shown?.Invoke(resref, error ?? "The area could not be read.");
            return;
        }
        try
        {
            var root = new Node3D { Name = "Area" };
            AddChild(root);
            _built = root;
            var content = new ClientContent(plan.Rm);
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
            Frame();
            Shown?.Invoke(resref, null);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or ArgumentException or NullReferenceException or IndexOutOfRangeException)
        {
            _built?.QueueFree();
            _built = null;
            Shown?.Invoke(resref, e.Message);
        }
    }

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
