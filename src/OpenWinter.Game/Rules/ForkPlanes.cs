using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>How a plane lies to the others (DMG 3.5 chapter 5).</summary>
public enum PlaneKind { Material, Transitive, Inner, Outer, Demiplane }

/// <summary>A plane: its name in data, its kind, and its traits as fork_planes.2da spells them (column name to cell).</summary>
public sealed record PlaneInfo(string Id, PlaneKind Kind, IReadOnlyDictionary<string, string> Traits)
{
    /// <summary>A trait's cell, "" when the plane says nothing (the Material Plane's way then).</summary>
    public string this[string trait] => Traits.GetValueOrDefault(trait, "");
}

/// <summary>
/// Planes (a fork addition): which plane an area lies on, a creature's home plane, and who is extraplanar. The answers
/// are the same under classic rules, where only the traits' effects are left out, so that scripts and modules can ask
/// under either.
///
/// An area's plane: its local string OW_PLANE (a plane's name in any case), else the row of fork_plane_area.2da (columns
/// Area and Plane) for its resref (for modules that can't be edited), else the Material Plane. A name no table knows
/// is a plane of the module's own, with the Material Plane's traits.
///
/// The planes: fork_planes.2da (Plane, Kind, and the trait columns in <see cref="TraitColumns"/>) adds planes and
/// replaces the built-in ones: the 27 planes of the Great Wheel in the DMG 3.5 (material, the three transitive, the six
/// inner and the seventeen outer planes).
/// A trait of one area that differs from its plane's: the area's local string OW_PLANE_ and the column's name in capitals.
///
/// A creature's home plane: its local string OW_HOME_PLANE, else the elemental plane of an elemental's subtype, else
/// "outer" (some Outer Plane, not told which) for an outsider that is neither a player's character nor of the native
/// subtype, else the Material Plane.
///
/// Extraplanar (MM 3.5 glossary): a creature not on its home plane, and nobody on a transitive plane (Astral, Ethereal,
/// Shadow). A summoned creature is extraplanar wherever its kind comes from.
/// </summary>
public static partial class ForkPlanes
{
    public const string PlaneLocal = "OW_PLANE", HomeLocal = "OW_HOME_PLANE", TraitLocalPrefix = "OW_PLANE_";
    public const string Table = "fork_planes", AreaTable = "fork_plane_area";
    public const string Material = "material", Outer = "outer";
    const int RaceElemental = 16, RaceOutsider = 20;

