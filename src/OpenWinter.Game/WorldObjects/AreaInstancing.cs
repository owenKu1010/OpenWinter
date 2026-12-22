using System.Collections;
using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Models;
using OpenWinter.Aurora.Resources;
using OpenWinter.Content;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.WorldObjects;

/// <summary>CreateArea / CopyArea / DestroyArea: run-time area instances with generated "nw_N" resrefs.</summary>
public static class AreaInstancing
{
    /// <summary>The lowest free "nw_N" resref.</summary>
    static string NextResRef(World world)
    {
        for (int n = 0; ; n++)
        {
            string r = "nw_" + n;
            if (!world.Areas.Any(a => a.ResRef.Equals(r, StringComparison.OrdinalIgnoreCase))) return r;
        }
    }

    static AreaLoader Loader(World world) => world.Loader ?? new AreaLoader(world);

    /// <summary>Instances a module area from its ARE/GIT. Spawn scripts run after the current script.</summary>
    public static Area? Create(World world, string sourceResRef, string newTag, string newName)
    {
        // Only module areas (with .are data) can be instanced; run-time "nw_" copies can't.
        if (string.IsNullOrEmpty(sourceResRef) || !world.Resources.Contains(sourceResRef, ResType.Are)) return null;
        Area area;
        try
        {
            var are = world.Resources.ReadGff(sourceResRef, ResType.Are) ?? throw new FileNotFoundException(sourceResRef);
            var git = world.Resources.ReadGff(sourceResRef, ResType.Git) ?? new GffStruct();
            world.System<TileOverrides>().Apply(sourceResRef, are);
            area = Loader(world).Load(sourceResRef, are, git);
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException) { return null; }
        area.SourceResRef = sourceResRef;
        area.ResRef = NextResRef(world);
        Finish(world, area, newTag, newName);
        // Placed creatures bring their items like at module load (OnAcquireItem), then spawn.
        foreach (var c in area.Objects.OfType<Creature>().ToList()) world.Inventory.FireSpawnAcquires(c);
        world.After(0, () =>
        {
            foreach (var c in area.Objects.OfType<Creature>().ToList())
                world.RunEvent(c, "ScriptSpawn", new EventContext());
        });
        return area;
    }

    /// <summary>The source resref of an area painted from terrain (<see cref="CreateTerrain"/>): no ARE or GIT stands behind it.</summary>
    public const string TerrainSource = "ow_terrain";
    /// <summary>The most tiles a painted area has on a side. Toolset areas stop at 32; nothing in the engine or the wire does.</summary>
    public const int MaxTerrainSize = 64;

    /// <summary>
    /// An empty area of a tileset, its tiles picked from the terrain a script painted (request 167): no ARE or GIT of the
    /// module is behind it. <paramref name="terrain"/> is <see cref="TerrainPainter.Paint"/>'s commands over the set's
    /// default terrain. Null when the tileset is unknown, the size is outside 1-32, the commands cannot be read or the
    /// set has no tiles for it.
    /// </summary>
    public static Area? CreateTerrain(World world, string tileset, int width, int height, string terrain, string newTag, string newName)
    {
        if (width is < 1 or > MaxTerrainSize || height is < 1 or > MaxTerrainSize || world.Resources.Tileset(tileset) is not { } set) return null;
        var grid = new TerrainGrid(width, height, new TileCorner(TerrainPainter.Default(set), 0));
        if (!TerrainPainter.Paint(set, grid, terrain, out _) || TerrainPainter.Solve(set, grid) is not { } tiles) return null;
        var are = new GffStruct();
        are.SetString("Tag", newTag);
        are.SetLocString("Name", new LocString(newName));
        are.SetResRef("Tileset", tileset.ToLowerInvariant());
        are.SetInt("Width", width);
        are.SetInt("Height", height);
        are.SetList("Tile_List", tiles.Select(t => new GffStruct(1).SetInt("Tile_ID", t.Id).SetInt("Tile_Orientation", t.Orientation)
            .SetInt("Tile_Height", t.Height)).ToList());
        var area = Loader(world).Load(TerrainSource, are, new GffStruct());
        area.SourceResRef = TerrainSource;
        area.ResRef = NextResRef(world);
        Finish(world, area, newTag, newName);
        return area;
    }

