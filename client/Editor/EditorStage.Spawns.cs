using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client.Editor;

// The places an encounter's creatures appear at. Every encounter shows its spawn points as
// small downward cones; those of the selected encounter are handles that can be taken hold of.
public partial class EditorStage
{
    int? _activeSpawn, _movingSpawn;
    Vector3 _movingSpawnTo;
    Mesh? _spawnMesh;

    /// <summary>How far above the ground a spawn point's cone stands, so that it shows over the tiles.</summary>
    const float SpawnLift = 0.45f;

    /// <summary>Where the spawn points of an object are drawn: the data, moved along with a dragged encounter, one of them at the pointer while it is dragged.</summary>
    List<Vector3> SpawnSpots(AreaObject o, Vector3 shift)
    {
        var spots = SpawnPointEdit.Points(o).Select(p => new Vector3(p.X, p.Y, p.Z) + shift).ToList();
        if (o == _selected && _movingSpawn is { } held && held < spots.Count) spots[held] = _movingSpawnTo;
        return spots;
    }

    /// <summary>Draws an encounter's spawn points into the markers; called for each object by RefreshObjects.</summary>
    void AddSpawnMarkers(AreaObject o, Vector3 at, Vector3 shift, bool visible, Material material)
    {
        if (_markers == null || !visible || !SpawnPointEdit.Has(o.Kind)) return;
        var spots = SpawnSpots(o, shift);
        if (spots.Count == 0) return;
        // A cone standing on its tip: nothing else in the view has that shape.
        _spawnMesh ??= new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0, Height = 1, RadialSegments = 8, Rings = 1 };
        _cornerMaterial ??= new StandardMaterial3D { AlbedoColor = new Color("ffd24a"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true };
        bool selected = o == _selected;
        float size = selected ? Math.Max(CornerSize * 1.6f, 0.5f) : 0.5f;
        for (int i = 0; i < spots.Count; i++)
        {
            bool active = selected && i == _activeSpawn;
            _markers.AddChild(new MeshInstance3D
            {
                Mesh = _spawnMesh, Position = spots[i] + new Vector3(0, 0, SpawnLift),
                // The mesh's axis is Y; the area's up is Z.
                Basis = new Basis(Vector3.Right, Mathf.Pi / 2).Scaled(Vector3.One * size * (active ? 1.6f : 1f)),
                MaterialOverride = active ? _cornerMaterial : material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        if (!selected) return;
        // The selected encounter is tied to its spawn points, which may lie far outside its outline.
        var lines = new ImmediateMesh();
        lines.SurfaceBegin(Mesh.PrimitiveType.Lines);
        foreach (var spot in spots)
        {
            lines.SurfaceAddVertex(at + new Vector3(0, 0, OutlineLift));
            lines.SurfaceAddVertex(spot + new Vector3(0, 0, OutlineLift));
        }
        lines.SurfaceEnd();
        _markers.AddChild(new MeshInstance3D { Mesh = lines, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>The chosen spawn point of the selected encounter, drawn larger; null for none.</summary>
    public int? ActiveSpawn
    {
        get => _activeSpawn;
        set
        {
            if (_activeSpawn == value) return;
            _activeSpawn = value;
            RefreshObjects();
        }
    }

    /// <summary>The spawn point of the selected encounter under a point of the screen; null for none.</summary>
    public int? PickSpawn(Vector2 screen)
    {
        if (_space == null || !IsInstanceValid(_space) || _selected is not { } o || !SpawnPointEdit.Has(o.Kind) || _hidden.Contains(o.Kind)) return null;
        int? best = null;
        float bestDistance = CornerRadius;
        var spots = SpawnPointEdit.Points(o);
        for (int i = 0; i < spots.Count; i++)
        {
            // The cone or its foot, whichever is nearer the click.
            foreach (float lift in new[] { SpawnLift, 0f })
            {
                var world = _space.GlobalTransform * new Vector3(spots[i].X, spots[i].Y, spots[i].Z + lift);
                if (_camera.IsPositionBehind(world)) continue;
                float d = _camera.UnprojectPosition(world).DistanceTo(screen);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
        }
        PickDistance = bestDistance;
        return best;
    }

    /// <summary>Where a spawn point of the selected encounter is on the screen; null when there is none or it is behind the camera.</summary>
    public Vector2? ScreenOfSpawn(int index)
    {
        if (_selected is not { } o || SpawnPointEdit.Points(o) is not { } spots || index < 0 || index >= spots.Count) return null;
        return ScreenOfSpot(new Vector3(spots[index].X, spots[index].Y, spots[index].Z + SpawnLift));
    }

    /// <summary>Shows a spawn point of the selected encounter at another place while it is dragged; null puts it back.</summary>
    public void ShowSpawnMoving(int? index, Vector3 to = default)
    {
        _movingSpawn = index;
        _movingSpawnTo = to;
        RefreshObjects();
    }
}
