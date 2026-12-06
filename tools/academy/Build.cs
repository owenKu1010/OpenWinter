using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Scripting.Compiler;

sealed record ModuleSpec(string Name, string Description, List<string> Haks, string Tlk, string Entry, Dictionary<string, string> Events, Dictionary<string, int> Ints);
sealed record PointSpec(string Tag, float[] At, float Facing, string Ground = "walk", Dictionary<string, int>? Ints = null, Dictionary<string, string>? Strings = null);
sealed record PlaceableSpec(string Tag, string Template, float[] At, float Facing, string Name, string Description = "", int Appearance = -1,
    string OnUsed = "", string Conversation = "", Dictionary<string, string>? Strings = null, Dictionary<string, int>? Ints = null, int Model = -1);
/// <summary>A creature put down just as its blueprint (from a hak) makes it: its tag, scripts, conversation and locals kept.</summary>
sealed record PersonSpec(string Template, float[] At, float Facing = 270);
/// <summary>A rectangle on the ground, by its middle; ints tell its script what it stands for.</summary>
sealed record TriggerSpec(string Tag, float[] At, float[] Size, string OnEnter, Dictionary<string, int>? Ints = null);
sealed record JournalEntrySpec(int Id, string Text, bool End = false);
sealed record JournalSpec(string Tag, string Name, List<JournalEntrySpec> Entries);
sealed record StoreSpec(string Tag, string Template, float[] At, float Facing, string Name, Dictionary<string, string>? Strings = null);
/// <summary>
/// A creature made from an original blueprint. A target (TG_) stands where it is put, carries nothing, has no scripts but
/// its spawn and death, and comes back; a foe (FO_) only becomes a blueprint, for the desks to create.
/// </summary>
sealed record CreatureSpec(string Tag, string Template, string Name, int Hp, int Level, float[]? At = null, float Facing = 270, int NaturalAc = 0,
    bool Friend = false, Dictionary<string, int>? Ints = null, Dictionary<string, string>? Equip = null, int Strength = 10);
/// <summary>A place to run one item of the field test list from: where to stand, at what, and what to see.</summary>
sealed record TestSpec(string Id, string Area, float[] At, float Facing, List<string> Targets, int Level, string Rules, string Do, string Expect, string Button = "");
sealed record AreaSpec(string Resref, string Tag, string Name, string Tileset, Dictionary<string, string> Terrain, List<string> Map,
    List<PointSpec>? Waypoints = null, List<PlaceableSpec>? Placeables = null, Dictionary<string, int>? Ints = null, float Ground = 0, List<StoreSpec>? Stores = null, List<CreatureSpec>? Creatures = null,
    List<TriggerSpec>? Triggers = null, List<PersonSpec>? People = null, string OnEnter = "", bool Night = false, int Pvp = 1, int Flags = 0, Dictionary<string, string>? Strings = null);
sealed record NodeSpec(string Text, string Script = "", string Active = "", List<int>? Replies = null, List<int>? Entries = null);
sealed record DialogSpec(List<int> Starts, List<NodeSpec> Entries, List<NodeSpec> Replies);
sealed record AcademySpec(ModuleSpec Module, List<AreaSpec> Areas, Dictionary<string, DialogSpec> Dialogs, List<TestSpec> Tests, List<JournalSpec>? Journal = null);

static class Build
{
    static readonly string[] GitLists = ["Creature List", "Door List", "Encounter List", "List", "Placeable List", "SoundList", "StoreList", "TriggerList", "WaypointList"];

    public static int Run(GamePaths paths, string source, string output)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        var spec = JsonSerializer.Deserialize<AcademySpec>(File.ReadAllText(Path.Combine(source, "academy.json")), options)!;
        var rm = new ResMan(paths);
        rm.AddBaseGame(includeUserOverride: false);
        CheckText(spec, rm);