    /// <summary>
    /// Repaints part of an area's terrain (<see cref="TerrainPainter.Paint"/>'s commands over the corners its tiles show
    /// now), picks the tiles again, rebuilds the walkmesh and tells the clients. 1 done (also when nothing changed),
    /// -1 the area's tileset is unknown, -2 the commands cannot be read, -3 the set has no tiles for it (nothing changed).
    /// </summary>
    public static int PaintTerrain(World world, Area area, string terrain)
    {
        int code = PlanTerrain(world, area, terrain, out var planned, out var changed);
        if (code != 1 || changed.Count == 0) return code;
        foreach (int i in changed) area.Tiles[i] = planned[i];
        Scripting.Functions.AreaFunctions.TilesChanged(world, area, changed, 4, geometry: true);
        area.ResetPathfinders();
        return 1;
    }

    /// <summary>
    /// What <see cref="PaintTerrain"/> would make of the tiles, without changing the area: 1 planned (<paramref name="planned"/> has
    /// every tile, <paramref name="changed"/> the indexes that differ), or the negative codes PaintTerrain gives.
    /// </summary>
    internal static int PlanTerrain(World world, Area area, string terrain, out Net.TileInfo[] planned, out List<int> changed)
    {
        planned = area.Tiles; changed = [];
        if (world.Resources.Tileset(area.Tileset) is not { } set) return -1;
        var grid = TerrainPainter.Read(set, area.Width, area.Height, i => i < area.Tiles.Length
            ? new TerrainTile(area.Tiles[i].Id, area.Tiles[i].Orientation, area.Tiles[i].Height) : new TerrainTile(-1, 0, 0));
        if (!TerrainPainter.Paint(set, grid, terrain, out _)) return -2;
        if (TerrainPainter.Solve(set, grid) is not { } tiles || tiles.Length != area.Tiles.Length) return -3;
        planned = (Net.TileInfo[])area.Tiles.Clone();
        for (int i = 0; i < tiles.Length; i++)
        {
            ref var t = ref planned[i];
            // A tile already of the right shape stays as it is (features and hand-set tiles are not reshuffled).
            if (set.Tile(t.Id) is { } now && set.Tile(tiles[i].Id) is { } want && t.Height == tiles[i].Height
                && now.Rotated(t.Orientation).Corners.Matches(want.Rotated(tiles[i].Orientation).Corners)) continue;
            t.Id = tiles[i].Id; t.Orientation = (byte)tiles[i].Orientation; t.Height = (sbyte)tiles[i].Height;
            changed.Add(i);
        }
        return 1;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Area, Dictionary<int, Net.TileInfo[]>> Marks = new();
    static int _nextMark;

    /// <summary>Remembers the area's tiles as they are now (request 415, a spell that changes the ground for a while); the mark number, never 0. Marks are not saved with the game.</summary>
    public static int MarkTerrain(Area area)
    {
        int id = ++_nextMark;
        Marks.GetOrCreateValue(area)[id] = (Net.TileInfo[])area.Tiles.Clone();
        return id;
    }

    /// <summary>
    /// Puts the tiles back as a mark had them, rebuilds the walkmesh and tells the clients, and forgets the mark. 1 done
    /// (also when nothing differs), -1 there is no such mark (never made, already used, or lost with a reload).
    /// </summary>
    public static int RevertTerrain(World world, Area area, int mark)
    {
        if (!Marks.TryGetValue(area, out var marks) || !marks.Remove(mark, out var saved) || saved.Length != area.Tiles.Length) return -1;
        var changed = new List<int>();
        for (int i = 0; i < saved.Length; i++)
        {
            if (area.Tiles[i].Equals(saved[i])) continue;
            area.Tiles[i] = saved[i];
            changed.Add(i);
        }
        if (changed.Count == 0) return 1;
        Scripting.Functions.AreaFunctions.TilesChanged(world, area, changed, 4, geometry: true);
        area.ResetPathfinders();
        return 1;
    }

    /// <summary>Forgets a mark without putting anything back. 1 forgotten, -1 no such mark.</summary>
    public static int ForgetTerrain(Area area, int mark) => Marks.TryGetValue(area, out var m) && m.Remove(mark) ? 1 : -1;

    /// <summary>
    /// Makes an area built from data (JsonToObject of the combined area format) a run-time instance with the next
    /// "nw_N" resref. Its objects come with their saved state; no spawn scripts run.
    /// </summary>
    public static Area Adopt(World world, Area area)
    {
        if (area.SourceResRef.Length == 0) area.SourceResRef = area.ResRef;
        area.ResRef = NextResRef(world);
        Finish(world, area, "", "");
        return area;
    }

    static void Finish(World world, Area area, string newTag, string newName)
    {
        if (newTag.Length > 0) world.SetTag(area, newTag);
        if (newName.Length > 0) area.Name = new LocString(newName);
        world.Areas = [.. world.Areas, area];
        DoorService.SyncWalkmesh(area);
    }

    /// <summary>Copies an area with its current state and everything in it except players.</summary>
    public static Area? Copy(World world, Area source, string newTag, string newName)
    {
        var area = new Area
        {
            ResRef = NextResRef(world),
            SourceResRef = source.SourceResRef.Length > 0 ? source.SourceResRef : source.ResRef,
            Are = source.Are,
            Tag = source.Tag,
            Name = source.Name.Clone(),
            Description = source.Description,
            Tileset = source.Tileset,
            Width = source.Width,
            Height = source.Height,
            Tiles = (Net.TileInfo[])source.Tiles.Clone(),
            TileHeightStep = source.TileHeightStep,
            Environment = source.Environment?.Clone(),
        };
        foreach (var kv in source.Scripts) area.Scripts[kv.Key] = kv.Value;
        CopyLocals(source.Locals, area.Locals);
        world.Register(area);

        foreach (var o in source.Objects.ToList())
        {
            if (o.IsDestroyed || o is Creature { IsPC: true }) continue;
            var copy = ObjectCloner.Clone(world, o);
            copy.Area = area;
            area.Objects.Add(copy);
            if (copy is Door d) d.WalkmeshOwner = (int)d.Id;
        }
        WalkmeshBuilder.Rebuild(world, area);
        Finish(world, area, newTag, newName);
        world.After(0, () =>
        {
            foreach (var c in area.Objects.OfType<Creature>().ToList())
                world.RunEvent(c, "ScriptSpawn", new EventContext());
        });
        return area;
    }

    static void CopyLocals(LocalVariables from, LocalVariables to)
    {
        foreach (var kv in from.Ints) to.Ints[kv.Key] = kv.Value;
        foreach (var kv in from.Floats) to.Floats[kv.Key] = kv.Value;
        foreach (var kv in from.Strings) to.Strings[kv.Key] = kv.Value;
        foreach (var kv in from.Objects) to.Objects[kv.Key] = kv.Value;
        foreach (var kv in from.Locations) to.Locations[kv.Key] = kv.Value;
        foreach (var kv in from.Jsons) to.Jsons[kv.Key] = kv.Value;
    }

    /// <summary>DestroyArea return codes: 1 destroyed, 0 not an area, -1 module entry area, -2 players inside.</summary>
    /// <summary>DestroyArea's result without destroying anything: 1 when it may go, otherwise the error code.</summary>
    public static int CanDestroy(World world, GameObject? o)
    {
        if (o is not Area area || area.IsDestroyed) return 0;
        if (area.SourceResRef.Length == 0 && area.ResRef.Equals(world.Module.EntryArea, StringComparison.OrdinalIgnoreCase)) return -1;
        if (area.Objects.Any(x => x is Creature { IsPC: true })) return -2;
        return 1;
    }

    public static int Destroy(World world, GameObject? o)
    {
        int result = CanDestroy(world, o);
        if (result != 1 || o is not Area area) return result;
        // The whole walkmesh goes: its placeables need not take their footprints out one by one.
        area.Walkmesh.Clear();
        foreach (var obj in area.Objects.ToList()) world.Destroy(obj);
        world.Areas = world.Areas.Where(a => a != area).ToList();
        world.Destroy(area);
        return 1;
    }
}

/// <summary>Builds an area's walkmesh from its tiles, placeable PWKs and door DWKs (SetTile, CopyArea).</summary>
public static class WalkmeshBuilder
{
    public static void Rebuild(World world, Area area)
    {
        var rm = world.Resources;
        var surfaces = rm.TwoDA("surfacemat");
        var wm = area.Walkmesh;
        wm.Clear();
        var set = rm.Tileset(area.Tileset);
        for (int i = 0; i < area.Tiles.Length; i++)
        {
            var model = world.Models.Get(set?.ModelOf(area.Tiles[i].Id) ?? "");
            if (model != null) Add(wm, surfaces, model, AreaLoader.TileTransform(area, i, area.Tiles[i]), onlyWalkmeshNodes: true, owner: 0);
        }
        var placeables = rm.TwoDA("placeables");
        foreach (var o in area.Objects)
        {
            switch (o)
            {
                case Placeable p when Blocks(p) && ForkWall.AddFootprint(wm, p):
                    break;
                case Placeable p when Blocks(p) && world.Models.GetWalkmesh(placeables.Get(p.Appearance, "ModelName"), ResType.Pwk) is { } pwk:
                    wm.SetPlaceableOwner((int)p.Id);
                    Add(wm, surfaces, pwk, Placement(p.Position, p.Facing), onlyWalkmeshNodes: false, owner: (int)p.Id);
                    break;
                case Door d when world.Models.GetWalkmesh(DoorModel(world, d), ResType.Dwk) is { } dwk:
                    AreaLoader.AddDoorWalkmesh(wm, d, dwk, Placement(d.Position, d.Facing),
                        (w, m, xf, only, owner, filter) => Add(w, surfaces, m, xf, only, owner, filter));
                    break;
            }
        }
        DoorService.SyncWalkmesh(area);
        if (area.Locals.Strings.ContainsKey(Rules.ForkWater.PatchLocal)) Rules.ForkWater.Apply(area);   // request 421
    }

