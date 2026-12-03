using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;

namespace OpenWinter.Editor.Commands;

/// <summary>What a change of an area's size comes to; <see cref="Command"/> is null when <see cref="Error"/> says why not.</summary>
public sealed record AreaResize(IEditCommand? Command, string? Error, int Width, int Height, int NewTiles, int ChangedTiles, int Outside);

/// <summary>What a new area comes to; <see cref="Command"/> is null when <see cref="Error"/> says why not.</summary>
public sealed record AreaCreate(IEditCommand? Command, string? Error, string ResRef);

/// <summary>
/// Whole areas: a new one added to the module, and an area made larger or smaller at any of
/// its four sides. Field names and types are those of the published ARE, GIT, GIC and IFO
/// layouts. Errors are English sentences for the screen to translate.
/// </summary>
public static class AreaEdit
{
    public const ushort Are = 2012, Git = 2023, Gic = 2046, Ifo = 2014;
    /// <summary>An area is at most this many tiles along a side.</summary>
    public const int MaxSide = 32;
    /// <summary>A tile is this many metres along a side.</summary>
    public const float TileSize = 10f;

    static readonly string[] ObjectLists = ["Creature List", "Door List", "Encounter List", "List", "Placeable List", "SoundList", "StoreList", "TriggerList", "WaypointList"];

    /// <summary>The fields a new area takes from another area of the module: how it is lit and what kind of place it is.</summary>
    static readonly string[] Borrowed =
    [
        "Flags", "DayNightCycle", "IsNight", "LightingScheme", "SkyBox", "ShadowOpacity", "WindPower", "FogClipDist",
        "SunAmbientColor", "SunDiffuseColor", "SunFogAmount", "SunFogColor", "SunShadows",
        "MoonAmbientColor", "MoonDiffuseColor", "MoonFogAmount", "MoonFogColor", "MoonShadows",
    ];

    // ---- ground for cells that have none ----

