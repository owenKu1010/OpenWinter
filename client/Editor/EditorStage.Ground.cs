using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.Views;
using OpenWinter.Editor.Tiles;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The ground of the shown area: its tiles drawn again from the editor's own data when they
/// change, and the mark of where a ground brush would act.
/// </summary>
public partial class EditorStage
{
    MenuStage.Plan? _plan;
    WorldEnvironment? _sky;
    DirectionalLight3D? _sun;
    Node3D? _groundMark;
    StandardMaterial3D? _groundMaterial;

    /// <summary>Whether the tiles on show are these.</summary>
    public bool Shows(IReadOnlyList<TileCell> cells)
    {
        if (_plan == null || _plan.Area.Tiles.Length != cells.Count) return false;
        var tiles = _plan.Area.Tiles;
        for (int i = 0; i < tiles.Length; i++)
            if (tiles[i].Id != cells[i].Id || tiles[i].Orientation != cells[i].Orientation || tiles[i].Height != cells[i].Height) return false;
        return true;
    }

    /// <summary>
    /// Draws the shown area's tiles again as these cells, in place: the camera, the markers
    /// and the models stay. False when no area is shown, the cells are not this area's, or
    /// a tile's model could not be read (the view then keeps what it showed).
    /// </summary>
    public bool Retile(IReadOnlyList<TileCell> cells)
    {
        if (_plan == null || _content == null || _space == null || !IsInstanceValid(_space) || _built == null) return false;
        if (_plan.Area.Tiles.Length != cells.Count) return false;
        if (Shows(cells)) return true;
        var before = _plan.Area.Tiles;
        var tiles = (TileInfo[])before.Clone();
        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i].Id = cells[i].Id;
            tiles[i].Orientation = (byte)cells[i].Orientation;
            tiles[i].Height = (sbyte)Math.Clamp(cells[i].Height, sbyte.MinValue, sbyte.MaxValue);
        }
        _plan.Area.Tiles = tiles;
        AreaView area;
        Godot.Environment env;
        DirectionalLight3D sun;
        try
        {
            lock (_reading) area = AreaView.Build(_plan.Area, _content, out env, out sun);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or ArgumentException or NullReferenceException or IndexOutOfRangeException)
        {
            _plan.Area.Tiles = before;
            GD.PrintErr("[editor] tiles: " + e.Message);
            return false;
        }
        if (_area != null && IsInstanceValid(_area)) { _space.RemoveChild(_area); _area.QueueFree(); }
        if (_sky != null && IsInstanceValid(_sky)) { _built.RemoveChild(_sky); _sky.QueueFree(); }
        if (_sun != null && IsInstanceValid(_sun)) { _built.RemoveChild(_sun); _sun.QueueFree(); }
        _space.AddChild(area);
        _space.MoveChild(area, 0);
        _sky = new WorldEnvironment { Environment = env };
        _built.AddChild(_sky);
        _built.AddChild(sun);
        _sun = sun;
        area.Bind(env, sun, _content);
        area.SetAllExplored(true);
        _area = area;
        _env = env;
        return true;
    }

    /// <summary>
    /// Marks where a ground brush would act: lines through the given points of the area, each
    /// list one line. Null takes the mark away.
    /// </summary>
    public void SetGroundMark(IReadOnlyList<Vector3[]>? lines)
    {
        if (_groundMark != null && IsInstanceValid(_groundMark)) _groundMark.QueueFree();
        _groundMark = null;
        if (lines == null || lines.Count == 0 || _space == null || !IsInstanceValid(_space)) return;
        _groundMaterial ??= new StandardMaterial3D { AlbedoColor = new Color("4ad9ff"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };
        _groundMark = new Node3D { Name = "GroundMark" };
        _space.AddChild(_groundMark);
        var lift = new Vector3(0, 0, OutlineLift);
        var mesh = new ImmediateMesh();
        foreach (var line in lines)
        {
            if (line.Length == 1)
            {
                _groundMark.AddChild(new MeshInstance3D
                {
                    Mesh = _corner ??= new BoxMesh { Size = Vector3.One }, Position = line[0] + lift, Scale = Vector3.One * CornerSize * 1.6f,
                    MaterialOverride = _groundMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
                continue;
            }
            mesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            foreach (var p in line) mesh.SurfaceAddVertex(p + lift);
            mesh.SurfaceEnd();
        }
        if (mesh.GetSurfaceCount() > 0)
            _groundMark.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = _groundMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