    /// <summary>
    /// A placeable with this local int set leaves the ground under it alone (a fork addition, request 190): a preview
    /// copy that nobody should bump into. OW_PlaceableBlocks sets it and refreshes the footprint.
    /// </summary>
    public const string NoWalkmesh = "OW_NO_WALKMESH";

    public static bool Blocks(Placeable p) => p.Locals.Ints.GetValueOrDefault(NoWalkmesh) == 0;

    /// <summary>
    /// One placeable was made, taken away, moved, turned or given another appearance while the game runs (a fork
    /// addition, request 190): its footprint leaves <paramref name="was"/> and the area it is in, and goes back where it
    /// stands now. The rest of the area's walkmesh is not built again.
    /// </summary>
    public static void Refresh(World world, GameObject? o, Area? was = null)
    {
        if (o is Door d)
        {
            // A door's closed slab and open leaves follow it: out of every area it left, into the one it stands in.
            foreach (var area in new[] { was, d.Area }.OfType<Area>().Distinct())
            {
                if (area.IsDestroyed) continue;
                if (area == d.Area && !d.IsDestroyed && !d.Destroying) RefreshDoor(world, d);
                else DoorService.ForgetWalkmesh(area, d);
            }
            return;
        }
        if (o is not Placeable p) return;
        foreach (var area in new[] { was, p.Area }.OfType<Area>().Distinct())
        {
            if (area.IsDestroyed) continue;
            var wm = area.Walkmesh;
            bool changed = wm.RemoveOwner((int)p.Id);
            if (area == p.Area && !p.IsDestroyed && !p.Destroying && Blocks(p) && ForkWall.AddFootprint(wm, p))
                changed = true;
            else if (area == p.Area && !p.IsDestroyed && !p.Destroying && Blocks(p)
                && world.Models.GetWalkmesh(world.Resources.TwoDA("placeables").Get(p.Appearance, "ModelName"), ResType.Pwk) is { } pwk)
            {
                wm.SetPlaceableOwner((int)p.Id);
                Add(wm, world.Resources.TwoDA("surfacemat"), pwk, Placement(p.Position, p.Facing), onlyWalkmeshNodes: false, owner: (int)p.Id);
                changed = true;
            }
            if (changed) area.ResetPathfinders();
        }
    }