    /// <summary>
    /// Races (racialtypes Label, lowercase) the Monster Manual 3.5 marks extraplanar, and their home plane: hound archon
    /// (MM p.16, Celestia), azer (MM p.21, the Plane of Fire), bralani (eladrin: Arborea), githyanki (Astral), githzerai
    /// (Limbo). Players of these races too (the user, 2026-12-02): banishment now sends a creature home rather than
    /// killing it. Natives (tiefling, aasimar, genasi, rakshasa) need nothing: material is the default. A player outsider
    /// with no Native subtype still stays material, since "outer" names no plane it could be sent to.
    /// </summary>
    static readonly Dictionary<string, string> RaceHomes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hound_archon"] = "celestia", ["azer"] = "fire", ["bralani"] = "arborea", ["githyanki"] = "astral", ["githzerai"] = "limbo",
    };

    /// <summary>The trait columns of fork_planes.2da. Name is the name shown (English; cn.tsv translates). Area is the resref of the area put into a module that has none of the plane.</summary>
    public static readonly string[] TraitColumns =
    [
        "Name", "Gravity", "Time", "Morphic", "Element", "Energy", "GoodEvil", "LawChaos", "Magic", "Enhanced", "EnhancedAs", "Impeded", "Allowed",
        "Special", "Subtype", "Area",
    ];

    /// <summary>A built-in plane; one off the Material Plane gets the area owp_&lt;id&gt; (zh_planes.hak; a resref keeps to 16 characters), used once that resource is there.</summary>
    static PlaneInfo Plane(string id, PlaneKind kind, params (string, string)[] traits)
    {
        var map = traits.ToDictionary(t => t.Item1, t => t.Item2, StringComparer.OrdinalIgnoreCase);
        if (kind != PlaneKind.Material) map.TryAdd("Area", "owp_" + id);
        return new(id, kind, map);
    }

    /// <summary>
    /// The planes of the Great Wheel as the DMG 3.5 lists them (p.151–167, the table of plane descriptions), for a module
    /// without fork_planes.2da. Spelling: Gravity normal/heavy/light/none/objective/subjective; Time normal/flowing/
    /// erratic/timeless; Morphic alterable (left out)/highly/magic/divine/static/sentient; Element a dominant element,
    /// "mixed" (the Abyss) or "random" (Limbo); Energy positive-/negative-minor/-major or "mixed"; GoodEvil and LawChaos
    /// good/evil/law/chaos/neutral with -mild or -strong; Magic normal/wild/dead/limited; Enhanced and Impeded the
    /// schools, descriptors or energies, ";" between (see <see cref="ForkPlaneMagic"/>); EnhancedAs the metamagic the enhancement acts as;
    /// Allowed (limited magic) the spells that still work; Special the rest of
    /// each plane's own page, ";" between: "class+10" (energy-dominant planes: class abilities using that energy, such as
    /// turning, at +10 levels), "trap" (weekly Will save, DC 10 + weeks there, or be bound to the plane), "revive" (those
    /// slain there rise at the next dawn), "no-material" (spells but force effects don't reach the Material Plane).
    /// </summary>
    static readonly Dictionary<string, PlaneInfo> BuiltIn = new PlaneInfo[]
    {
        Plane(Material, PlaneKind.Material, ("Name", "Material Plane")),
        // The transitive planes: mildly neutral.
        Plane("ethereal", PlaneKind.Transitive, ("Name", "Ethereal Plane"), ("Gravity", "none"), ("GoodEvil", "neutral-mild"),
            ("LawChaos", "neutral-mild"), ("Special", "no-material")),
        Plane("shadow", PlaneKind.Transitive, ("Name", "Plane of Shadow"), ("Morphic", "magic"), ("GoodEvil", "neutral-mild"),
            ("LawChaos", "neutral-mild"), ("Enhanced", "shadow"), ("EnhancedAs", "maximize"), ("Impeded", "light;fire")),
        Plane("astral", PlaneKind.Transitive, ("Name", "Astral Plane"), ("Gravity", "subjective"), ("Time", "timeless"),
            ("GoodEvil", "neutral-mild"), ("LawChaos", "neutral-mild"), ("Enhanced", "all"), ("EnhancedAs", "quicken")),
        // The inner planes: no alignment trait.
        Plane("air", PlaneKind.Inner, ("Name", "Elemental Plane of Air"), ("Gravity", "subjective"), ("Element", "air"),
            ("Enhanced", "air"), ("EnhancedAs", "empower;enlarge"), ("Impeded", "earth"), ("Subtype", "Air")),
        Plane("earth", PlaneKind.Inner, ("Name", "Elemental Plane of Earth"), ("Element", "earth"), ("Enhanced", "earth"),
            ("EnhancedAs", "empower;extend"), ("Impeded", "air"), ("Subtype", "Earth")),
        Plane("fire", PlaneKind.Inner, ("Name", "Elemental Plane of Fire"), ("Element", "fire"), ("Enhanced", "fire"),
            ("EnhancedAs", "maximize;enlarge"), ("Impeded", "water"), ("Subtype", "Fire")),
        Plane("water", PlaneKind.Inner, ("Name", "Elemental Plane of Water"), ("Gravity", "subjective"), ("Element", "water"),
            ("Enhanced", "water"), ("EnhancedAs", "extend;enlarge"), ("Impeded", "fire"), ("Subtype", "Water")),
        Plane("positive", PlaneKind.Inner, ("Name", "Positive Energy Plane"), ("Gravity", "subjective"), ("Energy", "positive-major"),
            ("Enhanced", "positive"), ("EnhancedAs", "maximize"), ("Impeded", "negative"), ("Special", "class+10")),
        Plane("negative", PlaneKind.Inner, ("Name", "Negative Energy Plane"), ("Gravity", "subjective"), ("Energy", "negative-major"),
            ("Enhanced", "negative"), ("EnhancedAs", "maximize"), ("Impeded", "positive"), ("Special", "class+10")),
        // The outer planes, round the wheel from Ysgard: all divinely morphic.
        Plane("ysgard", PlaneKind.Outer, ("Name", "Ysgard"), ("Morphic", "divine"), ("Energy", "positive-minor"), ("LawChaos", "chaos-mild"),
            ("Special", "revive")),
        Plane("limbo", PlaneKind.Outer, ("Name", "Ever-Changing Chaos of Limbo"), ("Gravity", "subjective"), ("Morphic", "highly"), ("Element", "random"),
            ("LawChaos", "chaos-strong"), ("Magic", "wild"), ("Special", "wild20")),
        Plane("pandemonium", PlaneKind.Outer, ("Name", "Pandemonium"), ("Gravity", "objective"), ("Morphic", "divine"), ("LawChaos", "chaos-mild"),
            ("Special", "wind")),
        Plane("abyss", PlaneKind.Outer, ("Name", "Abyss"), ("Morphic", "divine"), ("Element", "mixed"), ("Energy", "mixed"),
            ("GoodEvil", "evil-mild"), ("LawChaos", "chaos-mild")),
        Plane("carceri", PlaneKind.Outer, ("Name", "Carceri"), ("Morphic", "divine"), ("GoodEvil", "evil-mild")),
        Plane("hades", PlaneKind.Outer, ("Name", "Hades"), ("Morphic", "divine"), ("GoodEvil", "evil-strong"), ("Special", "trap")),
        Plane("gehenna", PlaneKind.Outer, ("Name", "Gehenna"), ("Morphic", "divine"), ("GoodEvil", "evil-mild")),
        Plane("baator", PlaneKind.Outer, ("Name", "Baator"), ("Morphic", "divine"), ("GoodEvil", "evil-mild"), ("LawChaos", "law-mild")),
        Plane("acheron", PlaneKind.Outer, ("Name", "Acheron"), ("Gravity", "objective"), ("Morphic", "divine"), ("LawChaos", "law-mild")),
        Plane("mechanus", PlaneKind.Outer, ("Name", "Mechanus"), ("Gravity", "objective"), ("Morphic", "divine"), ("LawChaos", "law-strong")),
        Plane("arcadia", PlaneKind.Outer, ("Name", "Arcadia"), ("Morphic", "divine"), ("LawChaos", "law-mild")),
        Plane("celestia", PlaneKind.Outer, ("Name", "Celestia"), ("Morphic", "divine"), ("GoodEvil", "good-mild"), ("LawChaos", "law-mild")),
        Plane("bytopia", PlaneKind.Outer, ("Name", "Bytopia"), ("Gravity", "objective"), ("Morphic", "divine"), ("GoodEvil", "good-mild")),
        Plane("elysium", PlaneKind.Outer, ("Name", "Elysium"), ("Morphic", "divine"), ("Energy", "positive-minor"), ("GoodEvil", "good-strong"),
            ("Special", "trap")),
        Plane("beastlands", PlaneKind.Outer, ("Name", "Beastlands"), ("Morphic", "divine"), ("GoodEvil", "good-mild")),
        Plane("arborea", PlaneKind.Outer, ("Name", "Arborea"), ("Morphic", "divine"), ("GoodEvil", "good-mild"), ("LawChaos", "chaos-mild")),
        Plane("outlands", PlaneKind.Outer, ("Name", "Outlands"), ("Morphic", "divine"), ("GoodEvil", "neutral-mild"), ("LawChaos", "neutral-mild"),
            ("Magic", "limited")),
    }.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Layers whose traits differ from their plane's (DMG 3.5): Baator's Phlegethos is fire-dominant and Cania cold
    /// (3d10 cold a round, p.163); Pandemonium's Phlegethon has normal gravity (p.159). The key is "plane/layer".
    /// </summary>
    static readonly Dictionary<string, Dictionary<string, string>> BuiltInLayers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["baator/phlegethos"] = new(StringComparer.OrdinalIgnoreCase) { ["Element"] = "fire" },
        ["baator/cania"] = new(StringComparer.OrdinalIgnoreCase) { ["Element"] = "cold" },
        ["pandemonium/phlegethon"] = new(StringComparer.OrdinalIgnoreCase) { ["Gravity"] = "normal" },
    };

    /// <summary>Area local string: the layer of its plane the area lies on (Avernus, Cania, Pluton …).</summary>
    public const string LayerLocal = "OW_PLANE_LAYER", LayerTable = "fork_plane_layers";

    /// <summary>The layer an area lies on, lowercase; "" for none.</summary>
    public static string LayerOf(Area area) => Name(area.Locals.Strings.GetValueOrDefault(LayerLocal)) ?? "";

    /// <summary>
    /// A layer's own value for a trait column, or null when the layer doesn't change it: fork_plane_layers.2da (columns
    /// Plane, Layer and any of the trait columns) first, then the built-in layers.
    /// </summary>
    public static string? LayerTrait(World w, string plane, string layer, string column)
    {
        if (layer.Length == 0) return null;
        var table = w.Resources.TwoDA(LayerTable);
        for (int r = 0; r < table.RowCount; r++)
            if (table.Get(r, "Plane").Equals(plane, StringComparison.OrdinalIgnoreCase) && table.Get(r, "Layer").Equals(layer, StringComparison.OrdinalIgnoreCase))
                return table.Get(r, column) is { Length: > 0 } cell && cell != "****" ? cell.Trim().ToLowerInvariant() : null;
        return BuiltInLayers.TryGetValue(plane + "/" + layer, out var own) && own.TryGetValue(column, out var value) ? value : null;
    }

    static string? Name(string? text) => text is { Length: > 0 } && text != "****" ? text.Trim().ToLowerInvariant() : null;

    /// <summary>The plane an area lies on: never empty, "material" when nothing says otherwise.</summary>
    public static string Of(World w, Area area)
    {
        if (Name(area.Locals.Strings.GetValueOrDefault(PlaneLocal)) is { } marked) return marked;
        var table = w.Resources.TwoDA(AreaTable);
        for (int r = 0; r < table.RowCount; r++)
        {
            string listed = table.Get(r, "Area");
            if (listed.Length > 0 && Name(table.Get(r, "Plane")) is { } plane
                && (listed.Equals(area.ResRef, StringComparison.OrdinalIgnoreCase)
                    || listed.Equals(area.SourceResRef, StringComparison.OrdinalIgnoreCase))) return plane;
        }
        return Material;
    }

    /// <summary>The plane the creature is on; the Material Plane outside any area.</summary>
    public static string Of(World w, Creature c) => c.Area is { } area ? Of(w, area) : Material;

    /// <summary>What is known of a plane; a name no table knows is a plane with the Material Plane's traits.</summary>
    public static PlaneInfo Info(World w, string plane)
    {
        string id = Name(plane) ?? Material;
        var table = w.Resources.TwoDA(Table);
        for (int r = 0; r < table.RowCount; r++)
        {
            if (!table.Get(r, "Plane").Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
            var traits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string column in TraitColumns)
                if (table.Get(r, column) is { Length: > 0 } cell && cell != "****") traits[column] = cell;
            if (!traits.ContainsKey("Name") && BuiltIn.TryGetValue(id, out var named) && named["Name"] is { Length: > 0 } name)
                traits["Name"] = name;   // a row that doesn't name the plane keeps the book's name
            var kind = Enum.TryParse<PlaneKind>(table.Get(r, "Kind"), ignoreCase: true, out var k) ? k
                : BuiltIn.TryGetValue(id, out var same) ? same.Kind : PlaneKind.Demiplane;
            return new PlaneInfo(id, kind, traits);
        }
        return BuiltIn.TryGetValue(id, out var known) ? known
            : new PlaneInfo(id, id == Outer ? PlaneKind.Outer : PlaneKind.Demiplane, new Dictionary<string, string>());
    }

    /// <summary>Every plane the tables know: the module's first, then the built-in ones it doesn't replace.</summary>
    public static IReadOnlyList<string> Known(World w)
    {
        var all = new List<string>();
        var table = w.Resources.TwoDA(Table);
        for (int r = 0; r < table.RowCount; r++)
            if (Name(table.Get(r, "Plane")) is { } id && !all.Contains(id)) all.Add(id);
        foreach (string id in BuiltIn.Keys)
            if (!all.Contains(id)) all.Add(id);
        return all;
    }

    /// <summary>
    /// A trait of an area as data spells it: the area's own (OW_PLANE_GRAVITY and so on), else its layer's
    /// (<see cref="LayerTrait"/>), else its plane's; "" for none.
    /// </summary>
    public static string Trait(World w, Area area, string trait)
    {
        if (area.Locals.Strings.GetValueOrDefault(TraitLocalPrefix + trait.ToUpperInvariant()) is { Length: > 0 } own) return own.Trim().ToLowerInvariant();
        string plane = Of(w, area);
        return LayerTrait(w, plane, LayerOf(area), trait) ?? Info(w, plane)[trait].ToLowerInvariant();
    }

    /// <summary>Gravity where an area is, by number (0 normal, 1 heavy, 2 light, 3 none, 4 objective, 5 subjective).</summary>
    public static int GravityCode(World w, Area area) => ForkPlaneSystem.GravityCode(w, area);

    /// <summary>The plane a creature is native to.</summary>
    public static string HomeOf(World w, Creature c)
    {
        if (Name(c.Locals.Strings.GetValueOrDefault(HomeLocal)) is { } told) return told;
        if (c.Race == RaceElemental)
            foreach (string id in Known(w))
                if (Info(w, id)["Subtype"] is { Length: > 0 } subtype && ForkRaceGaps.HasSubtype(w, c, subtype)) return id;
        if (c.Race == RaceOutsider && !c.IsPC && !ForkRaceGaps.HasSubtype(w, c, "Native")) return Outer;
        if (RaceHomes.TryGetValue(w.Resources.TwoDA("racialtypes").Get(c.Race, "Label"), out var home)) return home;
        return Material;
    }

    /// <summary>Whether the creature is extraplanar where it is.</summary>
    public static bool IsExtraplanar(World w, Creature c) => c.Area is { } area && IsExtraplanar(w, c, Of(w, area));

    /// <summary>Whether the creature would be extraplanar on a plane.</summary>
    public static bool IsExtraplanar(World w, Creature c, string plane)
    {
        if (Info(w, plane).Kind == PlaneKind.Transitive) return false;
        if (c.AssociateType == AssociateService.Summoned && !c.Locals.Strings.ContainsKey(HomeLocal)) return true;
        // request 780: a template that gives the extraplanar subtype: not at home on the Material Plane
        if (c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal) && string.Equals(Name(plane) ?? Material, Material, StringComparison.OrdinalIgnoreCase) && ForkTemplates.AddsSubtype(w, c, "Extraplanar")) return true;
        return !HomeOf(w, c).Equals(Name(plane) ?? Material, StringComparison.OrdinalIgnoreCase);
    }
}
