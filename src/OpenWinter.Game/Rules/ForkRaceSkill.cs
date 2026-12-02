using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Race skill bonuses that hold on one kind of land or for a thing of one material (fork_race_skill.2da: Race,
/// Skill, Bonus, Terrain, Material), tabletop rules only. A row with a Terrain counts while the creature stands on
/// that land; a row with a Material counts only in a check about an item of that material. Both set: both must fit.
/// </summary>
public static class ForkRaceSkill
{
    public const string Table = "fork_race_skill", MaterialLocal = "OW_MATERIAL", MaterialColumn = "ForkMaterial";
    /// <summary>ITEM_PROPERTY_MATERIAL, its cost value a row of iprp_matcost.2da.</summary>
    public const int PropertyMaterial = 85;

    sealed record Row(int Race, int Skill, int Bonus, Terrain? Land, string[] Materials);

    static readonly ConditionalWeakTable<ResMan, Row[]> Cache = new();

    static Row[] Rows(World w) => Cache.GetValue(w.Resources, rm =>
    {
        var t = rm.TwoDA(Table);
        var rows = new List<Row>();
        for (int r = 0; r < t.RowCount; r++)
        {
            int race = t.GetInt(r, "Race", -1), skill = t.GetInt(r, "Skill", -1), bonus = t.GetInt(r, "Bonus", 0);
            if (race < 0 || skill < 0 || bonus == 0) continue;
            string land = t.Get(r, "Terrain"), material = t.Get(r, "Material");
            Terrain? terrain = null;
            if (land.Length > 0)
            {
                if (!Enum.TryParse<Terrain>(land, ignoreCase: true, out var parsed)) continue;   // a land the engine doesn't know: never
                terrain = parsed;
            }
            rows.Add(new Row(race, skill, bonus, terrain, material.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        }
        return rows.ToArray();
    });

    /// <summary>What an item is made of: its OW_MATERIAL, else its material property, else its base item's ForkMaterial; "" unknown.</summary>
    public static string ItemMaterial(World w, Item item)
    {
        if (item.Locals.Strings.TryGetValue(MaterialLocal, out var own) && own.Length > 0) return own;
        foreach (var p in item.Properties)
            if (p.Type == PropertyMaterial)
            {
                string label = w.Resources.TwoDA("iprp_matcost").Get(p.CostTableValue, "Label");
                if (label.Length > 0) return label;
            }
        return w.Resources.TwoDA("baseitems").Get(item.BaseItem, MaterialColumn);
    }

    /// <summary>The bonus of the creature's race to a skill where it stands, and for the item when the check is about one.</summary>
    public static int Bonus(World w, Creature c, int skill, GameObject? about = null)
    {
        if (!ForkRaceGaps.Tabletop(w)) return 0;
        var rows = Rows(w);
        if (rows.Length == 0) return 0;
        int race = ForkRaceOverlay.TraitRace(c), total = 0;
        Terrain? here = null;
        string? material = null;
        foreach (var row in rows)
        {
            if (row.Race != race || row.Skill != skill) continue;
            if (row.Materials.Length > 0 != about is Item) continue;                  // item rows in item checks only, and the other way
            if (row.Land is { } land && land != (here ??= ForkTerrain.Of(w, c))) continue;
            if (row.Materials.Length > 0)
            {
                material ??= ItemMaterial(w, (Item)about!);
                if (!row.Materials.Contains(material, StringComparer.OrdinalIgnoreCase)) continue;
            }
            total += row.Bonus;
        }
        return total;
    }
}

/// <summary>Which placeables are trees (fork_trees.2da: Appearance, a placeables.2da row). Tileset trees are not known.</summary>
public static class ForkTrees
{
    public const string Table = "fork_trees";

    static readonly ConditionalWeakTable<ResMan, HashSet<int>> Cache = new();

    static HashSet<int> Appearances(World w) => Cache.GetValue(w.Resources, rm =>
    {
        var t = rm.TwoDA(Table);
        var set = new HashSet<int>();
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Appearance", -1) is >= 0 and var a) set.Add(a);
        return set;
    });

    public static bool IsTree(World w, GameObject o) => o is Placeable p && Appearances(w).Contains(p.Appearance);

    /// <summary>The trees of the area within the radius (metres, flat distance) of the place, nearest first.</summary>
    public static List<Placeable> Within(World w, Location at, float radius)
    {
        var found = new List<Placeable>();
        if (w.Get(at.Area) is not Area area || Appearances(w).Count == 0) return found;
        foreach (var o in area.Objects)
            if (o is Placeable p && IsTree(w, p) && Flat(p, at) <= radius) found.Add(p);
        found.Sort((a, b) => Flat(a, at).CompareTo(Flat(b, at)));
        return found;
    }

    static float Flat(Placeable p, Location at) =>
        MathF.Sqrt((p.Position.X - at.Position.X) * (p.Position.X - at.Position.X) + (p.Position.Y - at.Position.Y) * (p.Position.Y - at.Position.Y));
}