    static string DoorModel(World world, Door d) => world.Loader?.DoorModel(d) ?? (d.Appearance > 0
        ? world.Resources.TwoDA("doortypes").Get(d.Appearance, "Model")
        : world.Resources.TwoDA("genericdoors").Get(d.GenericType, "ModelName"));

    /// <summary>
    /// One door was placed, moved or turned while the game runs: its closed slab and open leaves leave their old
    /// place in the area's walkmesh and go back where it stands now, with the enabled states the door has.
    /// </summary>
    public static void RefreshDoor(World world, Door d)
    {
        if (d.Area is not Area area || area.IsDestroyed || d.WalkmeshOwner == 0) return;
        var wm = area.Walkmesh;
        bool changed = wm.RemoveOwner(d.WalkmeshOwner);
        changed |= wm.RemoveOwner(d.LeafOwner(1));
        changed |= wm.RemoveOwner(d.LeafOwner(2));
        if (world.Models.GetWalkmesh(DoorModel(world, d), ResType.Dwk) is { } dwk)
        {
            AreaLoader.AddDoorWalkmesh(wm, d, dwk, Placement(d.Position, d.Facing),
                (w, m, xf, only, owner, filter) => Add(w, world.Resources.TwoDA("surfacemat"), m, xf, only, owner, filter));
            changed = true;
        }
        DoorService.SyncWalkmesh(wm, d);
        if (changed) area.ResetPathfinders();
    }