        var entries = new List<ErfEntry>();
        void Add(string name, string ext, byte[] data)
        {
            if (name.Length > 16 || name != name.ToLowerInvariant()) throw new InvalidDataException($"bad resource name {name}");
            entries.Add(new ErfEntry(name, ResType.FromExtension(ext), data));
        }
        AddScripts(Path.Combine(source, "scripts"), rm, Add);
        // Each test has its own place to stand, each target the place it comes back to.
        for (int i = 0; i < spec.Areas.Count; i++)
        {
            var a = spec.Areas[i];
            spec.Areas[i] = a with
            {
                Waypoints = (a.Waypoints ?? []).Concat(spec.Tests.Where(t => t.Area == a.Resref).Select(t => new PointSpec("WP_" + t.Id, t.At, t.Facing)))
                    .Concat((a.Creatures ?? []).Where(c => c.At != null).Select(c => new PointSpec("SP_" + c.Tag[3..], c.At!, c.Facing))).ToList(),
            };
        }
        var made = spec.Areas.SelectMany(a => a.Creatures ?? []).Select(c => c.Tag).ToHashSet();
        foreach (var t in spec.Tests)
        {
            if (spec.Areas.All(a => a.Resref != t.Area)) throw new InvalidDataException($"test {t.Id}: no area {t.Area}");
            foreach (var target in t.Targets.Where(x => !made.Contains(x))) throw new InvalidDataException($"test {t.Id}: no target {target}");
        }
        var tags = spec.Areas.SelectMany(a => (a.Waypoints ?? []).Select(w => w.Tag).Concat((a.Placeables ?? []).Select(p => p.Tag)).Concat((a.Stores ?? []).Select(st => st.Tag)).Concat((a.Creatures ?? []).Select(c => c.Tag)).Concat((a.Triggers ?? []).Select(t => t.Tag)));
        if (tags.GroupBy(t => t).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new InvalidDataException($"tag used twice: {twice.Key}");
        foreach (var area in spec.Areas)
        {
            var (are, git) = Area(area, area.People is { Count: > 0 } ? HakResources(paths, spec) : rm);
            Add(area.Resref, "are", Gff.Write(are, "ARE "));
            Add(area.Resref, "git", Gff.Write(git, "GIT "));
            var gic = new GffStruct();
            foreach (var list in GitLists) gic.SetList(list, []);
            Add(area.Resref, "gic", Gff.Write(gic, "GIC "));
            foreach (var c in area.Creatures ?? []) Add(Blueprint(c), "utc", Gff.Write(Creature(c, rm), "UTC "));
        }
        foreach (var (name, dialog) in spec.Dialogs) Add(name, "dlg", Gff.Write(Dialog(dialog), "DLG "));
        Add("module", "ifo", Gff.Write(Ifo(spec), "IFO "));
        Add("module", "jrl", Gff.Write(Journal(spec), "JRL "));
        Add("repute", "fac", Gff.Write(Factions(), "FAC "));

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllBytes(output, Erf.Write(entries, "MOD "));
        WritePoints(spec, Path.ChangeExtension(output, ".points.json"));
        Console.WriteLine($"{output}: {entries.Count} resources, {new FileInfo(output).Length / 1024} KB");
        return 0;
    }

    // ---- text: only characters the translated dialog.tlk has

    static void CheckText(AcademySpec spec, ResMan rm)
    {
        var known = new HashSet<char>();
        for (uint i = 0; i < 120_000; i++)
            foreach (char c in rm.Talk?.Get(i) ?? "") known.Add(c);
        var texts = new List<string> { spec.Module.Description };
        foreach (var a in spec.Areas)
        {
            texts.Add(a.Name);
            texts.AddRange((a.Stores ?? []).Select(st => st.Name));
            texts.AddRange((a.Creatures ?? []).Select(c => c.Name));
            foreach (var p in a.Placeables ?? [])
            {
                texts.Add(p.Name);
                texts.Add(p.Description);
                if (p.Strings != null) texts.AddRange(p.Strings.Values);
            }
        }
        foreach (var j in spec.Journal ?? []) texts.AddRange(j.Entries.Select(e => e.Text).Append(j.Name));
        foreach (var d in spec.Dialogs.Values) texts.AddRange(d.Entries.Concat(d.Replies).Select(n => n.Text));
        var missing = string.Concat(texts.SelectMany(t => t).Where(c => c > 127 && !known.Contains(c)).Distinct());
        if (missing.Length > 0) throw new InvalidDataException("not in dialog.tlk: " + missing);
        if (spec.Module.Name.Any(c => c > 127)) throw new InvalidDataException("the module name must be ASCII");
    }

    // ---- scripts

