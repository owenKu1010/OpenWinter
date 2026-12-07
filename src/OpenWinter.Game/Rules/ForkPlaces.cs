using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The places a creature knows well enough to teleport to (PHB Teleport, XPH Psionic Teleport): a list kept on the
/// creature, the same under both rule sets. Each is a name, an area (by resref) and a spot in it. A script adds
/// them (OW_PlaceAdd), or a module with the local int OW_PLACES_AUTO has every player note the spot where it first
/// enters each area, under the area's name. The creature picks one (the client request place-pick, or OW_PlacePick)
/// and the spell's script reads the pick (OW_PlacePicked).
/// Kept as creature locals, so saved with it: OW_PLACES (how many), OW_PLACE_&lt;n&gt; (area|x|y|z|facing|name) and
/// OW_PLACE_PICK (the chosen one + 1).
/// </summary>
public static class ForkPlaces
{
    public const string LocalCount = "OW_PLACES", LocalPrefix = "OW_PLACE_", LocalPick = "OW_PLACE_PICK", LocalAuto = "OW_PLACES_AUTO";
    public const int Most = 200;

    /// <summary>Familiarity: how well the creature knows the place (ForkTeleport: 0 very familiar ... 3 viewed once); 0 when not stated.</summary>
    public readonly record struct Place(string Area, Vector3 Position, float Facing, string Name, int Familiarity = 0);

    public static List<Place> List(Creature c)
    {
        var list = new List<Place>();
        int count = Math.Clamp(c.Locals.Ints.GetValueOrDefault(LocalCount), 0, Most);
        for (int i = 0; i < count; i++)
        {
            // area|x|y|z|facing|name, or area|x|y|z|facing|familiarity|name when the familiarity is not 0
            string[] bits = c.Locals.Strings.GetValueOrDefault(LocalPrefix + i, "").Split('|', 7);
            if (bits.Length < 6) continue;
            bool fam = bits.Length == 7;
            list.Add(new Place(bits[0], new Vector3(F(bits[1]), F(bits[2]), F(bits[3])), F(bits[4]), bits[fam ? 6 : 5], fam ? Math.Clamp((int)F(bits[5]), 0, 3) : 0));
        }
        return list;
    }

    static float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
    static string S(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    static void Store(Creature c, List<Place> list)
    {
        int old = c.Locals.Ints.GetValueOrDefault(LocalCount);
        for (int i = 0; i < Math.Max(old, list.Count); i++)
        {
            if (i < list.Count)
            {
                var p = list[i];
                c.Locals.Strings[LocalPrefix + i] = $"{p.Area}|{S(p.Position.X)}|{S(p.Position.Y)}|{S(p.Position.Z)}|{S(p.Facing)}|{(p.Familiarity > 0 ? p.Familiarity + "|" : "")}{p.Name}";
            }
            else c.Locals.Strings.Remove(LocalPrefix + i);
            c.Locals.Touch(LocalPrefix + i);
        }
        c.Locals.Ints[LocalCount] = list.Count;
        c.Locals.Touch(LocalCount);
    }

    /// <summary>Notes a place under a name (a place of the same name is replaced). Its index, or -1 for a spot in no area.</summary>
    public static int Add(World w, Creature c, string name, Location at, int familiarity = 0)
    {
        if (w.Get(at.Area) is not Areas.Area area) return -1;
        name = name.Replace('|', '/').Trim();
        if (name.Length == 0) name = area.DisplayName(w.Resources.Talk);
        var list = List(c);
        var place = new Place(area.ResRef, at.Position, at.FacingDegrees, name, Math.Clamp(familiarity, 0, 3));
        int i = list.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) list[i] = place;
        else if (list.Count >= Most) return -1;
        else { list.Add(place); i = list.Count - 1; }
        Store(c, list);
        return i;
    }

    /// <summary>How well the creature knows a place (-1 when there is none); sets it first when <paramref name="set"/> is 0 or more (clamped to 0–3).</summary>
    public static int Familiarity(Creature c, int index, int set = -1)
    {
        var list = List(c);
        if (index < 0 || index >= list.Count) return -1;
        if (set >= 0) { list[index] = list[index] with { Familiarity = Math.Clamp(set, 0, 3) }; Store(c, list); }
        return list[index].Familiarity;
    }

    /// <summary>Renames a place (request 655).</summary>
    public static bool Rename(Creature c, int index, string name)
    {
        var list = List(c);
        name = name.Replace('|', '/').Trim();
        if (index < 0 || index >= list.Count || name.Length == 0) return false;
        list[index] = list[index] with { Name = name };
        Store(c, list);
        return true;
    }

    public static bool Remove(Creature c, int index)
    {
        var list = List(c);
        if (index < 0 || index >= list.Count) return false;
        list.RemoveAt(index);
        Store(c, list);
        int pick = c.Locals.Ints.GetValueOrDefault(LocalPick) - 1;
        if (pick == index) c.Locals.Ints.Remove(LocalPick);
        else if (pick > index) c.Locals.Ints[LocalPick] = pick;
        c.Locals.Touch(LocalPick);
        return true;
    }

    /// <summary>Where a place is in the running module; invalid when its area is not in it.</summary>
    public static Location Where(World w, Place p) =>
        w.Areas.FirstOrDefault(a => a.ResRef.Equals(p.Area, StringComparison.OrdinalIgnoreCase)) is { } area
            ? new Location(area.Id, p.Position, p.Facing) : Location.Invalid;

    public static bool Pick(Creature c, int index)
    {
        if (index < 0 || index >= List(c).Count) return false;
        c.Locals.Ints[LocalPick] = index + 1;
        c.Locals.Touch(LocalPick);
        return true;
    }

    /// <summary>The index of the place the creature chose, or -1.</summary>
    public static int Picked(Creature c) => c.Locals.Ints.GetValueOrDefault(LocalPick) - 1 is int i && i >= 0 && i < List(c).Count ? i : -1;

    /// <summary>
    /// A player, or a player's psicrystal (接口 268: what it has seen its master knows), comes into an area: where the
    /// module asks for it, the first arrival is noted under the area's name.
    /// </summary>
    public static void Entered(World w, Areas.Area area, uint who)
    {
        if (w.Module.Locals.Ints.GetValueOrDefault(LocalAuto) == 0 || w.Get(who) is not Creature c || c.Area != area) return;
        if ((c.IsPC ? c : ForkPsicrystal.MasterOf(w, c)) is not { IsPC: true } pc) return;
        if (List(pc).Any(p => p.Area.Equals(area.ResRef, StringComparison.OrdinalIgnoreCase))) return;
        Add(w, pc, "", c.Location);
    }
}