    static Matrix4x4 Placement(Vector3 position, float bearing) => Matrix4x4.CreateRotationZ(bearing) * Matrix4x4.CreateTranslation(position);

    static void Add(Walkmesh wm, TwoDA surfaces, ModelData model, Matrix4x4 xf, bool onlyWalkmeshNodes, int owner, Func<ModelPart, bool>? filter = null)
    {
        var globals = model.RestGlobals();
        for (int i = 0; i < model.Parts.Count; i++)
        {
            var part = model.Parts[i];
            var mesh = part.Mesh;
            if (mesh == null || (onlyWalkmeshNodes && !mesh.IsWalkmesh)) continue;
            if (filter != null && !filter(part)) continue;
            var m = globals[i] * xf;
            for (int f = 0; f + 2 < mesh.Indices.Length; f += 3)
            {
                int surface = f / 3 < mesh.FaceSurfaces.Length ? mesh.FaceSurfaces[f / 3] : 0;
                wm.Add(Vector3.Transform(mesh.Vertices[mesh.Indices[f]], m), Vector3.Transform(mesh.Vertices[mesh.Indices[f + 1]], m),
                    Vector3.Transform(mesh.Vertices[mesh.Indices[f + 2]], m), surface, surfaces.Get(surface, "Walk") == "1", owner);
            }
        }
    }
}

/// <summary>
/// Copies a game object with its run-time state (CopyArea): a member-wise copy whose
/// collections and state objects are duplicated, carried items copied as new objects,
/// and the action queue left empty. Templates (GFF structs) are shared, read-only.
/// </summary>
public static class ObjectCloner
{
    static readonly MethodInfo MemberwiseCloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    public static GameObject Clone(World world, GameObject source)
    {
        var copy = (GameObject)MemberwiseCloneMethod.Invoke(source, null)!;
        copy.Id = 0;
        copy.IsDestroyed = false;
        copy.Area = null;
        DeepCopyFields(world, copy, copy.GetType());
        copy.Actions.Clear();
        copy.NextHeartbeat = -1;
        switch (copy)
        {
            case Creature c: c.Player = null; c.SittingOn = GameObject.InvalidId; break;
            case Trigger t: t.Inside.Clear(); break;
            case Encounter e: e.State.Inside.Clear(); e.State.Spawned.Clear(); break;
            case Placeable p: p.Sitter = GameObject.InvalidId; break;
        }
        world.Register(copy);
        // Items now belong to the copy.
        switch (copy)
        {
            case Creature cr: foreach (var i in cr.Equipment.Values) i.Possessor = cr.Id; break;
        }
        return copy;
    }