    static void AddScripts(string folder, ResMan rm, Action<string, string, byte[]> add)
    {
        var world = new World(rm);
        world.EnableScripts();
        var shared = Path.Combine(folder, "..", "..", "nwscript");
        string? Include(string name)
        {
            foreach (var dir in new[] { folder, shared })
                if (File.Exists(Path.Combine(dir, name + ".nss"))) return File.ReadAllText(Path.Combine(dir, name + ".nss"), Encoding.Latin1);
            return rm.Read(name, ResType.Nss) is { } raw ? Encoding.Latin1.GetString(raw) : null;
        }
        foreach (var path in Directory.GetFiles(folder, "*.nss").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var text = File.ReadAllText(path, Encoding.Latin1);
            if (text.Any(c => c > 127)) throw new InvalidDataException($"{name}.nss: scripts are ASCII only");
            add(name, "nss", Encoding.ASCII.GetBytes(text));
            if (name.EndsWith("_inc", StringComparison.Ordinal)) continue;
            add(name, "ncs", NssCompiler.Compile(text, name, world.Scripts!.Definitions, Include, out var error) ?? throw new InvalidDataException(error));
        }
    }

    // ---- areas

    /// <summary>
    /// Tiles by the terrain of their four corners: flat tiles without crossers, doors or a place in a group.
    /// The key is top left, top right, bottom right, bottom left; a quarter turn (counterclockwise) puts a tile's right side on top.
    /// </summary>
    internal static Dictionary<string, (int Tile, int Orientation)> TilesByCorners(ResMan rm, string tileset)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? current = null;
        var set = rm.Read(tileset, ResType.Set) ?? throw new FileNotFoundException(tileset + ".set");
        foreach (var raw in Encoding.Latin1.GetString(set).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('[')) sections[line.Trim('[', ']')] = current = new(StringComparer.OrdinalIgnoreCase);
            else if (current != null && line.IndexOf('=') is > 0 and var eq) current[line[..eq]] = line[(eq + 1)..];
        }
        var grouped = new HashSet<int>();
        foreach (var (name, values) in sections)
        {
            if (!name.StartsWith("GROUP", StringComparison.OrdinalIgnoreCase) || name.Equals("GROUPS", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var (k, v) in values)
                if (k.StartsWith("Tile", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out int id)) grouped.Add(id);
        }
        string[] corners = ["TopLeft", "TopRight", "BottomRight", "BottomLeft"];
        var found = new Dictionary<string, (int, int)>();
        for (int id = 0; sections.TryGetValue($"TILE{id}", out var t); id++)
        {
            if (grouped.Contains(id) || t.GetValueOrDefault("Doors", "0") != "0") continue;
            if (new[] { "Top", "Right", "Bottom", "Left" }.Any(k => t.GetValueOrDefault(k, "") != "")) continue;
            if (corners.Any(k => t.GetValueOrDefault(k + "Height", "0") != "0")) continue;
            var at = corners.Select(k => t.GetValueOrDefault(k, "").ToLowerInvariant()).ToArray();
            for (int o = 0; o < 4; o++) found.TryAdd(string.Join(",", Enumerable.Range(0, 4).Select(i => at[(i + o) % 4])), (id, o));
        }
        return found;
    }

    /// <summary>The map has one letter per tile corner, the northern row first: 9 by 9 letters are 8 by 8 tiles.</summary>
    static (GffStruct Are, GffStruct Git) Area(AreaSpec a, ResMan rm)
    {
        int width = a.Map[0].Length - 1, height = a.Map.Count - 1;
        if (a.Map.Any(r => r.Length != width + 1)) throw new InvalidDataException($"{a.Resref}: the map's rows differ in length");
        string Corner(int x, int y) => a.Terrain[a.Map[height - y][x].ToString()].ToLowerInvariant();
        var byCorners = TilesByCorners(rm, a.Tileset);
        var tiles = new List<GffStruct>();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var key = string.Join(",", Corner(x, y + 1), Corner(x + 1, y + 1), Corner(x + 1, y), Corner(x, y));
                if (!byCorners.TryGetValue(key, out var tile)) throw new InvalidDataException($"{a.Resref}: {a.Tileset} has no flat tile {key}");
                tiles.Add(new GffStruct(1).SetInt("Tile_ID", tile.Tile).SetInt("Tile_Orientation", tile.Orientation).SetInt("Tile_Height", 0)
                    .SetByte("Tile_MainLight1", 0).SetByte("Tile_MainLight2", 0).SetByte("Tile_SrcLight1", 0).SetByte("Tile_SrcLight2", 0)
                    .SetByte("Tile_AnimLoop1", 1).SetByte("Tile_AnimLoop2", 1).SetByte("Tile_AnimLoop3", 1));
            }
        var are = new GffStruct()
            .SetInt("ChanceLightning", 0).SetInt("ChanceRain", 0).SetInt("ChanceSnow", 0).SetString("Comments", "").SetInt("Creator_ID", -1)
            .SetByte("DayNightCycle", 0).SetList("Expansion_List", []).SetDWord("Flags", (uint)a.Flags).SetFloat("FogClipDist", 45)
            .SetInt("Height", height).SetInt("ID", -1).SetByte("IsNight", a.Night ? 1 : 0).SetByte("LightingScheme", 0).SetWord("LoadScreenID", 0)
            .SetInt("ModListenCheck", 0).SetInt("ModSpotCheck", 0).SetDWord("MoonAmbientColor", 0x404040).SetDWord("MoonDiffuseColor", 0x606060)
            .SetByte("MoonFogAmount", 0).SetDWord("MoonFogColor", 0).SetByte("MoonShadows", 0).SetLocString("Name", new LocString(a.Name))
            .SetByte("NoRest", 0).SetResRef("OnEnter", a.OnEnter).SetResRef("OnExit", "").SetResRef("OnHeartbeat", "").SetResRef("OnUserDefined", "")
            .SetByte("PlayerVsPlayer", a.Pvp).SetResRef("ResRef", a.Resref).SetByte("ShadowOpacity", 60).SetByte("SkyBox", 1)
            .SetDWord("SunAmbientColor", 0x707070).SetDWord("SunDiffuseColor", 0xB0B0B0).SetByte("SunFogAmount", 0).SetDWord("SunFogColor", 0)
            .SetByte("SunShadows", 1).SetString("Tag", a.Tag).SetList("Tile_List", tiles).SetResRef("Tileset", a.Tileset)
            .SetDWord("Version", 1).SetInt("Width", width).SetInt("WindPower", 0);

        var git = new GffStruct().SetStruct("AreaProperties", new GffStruct(100).SetInt("AmbientSndDay", 0).SetInt("AmbientSndNight", 0)
            .SetInt("AmbientSndDayVol", 0).SetInt("AmbientSndNitVol", 0).SetInt("EnvAudio", 0).SetInt("MusicBattle", 0)
            .SetInt("MusicDay", 0).SetInt("MusicNight", 0).SetInt("MusicDelay", 0));
        foreach (var list in GitLists) git.SetList(list, []);
        if (a.Ints != null || a.Strings != null) git.SetList("VarTable", Variables(a.Ints, a.Strings));
        foreach (var p in a.Waypoints ?? [])
        {
            float facing = Radians(p.Facing);
            git.GetList("WaypointList").Add(new GffStruct(5).SetString("Tag", p.Tag).SetResRef("TemplateResRef", "nw_waypoint001")
                .SetLocString("LocalizedName", new LocString(p.Tag)).SetByte("Appearance", 1).SetByte("HasMapNote", 0).SetByte("MapNoteEnabled", 0)
                .SetFloat("XPosition", p.At[0]).SetFloat("YPosition", p.At[1]).SetFloat("ZPosition", p.Ground == "swim" ? 0 : a.Ground)
                .SetFloat("XOrientation", MathF.Cos(facing)).SetFloat("YOrientation", MathF.Sin(facing))
                .SetList("VarTable", Variables(p.Ints, p.Strings)));
        }
        foreach (var p in a.Placeables ?? [])
            if (p.Model >= 0) git.GetList("Creature List").Add(Person(p, rm, a.Ground));
            else git.GetList("Placeable List").Add(Placeable(p, rm, a.Ground));
        foreach (var p in a.People ?? [])
        {
            var g = Gff.Read(rm.Read(p.Template, ResType.Utc) ?? throw new FileNotFoundException(p.Template + ".utc"));
            float facing = Radians(p.Facing);
            g.StructType = 4;
            g.SetFloat("XPosition", p.At[0]).SetFloat("YPosition", p.At[1]).SetFloat("ZPosition", a.Ground)
                .SetFloat("XOrientation", MathF.Cos(facing)).SetFloat("YOrientation", MathF.Sin(facing));
            git.GetList("Creature List").Add(g);
        }
        foreach (var t in a.Triggers ?? [])
        {
            float x = t.Size[0] / 2, y = t.Size[1] / 2;
            git.GetList("TriggerList").Add(new GffStruct(1).SetString("Tag", t.Tag).SetResRef("TemplateResRef", "newgeneric").SetLocString("LocalizedName", new LocString(t.Tag))
                .SetInt("Type", 0).SetString("LinkedTo", "").SetByte("LinkedToFlags", 0).SetByte("Cursor", 0).SetDWord("Faction", 1).SetFloat("HighlightHeight", 0)
                .SetResRef("ScriptOnEnter", t.OnEnter).SetList("VarTable", Variables(t.Ints, null))
                .SetFloat("XPosition", t.At[0]).SetFloat("YPosition", t.At[1]).SetFloat("ZPosition", a.Ground).SetFloat("XOrientation", 0).SetFloat("YOrientation", 0)
                .SetList("Geometry", new[] { (-x, -y), (x, -y), (x, y), (-x, y) }.Select(c => new GffStruct(3).SetFloat("PointX", c.Item1).SetFloat("PointY", c.Item2).SetFloat("PointZ", 0)).ToList()));
        }
        foreach (var st in a.Stores ?? [])
        {
            var g = Gff.Read(rm.Read(st.Template, ResType.Utm) ?? throw new FileNotFoundException(st.Template + ".utm"));
            g.StructType = 11;
            float facing = Radians(st.Facing);
            foreach (var f in g.Fields.Where(f => f.Type == GffType.ResRef && f.Label.StartsWith("On", StringComparison.Ordinal))) f.Value = "";
            g.SetString("Tag", st.Tag).SetLocString("LocName", new LocString(st.Name))
                .SetFloat("XPosition", st.At[0]).SetFloat("YPosition", st.At[1]).SetFloat("ZPosition", a.Ground)
                .SetFloat("XOrientation", MathF.Cos(facing)).SetFloat("YOrientation", MathF.Sin(facing));
            if (st.Strings != null) g.SetList("VarTable", Variables(null, st.Strings));
            git.GetList("StoreList").Add(g);
        }
        foreach (var c in (a.Creatures ?? []).Where(c => c.At != null))
        {
            var g = Creature(c, rm);
            float facing = Radians(c.Facing);
            g.StructType = 4;
            g.SetFloat("XPosition", c.At![0]).SetFloat("YPosition", c.At[1]).SetFloat("ZPosition", a.Ground)
                .SetFloat("XOrientation", MathF.Cos(facing)).SetFloat("YOrientation", MathF.Sin(facing));
            git.GetList("Creature List").Add(g);
        }
        return (are, git);
    }

    /// <summary>The blueprint of TG_D_AC10 is ac_d_ac10; scripts derive it the same way.</summary>
    static string Blueprint(CreatureSpec c) => "ac_" + c.Tag[3..].ToLowerInvariant();

    static GffStruct Creature(CreatureSpec c, ResMan rm)
    {
        if (!c.Tag.StartsWith("TG_") && !c.Tag.StartsWith("FO_")) throw new InvalidDataException($"{c.Tag}: a creature's tag starts with TG_ or FO_");
        bool target = c.Tag.StartsWith("TG_");
        if (target != (c.At != null)) throw new InvalidDataException($"{c.Tag}: targets have a place, foes none");
        var g = Gff.Read(rm.Read(c.Template, ResType.Utc) ?? throw new FileNotFoundException(c.Template + ".utc"));
        foreach (var label in new[] { "ItemList", "Equip_ItemList", "FeatList", "SpecAbilityList", "SkillList", "VarTable" })
            if (target || label is not ("FeatList" or "SkillList")) g.SetList(label, []);
        if (target) foreach (var f in g.Fields.Where(f => f.Type == GffType.ResRef && f.Label.StartsWith("Script", StringComparison.Ordinal))) f.Value = "";
        foreach (var (slot, item) in c.Equip ?? [])
            g.GetList("Equip_ItemList").Add(new GffStruct(slot switch { "chest" => 2u, "right" => 16u, "left" => 32u, _ => throw new InvalidDataException(slot) }).SetResRef("EquippedRes", item));
        var classes = g.GetList("ClassList");
        classes.RemoveRange(1, classes.Count - 1);
        classes[0].SetShort("ClassLevel", (short)c.Level);
        foreach (var f in new[] { "Str", "Dex", "Con", "Int", "Wis", "Cha" }) g.SetByte(f, (byte)(f == "Str" ? c.Strength : 10));
        foreach (var f in new[] { "fortbonus", "refbonus", "willbonus" }) g.SetShort(f, 0);
        g.SetString("Tag", c.Tag).SetResRef("TemplateResRef", Blueprint(c)).SetLocString("FirstName", new LocString(c.Name)).SetLocString("LastName", new LocString(""))
            .SetResRef("Conversation", "").SetByte("NaturalAC", (byte)c.NaturalAc).SetFloat("ChallengeRating", 0).SetInt("CRAdjust", 0)
            .SetShort("HitPoints", (short)c.Hp).SetShort("CurrentHitPoints", (short)c.Hp).SetShort("MaxHitPoints", (short)c.Hp)
            .SetWord("FactionID", c.Friend ? (ushort)5 : (ushort)1).SetByte("Plot", 0).SetByte("IsImmortal", 0).SetByte("Lootable", 0)
            .SetDWord("DecayTime", 5000).SetList("VarTable", Variables(c.Ints, null));
        if (target) g.SetResRef("ScriptSpawn", "ow_ac_tg").SetResRef("ScriptDeath", "ow_ac_tgdead").SetResRef("ScriptAttacked", "ow_ac_tghit").SetResRef("ScriptDamaged", "ow_ac_tgcalm").SetResRef("ScriptSpellAt", "ow_ac_tgspell").SetResRef("ScriptHeartbeat", "ow_ac_tgcalm");
        return g;
    }

    /// <summary>
    /// A desk or a helper with a model (appearance.2da row) is a person, not a placeable: a plot creature of the Friend
    /// faction, with no scripts but ow_ac_npc on its conversation, which opens the same dialog its placeable's OnUsed would.
    /// </summary>
    static GffStruct Person(PlaceableSpec p, ResMan rm, float ground)
    {
        var g = Gff.Read(rm.Read("nw_shopkeep", ResType.Utc) ?? throw new FileNotFoundException("nw_shopkeep.utc"));
        g.StructType = 4;
        foreach (var label in new[] { "ItemList", "Equip_ItemList", "SpecAbilityList" }) g.SetList(label, []);
        foreach (var f in g.Fields.Where(f => f.Type == GffType.ResRef && f.Label.StartsWith("Script", StringComparison.Ordinal))) f.Value = "";
        var ints = new Dictionary<string, int>(p.Ints ?? []);
        if (p.OnUsed == "ow_ac_t_talk") ints["AC_TUTOR"] = 1;
        else if (p.OnUsed != "ow_ac_talk") throw new InvalidDataException($"{p.Tag}: a person opens its dialog by ow_ac_talk or ow_ac_t_talk, not {p.OnUsed}");
        float facing = Radians(p.Facing);
        g.SetString("Tag", p.Tag).SetResRef("TemplateResRef", "").SetLocString("FirstName", new LocString(p.Name)).SetLocString("LastName", new LocString(""))
            .SetLocString("Description", new LocString(p.Description)).SetResRef("Conversation", "").SetResRef("ScriptDialogue", "ow_ac_npc")
            .SetWord("Appearance_Type", (ushort)p.Model).SetWord("FactionID", 5).SetByte("Plot", 1).SetByte("Lootable", 0).SetByte("NoPermDeath", 1)
            .SetList("VarTable", Variables(ints, p.Strings))
            .SetFloat("XPosition", p.At[0]).SetFloat("YPosition", p.At[1]).SetFloat("ZPosition", ground)
            .SetFloat("XOrientation", MathF.Cos(facing)).SetFloat("YOrientation", MathF.Sin(facing));
        return g;
    }

    static ResMan? _hakResources;
    /// <summary>The module's haks before the base game: people come from blueprints in them.</summary>
    static ResMan HakResources(GamePaths paths, AcademySpec spec)
    {
        if (_hakResources != null) return _hakResources;
        _hakResources = new ResMan(paths);
        foreach (var hak in spec.Module.Haks.Select(h => paths.Hak(h)).Where(File.Exists)) _hakResources.Add(new ErfSource(hak));
        _hakResources.AddBaseGame(includeUserOverride: false);
        return _hakResources;
    }

    static GffStruct Placeable(PlaceableSpec p, ResMan rm, float ground)
    {
        var g = Gff.Read(rm.Read(p.Template, ResType.Utp) ?? throw new FileNotFoundException(p.Template + ".utp"));
        g.StructType = 9;
        foreach (var f in g.Fields.Where(f => f.Type == GffType.ResRef && f.Label.StartsWith("On", StringComparison.Ordinal))) f.Value = "";
        bool useable = p.OnUsed.Length > 0 || p.Conversation.Length > 0 || (p.Strings?.Keys.Any(k => k is "OW_PLANE_PORTAL" or "OW_PLANE_STORE") ?? false);
        g.SetString("Tag", p.Tag).SetResRef("TemplateResRef", p.Template).SetLocString("LocName", new LocString(p.Name))
            .SetLocString("Description", new LocString(p.Description)).SetByte("Useable", useable ? 1 : 0).SetByte("Static", useable ? 0 : 1)
            .SetByte("Plot", 1).SetByte("HasInventory", 0).SetByte("Locked", 0).SetResRef("OnUsed", p.OnUsed).SetResRef("Conversation", p.Conversation)
            .SetFloat("X", p.At[0]).SetFloat("Y", p.At[1]).SetFloat("Z", ground).SetFloat("Bearing", Radians(p.Facing));
        if (p.Ints != null && p.Ints.TryGetValue("LOCKDC", out int dc))
            g.SetByte("Useable", 1).SetByte("Static", 0).SetByte("Locked", 1).SetByte("Lockable", 1).SetByte("OpenLockDC", (byte)dc);
        if (p.Appearance >= 0) g.SetDWord("Appearance", (uint)p.Appearance);
        if (p.Ints != null || p.Strings != null) g.SetList("VarTable", Variables(p.Ints, p.Strings));
        return g;
    }

    static float Radians(float degrees) => degrees * MathF.PI / 180f;

    static List<GffStruct> Variables(Dictionary<string, int>? ints, Dictionary<string, string>? strings) =>
        (ints ?? []).Select(v => new GffStruct().SetString("Name", v.Key).SetDWord("Type", 1).SetInt("Value", v.Value))
        .Concat((strings ?? []).Select(v => new GffStruct().SetString("Name", v.Key).SetDWord("Type", 3).SetString("Value", v.Value))).ToList();

    // ---- dialogs, module, factions

    static GffStruct Dialog(DialogSpec d)
    {
        static List<GffStruct> Links(List<int>? to, List<NodeSpec> nodes) => (to ?? []).Select((n, k) =>
            new GffStruct((uint)k).SetDWord("Index", (uint)n).SetResRef("Active", nodes[n].Active).SetByte("IsChild", 0)).ToList();
        GffStruct Node(NodeSpec n, bool entry, int index)
        {
            var s = new GffStruct((uint)index).SetLocString("Text", new LocString(n.Text)).SetDWord("Animation", 0).SetByte("AnimLoop", 1)
                .SetResRef("Script", n.Script).SetDWord("Delay", 0xFFFFFFFF).SetString("Comment", "").SetResRef("Sound", "").SetString("Quest", "");
            return entry
                ? s.SetString("Speaker", "").SetList("RepliesList", Links(n.Replies, d.Replies))
                : s.SetList("EntriesList", Links(n.Entries, d.Entries));
        }
        return new GffStruct().SetDWord("DelayEntry", 0).SetDWord("DelayReply", 0).SetResRef("EndConversation", "").SetResRef("EndConverAbort", "")
            .SetDWord("NumWords", 0).SetByte("PreventZoomIn", 1)
            .SetList("EntryList", d.Entries.Select((n, i) => Node(n, true, i)).ToList())
            .SetList("ReplyList", d.Replies.Select((n, i) => Node(n, false, i)).ToList())
            .SetList("StartingList", Links(d.Starts, d.Entries));
    }

    static GffStruct Journal(AcademySpec spec) => new GffStruct().SetList("Categories", (spec.Journal ?? []).Select((j, i) => new GffStruct((uint)i)
        .SetString("Tag", j.Tag).SetLocString("Name", new LocString(j.Name)).SetDWord("Priority", 2).SetDWord("XP", 0).SetWord("Picture", 0xFFFF).SetString("Comment", "")
        .SetList("EntryList", j.Entries.Select((e, k) => new GffStruct((uint)k).SetDWord("ID", (uint)e.Id).SetWord("End", (ushort)(e.End ? 1 : 0)).SetLocString("Text", new LocString(e.Text))).ToList())).ToList());

    static GffStruct Ifo(AcademySpec spec)
    {
        var m = spec.Module;
        var area = spec.Areas.Single(a => a.Waypoints?.Any(w => w.Tag == m.Entry) == true);
        var entry = area.Waypoints!.Single(w => w.Tag == m.Entry);
        if (m.Ints.ContainsKey("OW_RULES_CLASSIC"))
            throw new InvalidDataException("the player chooses the rules on the character screen: the module must not set them");
        var ifo = new GffStruct().SetWord("Expansion_Pack", 3)
            .SetList("Mod_Area_list", spec.Areas.Select(a => new GffStruct(6).SetResRef("Area_Name", a.Resref)).ToList())
            .SetInt("Mod_Creator_ID", 2).SetString("Mod_CustomTlk", m.Tlk).SetList("Mod_CutSceneList", []).SetByte("Mod_DawnHour", 6).SetByte("Mod_DuskHour", 18)
            .SetLocString("Mod_Description", new LocString(m.Description)).SetResRef("Mod_Entry_Area", area.Resref)
            .SetFloat("Mod_Entry_Dir_X", MathF.Cos(Radians(entry.Facing))).SetFloat("Mod_Entry_Dir_Y", MathF.Sin(Radians(entry.Facing)))
            .SetFloat("Mod_Entry_X", entry.At[0]).SetFloat("Mod_Entry_Y", entry.At[1]).SetFloat("Mod_Entry_Z", area.Ground)
            .SetList("Mod_Expan_List", []).SetList("Mod_GVar_List", [])
            .SetList("Mod_HakList", m.Haks.Select(h => new GffStruct(8).SetString("Mod_Hak", h)).ToList())
            .Set("Mod_ID", GffType.Void, Encoding.ASCII.GetBytes("OW_ACADEMY_ZH_01"))
            .SetByte("Mod_IsSaveGame", 0).SetString("Mod_MinGameVer", "1.89").SetByte("Mod_MinPerHour", 2).SetLocString("Mod_Name", new LocString(m.Name))
            .SetByte("Mod_StartDay", 1).SetByte("Mod_StartHour", 13).SetByte("Mod_StartMonth", 6).SetResRef("Mod_StartMovie", "")
            .SetDWord("Mod_StartYear", 1372).SetString("Mod_Tag", "OW_ACADEMY").SetDWord("Mod_Version", 3).SetByte("Mod_XPScale", 10)
            .SetList("VarTable", Variables(m.Ints, null));
        foreach (var (name, script) in m.Events) ifo.SetResRef("Mod_" + name, script);
        return ifo;
    }

    /// <summary>The five factions every module has, and the targets that count as friends.</summary>
    static GffStruct Factions()
    {
        string[] names = ["PC", "Hostile", "Commoner", "Merchant", "Defender", "Friend"];
        // Row: whose opinion; column: of whom.
        int[][] opinion = [[100, 0, 50, 50, 50, 100], [0, 100, 0, 0, 0, 50], [50, 0, 100, 50, 100, 50], [50, 0, 50, 100, 100, 50], [50, 0, 100, 100, 100, 50], [100, 50, 50, 50, 50, 100]];
        var list = new List<GffStruct>();
        for (int holder = 1; holder < names.Length; holder++)
            for (int of = 0; of < names.Length; of++)
                list.Add(new GffStruct((uint)list.Count).SetDWord("FactionID1", (uint)of).SetDWord("FactionID2", (uint)holder).SetDWord("FactionRep", (uint)opinion[holder][of]));
        return new GffStruct()
            .SetList("FactionList", names.Select((n, i) => new GffStruct((uint)i).SetDWord("FactionParentID", 0xFFFFFFFF)
                .SetString("FactionName", n).SetWord("FactionGlobal", i == 0 ? 0 : 1)).ToList())
            .SetList("RepList", list);
    }

    // ---- where things are, for automatic checks

    static void WritePoints(AcademySpec spec, string path)
    {
        var points = spec.Areas.SelectMany(a =>
            (a.Waypoints ?? []).Select(w => new { tag = w.Tag, kind = "waypoint", area = a.Resref, x = w.At[0], y = w.At[1], facing = w.Facing, ground = w.Ground })
            .Concat((a.Placeables ?? []).Select(p => new { tag = p.Tag, kind = p.Model >= 0 ? "person" : "placeable", area = a.Resref, x = p.At[0], y = p.At[1], facing = p.Facing, ground = "walk" }))
            .Concat((a.Creatures ?? []).Where(c => c.At != null).Select(c => new { tag = c.Tag, kind = "creature", area = a.Resref, x = c.At![0], y = c.At[1], facing = c.Facing, ground = "walk" })));
        var json = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(path, JsonSerializer.Serialize(points, json));
        // The tests: the item's number in the field test list, the level it needs, the rules it holds under, what to do and see.
        File.WriteAllText(path.Replace(".points.json", ".tests.json"), JsonSerializer.Serialize(spec.Tests.Select(t => new
        {
            id = t.Id, stand = "WP_" + t.Id, area = t.Area, x = t.At[0], y = t.At[1], facing = t.Facing, targets = t.Targets, button = t.Button,
            level = t.Level, rules = t.Rules, todo = t.Do, expect = t.Expect,
        }), json));
    }
}
