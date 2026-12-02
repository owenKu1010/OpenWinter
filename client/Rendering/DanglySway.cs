using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// Makes a model's danglymeshes (cloaks, hair, banners) trail behind its movement and stir in the air. The mesh carries
/// three blend shapes that move each vertex along one axis by as far as its constraint lets it go
/// (<see cref="ModelBuilder"/>); this node, one per mesh instance, drives them with a damped spring. How the original
/// moves them exactly isn't published: this is an approximation from what the model's displacement, tightness and
/// period are documented to mean (how far, how stiff, how fast).
/// </summary>
public sealed partial class DanglySway : Node
{
    /// <summary>Mesh metadata: a Vector2 of the danglymeshes' tightness and period (averaged over the mesh).</summary>
    public const string Meta = "ow_dangly";
    public static readonly string[] Shapes = ["sway_x", "sway_y", "sway_z"];
    /// <summary>How much the still air moves things: 1 outdoors, less indoors.</summary>
    public static float Breeze = 1f;
    const float Range = 45f;

    MeshInstance3D _mesh = null!;
    readonly int[] _shape = new int[3];
    float _stiffness = 4f, _rate = 1f, _phase;
    Vector3 _offset, _speed, _last;
    bool _placed, _still = true;

    /// <summary>Gives a mesh instance its sway, if its mesh has danglymeshes in it.</summary>
    public static void Attach(MeshInstance3D instance)
    {
        if (instance.Mesh is not ArrayMesh mesh || !mesh.HasMeta(Meta)) return;
        var set = mesh.GetMeta(Meta).AsVector2();
        instance.AddChild(new DanglySway
        {
            Name = "DanglySway", _mesh = instance,
            _stiffness = Mathf.Clamp(1.5f + set.X * 0.8f, 1.5f, 12f), _rate = 0.5f + Mathf.Clamp(set.Y, 0f, 10f) * 0.15f,
            _phase = GD.Randf() * Mathf.Tau,
        });
    }

    public override void _Ready()
    {
        for (int i = 0; i < 3; i++) _shape[i] = _mesh.FindBlendShapeByName(Shapes[i]);
        if (_shape.Any(s => s < 0)) SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (!_mesh.IsVisibleInTree()) { _placed = false; return; }
        var xf = _mesh.GlobalTransform;
        float dt = Mathf.Min((float)delta, 0.05f);
        var moved = _placed && dt > 0 ? (xf.Origin - _last) / dt : Vector3.Zero;
        _last = xf.Origin;
        _placed = true;
        // A jump (a teleport, a new area) is not movement.
        if (moved.LengthSquared() > 30f * 30f) moved = Vector3.Zero;
        if (GetViewport()?.GetCamera3D() is { } camera && camera.GlobalPosition.DistanceSquaredTo(xf.Origin) > Range * Range)
        {
            if (!_still) Set(Vector3.Zero);
            return;
        }
        float t = Time.GetTicksMsec() / 1000f * _rate + _phase;
        var air = new Vector3(Mathf.Sin(t) + 0.4f * Mathf.Sin(t * 2.3f + 1f), 0.15f * Mathf.Sin(t * 1.7f), Mathf.Cos(t * 0.73f) + 0.4f * Mathf.Sin(t * 1.9f)) * 0.22f * Breeze;
        var pull = (-moved * 0.22f).LimitLength(1f) + air;
        pull.Y *= 0.4f;
        var target = xf.Basis.Orthonormalized().Transposed() * pull;
        _speed += ((target - _offset) * _stiffness * _stiffness - _speed * _stiffness) * dt;
        _offset = (_offset + _speed * dt).LimitLength(1.2f);
        Set(_offset);
    }

    void Set(Vector3 offset)
    {
        _still = offset == Vector3.Zero;
        if (_still) { _offset = Vector3.Zero; _speed = Vector3.Zero; }
        for (int i = 0; i < 3; i++) _mesh.SetBlendShapeValue(_shape[i], offset[i]);
    }
}