    static readonly Dictionary<Type, FieldInfo[]> _fields = new();

    static FieldInfo[] Fields(Type t)
    {
        if (_fields.TryGetValue(t, out var f)) return f;
        var list = new List<FieldInfo>();
        for (var type = t; type != null && type != typeof(object); type = type.BaseType)
            list.AddRange(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        return _fields[t] = list.ToArray();
    }

    static void DeepCopyFields(World world, object target, Type type)
    {
        foreach (var f in Fields(type))
        {
            var v = f.GetValue(target);
            if (v == null) continue;
            var copied = CopyValue(world, v);
            if (!ReferenceEquals(copied, v)) f.SetValue(target, copied);
        }
    }

    static object? CopyValue(World world, object v)
    {
        switch (v)
        {
            case string or GffStruct or Delegate or ScriptSituation: return v;
            case List<GameAction>: return new List<GameAction>(); // the copy starts with an empty action queue
            case GameObject go: return go; // references to other objects stay as they are
            case LocString l: return l.Clone();
            case Effect e: return e.Clone();
            case ItemProperty ip: return ip.Clone();
            case Array a:
            {
                var copy = (Array)a.Clone();
                if (a.GetType().GetElementType() is { IsValueType: false } && a.GetType().GetElementType() != typeof(string))
                    for (int i = 0; i < copy.Length; i++)
                        if (copy.GetValue(i) is { } x) copy.SetValue(CopyValue(world, x), i);
                return copy;
            }
        }
        var t = v.GetType();
        if (t.IsValueType) return v;
        if (v is IList list && t.IsGenericType)
        {
            var copy = (IList)Activator.CreateInstance(t)!;
            foreach (var x in list) copy.Add(x is Item item ? Clone(world, item) : x == null ? null : CopyValue(world, x));
            return copy;
        }
        if (v is IDictionary dict && t.IsGenericType)
        {
            IDictionary copy;
            // Keep the comparer (e.g. case-insensitive script names).
            var comparerProp = t.GetProperty("Comparer");
            var comparer = comparerProp?.GetValue(v);
            copy = (IDictionary)(comparer != null && t.GetConstructor(new[] { comparerProp!.PropertyType }) is { } ctor
                ? ctor.Invoke(new[] { comparer }) : Activator.CreateInstance(t)!);
            foreach (DictionaryEntry kv in dict) copy[kv.Key] = kv.Value is Item item ? Clone(world, item) : kv.Value == null ? null : CopyValue(world, kv.Value);
            return copy;
        }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>))
            return Activator.CreateInstance(t, v);
        // Plain state objects defined by the engine (LocalVariables, TrapData, ...): copy member-wise, recursively.
        if (t.Assembly == typeof(World).Assembly && !typeof(GameObject).IsAssignableFrom(t) && t.IsClass
            && t != typeof(PlayerSession) && t != typeof(World))
        {
            var copy = MemberwiseCloneMethod.Invoke(v, null)!;
            DeepCopyFields(world, copy, t);
            return copy;
        }
        return v;
    }
}
