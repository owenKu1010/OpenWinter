using System.Text;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;
using OpenWinter.Editor.Tiles;

namespace OpenWinter.Editor.Commands;

/// <summary>An area's tileset changed: its ground laid again in plain tiles of the new set.</summary>
public static class AreaTileset
{
    /// <summary>What the change did: the command (null with an error), and the doors and other objects to look over.</summary>
    public sealed record Result(IEditCommand? Command, string? Error, int Doors, int Others);

    /// <summary>
    /// Puts the area on another tileset. The tiles of the old one mean nothing in the new, so
    /// the whole area becomes plain ground of the new set's default terrain, each tile keeping
    /// its lights. Objects stay where they are; doors (which fit a tile's doorway) and objects
    /// standing above or below the flat ground are counted, to be looked over.
    /// </summary>
    public static Result Change(GffDocument are, GffDocument? git, Tileset set, TileSolver solver, string tileset, string label)
    {
        string now = Encoding.Latin1.GetString(are.Root.GetRaw("Tileset") ?? []);
        if (string.Equals(now, tileset, StringComparison.OrdinalIgnoreCase)) return new(null, "The area is on this tileset already.", 0, 0);
        int width = (int)are.Root.GetUInt("Width"), height = (int)are.Root.GetUInt("Height");
        if (width < 1 || height < 1) return new(null, "This area's tile list could not be read.", 0, 0);
        if (AreaEdit.Blank(set, solver, width, height) is not { } cells) return new(null, "This tileset has no tiles for plain ground.", 0, 0);
        var old = are.Root.GetList("Tile_List");
        var list = new List<GffStruct>(cells.Length);
        for (int i = 0; i < cells.Length; i++)
        {
            var s = i < old.Count ? old[i].Clone() : new GffStruct { Id = 1 };
            s.Set("Tile_ID", s.Find("Tile_ID")?.Type ?? GffType.Int, (uint)cells[i].Id);
            s.Set("Tile_Orientation", s.Find("Tile_Orientation")?.Type ?? GffType.Int, (uint)cells[i].Orientation);
            s.Set("Tile_Height", s.Find("Tile_Height")?.Type ?? GffType.Int, (uint)cells[i].Height);
            foreach (var light in new[] { "Tile_MainLight1", "Tile_MainLight2", "Tile_SrcLight1", "Tile_SrcLight2" })
                if (s.Find(light) == null) s.Set(light, GffType.Byte, 0u);
            foreach (var anim in new[] { "Tile_AnimLoop1", "Tile_AnimLoop2", "Tile_AnimLoop3" })
                if (s.Find(anim) == null) s.Set(anim, GffType.Byte, 1u);
            list.Add(s);
        }
        int doors = 0, others = 0;
        if (git != null)
            foreach (var o in AreaObjects.Read(git))
            {
                if (o.Kind == AreaObjectKind.Door) doors++;
                else if (Math.Abs(o.Z) > 0.05f) others++;
            }
        var command = new CompositeCommand(label,
        [
            new SetFieldCommand(are.Root, "Tileset", GffType.ResRef, Encoding.ASCII.GetBytes(tileset.ToLowerInvariant()), label),
            new SetFieldCommand(are.Root, "Tile_List", GffType.List, list, label),
        ]);
        return new(command, null, doors, others);
    }

    /// <summary>The doors of an area that stand on one of the given tiles (index x + y × width), whose doorway the ground under them may no longer have.</summary>
    public static int DoorsOn(GffDocument git, IEnumerable<int> tiles, int width)
    {
        var set = tiles.ToHashSet();
        return AreaObjects.Read(git).Count(o => o.Kind == AreaObjectKind.Door
            && set.Contains((int)Math.Floor(o.X / AreaEdit.TileSize) + (int)Math.Floor(o.Y / AreaEdit.TileSize) * width));
    }
}