    /// <summary>
    /// Gives every cell whose tile number is negative a tile that joins what is around it.
    /// Corners no tile touches take the terrain and level of the nearest corner that is known,
    /// or <paramref name="terrain"/> at level 0 where nothing is. The cells that had tiles
    /// keep them where the tileset allows; null when no tiles of the tileset join at all.
    /// </summary>
    public static TileCell[]? Ground(Tileset set, TileSolver solver, int width, int height, TileCell[] cells, string terrain)
    {
        return Try(true) ?? Try(false);

        TileCell[]? Try(bool keepOld)
        {
            var stroke = new TileStroke(new TileMap(set, width, height, (TileCell[])cells.Clone()), solver);
            var map = stroke.Map;
            int cw = width + 1, ch = height + 1;
            var queue = new Queue<int>();
            for (int i = 0; i < map.Terrain.Length; i++)
            {
                if (map.Terrain[i] == null) continue;
                queue.Enqueue(i);
                if (keepOld) stroke.HoldCorner(i % cw, i / cw);
            }
            if (queue.Count == 0)
            {
                Array.Fill(map.Terrain, terrain);
            }
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                int cx = at % cw, cy = at / cw;
                foreach (var (nx, ny) in new[] { (cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                    int to = nx + ny * cw;
                    if (map.Terrain[to] != null) continue;
                    map.Terrain[to] = map.Terrain[at];
                    map.Level[to] = map.Level[at];
                    queue.Enqueue(to);
                }
            }
            // An edge no tile has said anything about has nothing crossing it.
            for (int i = 0; i < map.Across.Length; i++) map.Across[i] ??= "";
            for (int i = 0; i < map.Up.Length; i++) map.Up[i] ??= "";
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].Id < 0) stroke.Demand(i % width, i / width);
            if (!stroke.Solve()) return null;
            for (int i = 0; i < cells.Length; i++)
                if (map.Cells[i].Id < 0 || (map.Cells[i] != cells[i] && !map.Fits(i % width, i / width))) return null;
            return map.Cells;
        }
    }

    /// <summary>A whole area of one terrain: the tileset's default, or the first of its terrains that tiles can be found for.</summary>
    public static TileCell[]? Blank(Tileset set, TileSolver solver, int width, int height)
    {
        var empty = Enumerable.Repeat(new TileCell(-1, 0, 0), width * height).ToArray();
        foreach (string terrain in new[] { set.Default, set.Floor }.Concat(set.Terrains).Where(t => t.Length > 0).Distinct())
            if (Ground(set, solver, width, height, empty, terrain) is { } cells) return cells;
        return null;
    }

    // ---- size ----

    static GffStruct TileEntry(GffStruct? like, TileCell cell)
    {
        var s = like?.Clone() ?? new GffStruct { Id = 1 };
        void Number(string field, uint type, int value, bool always)
        {
            if (always || s.Find(field) == null) s.Set(field, s.Find(field)?.Type ?? type, (uint)value);
        }
        Number("Tile_ID", GffType.Int, cell.Id, true);
        Number("Tile_Orientation", GffType.Int, cell.Orientation, true);
        Number("Tile_Height", GffType.Int, cell.Height, true);
        Number("Tile_MainLight1", GffType.Byte, 0, false);
        Number("Tile_MainLight2", GffType.Byte, 0, false);
        Number("Tile_SrcLight1", GffType.Byte, 0, false);
        Number("Tile_SrcLight2", GffType.Byte, 0, false);
        Number("Tile_AnimLoop1", GffType.Byte, 1, false);
        Number("Tile_AnimLoop2", GffType.Byte, 1, false);
        Number("Tile_AnimLoop3", GffType.Byte, 1, false);
        return s;
    }

    /// <summary>
    /// Adds tiles to the sides of an area (a negative number takes them away). The ground that
    /// was there stays where it is in the world of the module's objects: with tiles added at
    /// the west or south side every object of the area moves by as much, so that it stands on
    /// the same ground as before. Objects left outside a smaller area are kept and counted.
    /// </summary>
    public static AreaResize Resize(GffDocument are, GffDocument? git, Tileset set, TileSolver solver, int west, int east, int south, int north, string label = "Resize area")
    {
        if (TileMap.Read(are, set) is not { } old) return new(null, "This area's tile list could not be read.", 0, 0, 0, 0, 0);
        int width = old.Width + west + east, height = old.Height + south + north;
        AreaResize No(string error) => new(null, error, width, height, 0, 0, 0);
        if (west == 0 && east == 0 && south == 0 && north == 0) return No("The size is the same as before: nothing changed.");
        if (width < 1 || height < 1) return No("An area is at least one tile wide and one tile deep.");
        if (width > MaxSide || height > MaxSide) return No("An area is at most 32 tiles along a side.");

        var cells = new TileCell[width * height];
        var from = new int[cells.Length]; // the old cell each new one was, or -1
        int added = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int ox = x - west, oy = y - south, i = x + y * width;
                from[i] = old.Inside(ox, oy) ? ox + oy * old.Width : -1;
                cells[i] = from[i] >= 0 ? old.Cells[from[i]] : new TileCell(-1, 0, 0);
                if (from[i] < 0) added++;
            }
        var solved = cells;
        if (added > 0)
        {
            string terrain = set.Default.Length > 0 ? set.Default : set.Terrains.FirstOrDefault() ?? "";
            if (Ground(set, solver, width, height, cells, terrain) is not { } ground)
                return No("This tileset has no tiles that join the new ground to the ground at that side.");
            solved = ground;
        }

        var oldList = are.Root.GetList("Tile_List");
        var list = new List<GffStruct>(cells.Length);
        int changed = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            if (from[i] >= 0 && solved[i] == cells[i]) { list.Add(oldList[from[i]]); continue; }
            if (from[i] >= 0) changed++;
            // A new cell is lit as the nearest cell that was there.
            int ox = Math.Clamp(i % width - west, 0, old.Width - 1), oy = Math.Clamp(i / width - south, 0, old.Height - 1);
            list.Add(TileEntry(oldList[ox + oy * old.Width], solved[i]));
        }

        var parts = new List<IEditCommand>
        {
            new SetFieldCommand(are.Root, "Width", are.Root.Find("Width")?.Type ?? GffType.Int, (uint)width, label),
            new SetFieldCommand(are.Root, "Height", are.Root.Find("Height")?.Type ?? GffType.Int, (uint)height, label),
            new SetFieldCommand(are.Root, "Tile_List", GffType.List, list, label),
        };
        int outside = 0;
        if (git != null)
        {
            float dx = west * TileSize, dy = south * TileSize;
            foreach (var o in AreaObjects.Read(git))
            {
                float x = o.X + dx, y = o.Y + dy;
                if (x < 0 || y < 0 || x > width * TileSize || y > height * TileSize) outside++;
                if (dx != 0 || dy != 0) parts.Add(ObjectEdit.Move(o, x, y, o.Z, label));
            }
        }
        return new(new CompositeCommand(label, parts), null, width, height, added, changed, outside);
    }

    // ---- a new area ----

    /// <summary>A resource name made of what was typed: lower case letters, digits and the underscore, sixteen at most.</summary>
    public static string CleanName(string typed)
    {
        string clean = new(typed.Trim().ToLowerInvariant().Select(c => c == ' ' || c == '-' ? '_' : c)
            .Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_').ToArray());
        return clean.Length > ResourceEdit.NameSize ? clean[..ResourceEdit.NameSize] : clean;
    }

    static bool Taken(ErfArchive archive, string name) =>
        archive.Find(name, Are) != null || archive.Find(name, Git) != null || archive.Find(name, Gic) != null;

    /// <summary>The wanted name when no area file has it, or it with the first free three-digit number.</summary>
    public static string FreeAreaName(ErfArchive archive, string wanted)
    {
        string stem = CleanName(wanted);
        if (stem.Length == 0) stem = "area";
        if (!Taken(archive, stem)) return stem;
        if (stem.Length > ResourceEdit.NameSize - 3) stem = stem[..(ResourceEdit.NameSize - 3)];
        for (int n = 1; ; n++)
            if (!Taken(archive, $"{stem}{n:000}")) return $"{stem}{n:000}";
    }

    static uint Number(GffStruct s, string field) => s.GetUInt(field);

    /// <summary>
    /// A new area of one terrain, added to the module as its three files and to the module's
    /// list of areas. Its light and its kind of place (indoors, above ground, natural) are those
    /// of another area of the module with the same tileset where there is one, of an area of
    /// the same kind otherwise; with neither, plain daylight outdoors and an even grey indoors.
    /// </summary>
    public static AreaCreate Create(ModuleFile module, Tileset set, TileSolver solver, string tileset, string name, string resRef, int width, int height, string label = "New area")
    {
        AreaCreate No(string error) => new(null, error, "");
        if (width < 1 || height < 1) return No("An area is at least one tile wide and one tile deep.");
        if (width > MaxSide || height > MaxSide) return No("An area is at most 32 tiles along a side.");
        if (module.Archive.Find("module", Ifo) is not { } ifoItem) return No("This module has no module.ifo: an area cannot be added to it.");
        GffDocument ifo;
        try { ifo = module.Gff(ifoItem); }
        catch (GffFormatException) { return No("This module's module.ifo could not be read: an area cannot be added to it."); }
        if (Blank(set, solver, width, height) is not { } cells) return No("This tileset has no tiles for a plain ground: an area cannot be made of it.");

        string file = FreeAreaName(module.Archive, resRef.Length > 0 ? resRef : name);
        if (name.Trim().Length == 0) name = file;
        if (!TextCodec.CanEncode(name, module.TextEncoding)) return No("The name has characters this module's text encoding cannot hold.");

        // Another area to be lit like: the same tileset first, then the same kind of place.
        GffStruct? like = null, likeTile = null;
        uint language = 0;
        bool languageKnown = false;
        foreach (var item in module.Archive.Items.Where(i => i.Type == Are))
        {
            GffStruct root;
            try { root = module.Gff(item).Root; }
            catch (GffFormatException) { continue; }
            if (!languageKnown && root.Find("Name")?.Value is GffLocString { Texts.Count: > 0 } named) { language = named.Texts[0].Id; languageKnown = true; }
            bool same = string.Equals(Encoding.Latin1.GetString(root.GetRaw("Tileset") ?? []), tileset, StringComparison.OrdinalIgnoreCase);
            bool kind = ((Number(root, "Flags") & 1) != 0) == set.Interior;
            if (!same && (like != null || !kind)) continue;
            like = root;
            likeTile = same ? root.GetList("Tile_List").FirstOrDefault() : null;
            if (same) break;
        }

        var are = new GffDocument { FileType = "ARE " };
        var r = are.Root;
        void Set(string field, uint type, uint value) => r.Set(field, type, value);
        uint Grey(int v) => (uint)(v | v << 8 | v << 16);
        Set("ID", GffType.Int, 0xFFFFFFFF);
        Set("Creator_ID", GffType.Int, 0xFFFFFFFF);
        Set("Version", GffType.Dword, 1);
        r.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(file));
        r.Set("Name", GffType.LocString, new GffLocString { Texts = [new GffLocText { Id = language, Raw = TextCodec.Encode(name.Trim(), module.TextEncoding) }] });
        r.Set("ResRef", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        r.Set("Comments", GffType.String, Array.Empty<byte>());
        r.Set("Expansion_List", GffType.List, new List<GffStruct>());
        Set("Flags", GffType.Dword, set.Interior ? 1u : 4u);
        Set("ModSpotCheck", GffType.Int, 0);
        Set("ModListenCheck", GffType.Int, 0);
        Set("MoonAmbientColor", GffType.Dword, set.Interior ? Grey(96) : 0x00604040);
        Set("MoonDiffuseColor", GffType.Dword, set.Interior ? 0u : 0x00A08080u);
        Set("MoonFogAmount", GffType.Byte, 0);
        Set("MoonFogColor", GffType.Dword, 0);
        Set("MoonShadows", GffType.Byte, 0);
        Set("SunAmbientColor", GffType.Dword, set.Interior ? Grey(96) : Grey(128));
        Set("SunDiffuseColor", GffType.Dword, set.Interior ? 0 : Grey(255));
        Set("SunFogAmount", GffType.Byte, 0);
        Set("SunFogColor", GffType.Dword, 0);
        Set("SunShadows", GffType.Byte, set.Interior ? 0u : 1u);
        Set("IsNight", GffType.Byte, 0);
        Set("LightingScheme", GffType.Byte, 0);
        Set("ShadowOpacity", GffType.Byte, 60);
        Set("DayNightCycle", GffType.Byte, set.Interior ? 0u : 1u);
        Set("ChanceRain", GffType.Int, 0);
        Set("ChanceSnow", GffType.Int, 0);
        Set("ChanceLightning", GffType.Int, 0);
        Set("WindPower", GffType.Int, 0);
        Set("LoadScreenID", GffType.Word, 0);
        Set("PlayerVsPlayer", GffType.Byte, 3);
        Set("NoRest", GffType.Byte, 0);
        Set("SkyBox", GffType.Byte, 0);
        foreach (string script in new[] { "OnEnter", "OnExit", "OnHeartbeat", "OnUserDefined" }) r.Set(script, GffType.ResRef, Array.Empty<byte>());
        Set("Width", GffType.Int, (uint)width);
        Set("Height", GffType.Int, (uint)height);
        r.Set("Tileset", GffType.ResRef, Encoding.ASCII.GetBytes(tileset.ToLowerInvariant()));
        if (like != null)
            foreach (string field in Borrowed)
                if (like.Find(field) is { Value: uint v } f) r.Set(field, f.Type, v);
        r.Set("Tile_List", GffType.List, cells.Select(c => TileEntry(likeTile, c)).ToList());

        var git = new GffDocument { FileType = "GIT " };
        var sound = new GffStruct { Id = 100 };
        foreach (string field in new[] { "AmbientSndDay", "AmbientSndDayVol", "AmbientSndNight", "AmbientSndNitVol", "EnvAudio", "MusicBattle", "MusicDay", "MusicDelay", "MusicNight" })
            sound.Set(field, GffType.Int, 0u);
        git.Root.Set("AreaProperties", GffType.Struct, sound);
        var gic = new GffDocument { FileType = "GIC " };
        foreach (string list in ObjectLists)
        {
            git.Root.Set(list, GffType.List, new List<GffStruct>());
            gic.Root.Set(list, GffType.List, new List<GffStruct>());
        }

        var entry = new GffStruct { Id = 6 };
        entry.Set("Area_Name", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        string full = label + "\t" + name.Trim();
        var parts = new List<IEditCommand>
        {
            new AddResourceCommand(module, file, Are, are.Serialize(), full),
            new AddResourceCommand(module, file, Git, git.Serialize(), full),
            new AddResourceCommand(module, file, Gic, gic.Serialize(), full),
            new InsertStructCommand(ifo.Root, "Mod_Area_list", ifo.Root.GetList("Mod_Area_list").Count, entry, full),
        };
        if ((ifo.Root.GetRaw("Mod_Entry_Area") ?? []).Length == 0)
        {
            // A module with no start yet (a new one) starts in its first area, at the middle.
            parts.Add(new SetFieldCommand(ifo.Root, "Mod_Entry_Area", GffType.ResRef, Encoding.ASCII.GetBytes(file), full));
            parts.Add(new SetFieldCommand(ifo.Root, "Mod_Entry_X", GffType.Float, BitConverter.SingleToUInt32Bits(width * TileSize / 2f), full));
            parts.Add(new SetFieldCommand(ifo.Root, "Mod_Entry_Y", GffType.Float, BitConverter.SingleToUInt32Bits(height * TileSize / 2f), full));
        }
        return new(new CompositeCommand(full, parts), null, file);
    }

    // ---- an area taken out, an area copied ----

    static GffStruct? ListEntry(GffStruct ifo, string resRef) =>
        ifo.GetList("Mod_Area_list").FirstOrDefault(a => string.Equals(Encoding.Latin1.GetString(a.GetRaw("Area_Name") ?? []), resRef, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Takes an area out of the module: its three files and its entry in the module's list of
    /// areas, as one change. Refused for the area the module starts in and for the only area.
    /// What points at the area from elsewhere (transitions, scripts) is left as it is.
    /// </summary>
    public static AreaCreate Delete(ModuleFile module, string resRef, string label = "Delete area")
    {
        AreaCreate No(string error) => new(null, error, resRef);
        if (module.Archive.Find("module", Ifo) is not { } ifoItem) return No("This module has no module.ifo: an area cannot be taken out of it.");
        GffDocument ifo;
        try { ifo = module.Gff(ifoItem); }
        catch (GffFormatException) { return No("This module's module.ifo could not be read: an area cannot be taken out of it."); }
        if (!Taken(module.Archive, resRef)) return No("The module has no such area.");
        if (string.Equals(Encoding.Latin1.GetString(ifo.Root.GetRaw("Mod_Entry_Area") ?? []), resRef, StringComparison.OrdinalIgnoreCase))
            return No("The module starts in this area: it cannot be deleted. Give module.ifo another Mod_Entry_Area first.");
        if (module.Archive.Items.Count(i => i.Type == Are) <= 1 && module.Archive.Find(resRef, Are) != null)
            return No("This is the module's only area: it cannot be deleted.");

        var parts = new List<IEditCommand>();
        if (ListEntry(ifo.Root, resRef) is { } entry) parts.Add(new RemoveStructCommand(ifo.Root, "Mod_Area_list", entry, label));
        foreach (ushort type in new[] { Are, Git, Gic })
            if (module.Archive.Find(resRef, type) != null) parts.Add(new RemoveResourceCommand(module, resRef, type, label));
        return new(new CompositeCommand(label, parts), null, resRef);
    }

    /// <summary>
    /// A second area like <paramref name="resRef"/> as it is now, unsaved changes and all:
    /// its tiles, its light and every object in it, under a new file name, a new name and a
    /// tag that is the file name. Added as <see cref="Create"/> adds one.
    /// </summary>
    public static AreaCreate Copy(ModuleFile module, string resRef, string name, string newResRef, string label = "Copy area")
    {
        AreaCreate No(string error) => new(null, error, "");
        if (module.Archive.Find("module", Ifo) is not { } ifoItem) return No("This module has no module.ifo: an area cannot be added to it.");
        if (module.Archive.Find(resRef, Are) is not { } areItem) return No("The module has no such area.");
        GffDocument ifo, are;
        var others = new List<(ushort Type, byte[] Data)>();
        try
        {
            ifo = module.Gff(ifoItem);
            are = GffDocument.Load(module.Gff(areItem).Serialize());
            foreach (ushort type in new[] { Git, Gic })
                if (module.Archive.Find(resRef, type) is { } item) others.Add((type, module.Gff(item).Serialize()));
        }
        catch (GffFormatException) { return No("This area's files could not be read: it cannot be copied."); }

        string file = FreeAreaName(module.Archive, newResRef.Trim().Length > 0 ? newResRef : resRef);
        name = name.Trim();
        if (name.Length == 0) name = file;
        if (!TextCodec.CanEncode(name, module.TextEncoding)) return No("The name has characters this module's text encoding cannot hold.");

        var r = are.Root;
        uint language = r.Find("Name")?.Value is GffLocString { Texts.Count: > 0 } named ? named.Texts[0].Id : 0;
        r.Set("Name", GffType.LocString, new GffLocString { Texts = [new GffLocText { Id = language, Raw = TextCodec.Encode(name, module.TextEncoding) }] });
        r.Set("ResRef", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        r.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(file));

        var entry = new GffStruct { Id = 6 };
        entry.Set("Area_Name", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        string full = label + "\t" + name;
        var parts = new List<IEditCommand> { new AddResourceCommand(module, file, Are, are.Serialize(), full) };
        foreach (var (type, data) in others) parts.Add(new AddResourceCommand(module, file, type, data, full));
        parts.Add(new InsertStructCommand(ifo.Root, "Mod_Area_list", ifo.Root.GetList("Mod_Area_list").Count, entry, full));
        return new(new CompositeCommand(full, parts), null, file);
    }
}
