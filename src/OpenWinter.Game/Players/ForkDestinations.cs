using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Players;

/// <summary>
/// 接口 546: the places a player can name as the end of a long way (find the path, PHB p.225; the dungeon explorer's version, CAd p.43).
/// A script opens the list with the plugin's DestinationPanel; the client draws it ("destination-panel", docs/NOTIFY.md) and the pick
/// ("destination-pick" {index}, -1 for none) runs the script on the player, with DestinationPicked answering the place as a location.
/// <para>
/// The list is built from what the character has seen: the areas it has been in (<see cref="ServerEvents.SeenLocal"/>, kept on the
/// character), and in each the exits (doors and triggers that lead to another area) and the landmarks (waypoints with a map note),
/// the exits of the area it stands in first, the nearest of them marked.
/// </para>
/// </summary>
public static class ForkDestinations
{
    public const int KindExit = 0, KindLandmark = 1;

    /// <summary>One place of the list.</summary>
    public readonly record struct Entry(string Area, string Name, int Kind, bool Here, bool Nearest, Location Where);

    sealed class Pending { public string Script = ""; public List<Entry> Entries = new(); }
    static readonly ConditionalWeakTable<Creature, Pending> Asked = new();

    static string AreaName(World w, Area a) => a.DisplayName(w.Resources.Talk) is { Length: > 0 } n ? n : a.Tag;

    static string ExitName(World w, GameObject via, Area dest)
    {
        string n = via.DisplayName(w.Resources.Talk);
        return n.Length > 0 ? n + " (" + AreaName(w, dest) + ")" : AreaName(w, dest);
    }

    /// <summary>Where one stands to take an exit: the door's front, or the trigger's spot.</summary>
    static Location Stand(World w, Creature pc, Area a, GameObject via) =>
        new(a.Id, via is Door d && pc.Area == a ? InterAreaMoveAction.DoorStand(w, pc, d) : via.Position, 0f);

    /// <summary>The exit of the area the creature stands in that is nearest to it (by straight line), or null when there is none.</summary>
    public static (GameObject Via, Area Dest)? NearestExit(World w, Creature c)
    {
        if (c.Area is not { } area) return null;
        (GameObject, Area)? best = null; float bestD = float.MaxValue;
        foreach (var (via, dest, _) in AreaRoutes.Exits(w, area))
        {
            float d = Vector3.DistanceSquared(via.Position, c.Position);
            if (d < bestD) { bestD = d; best = (via, dest); }
        }
        return best;
    }

    /// <summary>What the character could set out for: the area it stands in first, then the other areas it has been in.</summary>
    public static List<Entry> Build(World w, Creature pc)
    {
        var list = new List<Entry>();
        pc.Locals.Strings.TryGetValue(ServerEvents.SeenLocal, out string? seen);
        var areas = new List<Area>();
        if (pc.Area is { } mine) areas.Add(mine);
        foreach (string resref in (seen ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (w.FindArea(resref) is { } a && !areas.Contains(a)) areas.Add(a);
        var nearest = NearestExit(w, pc)?.Via;
        foreach (var area in areas)
        {
            bool here = area == pc.Area;
            string areaName = AreaName(w, area);
            foreach (var (via, dest, _) in AreaRoutes.Exits(w, area))
                list.Add(new Entry(areaName, ExitName(w, via, dest), KindExit, here, via == nearest, Stand(w, pc, area, via)));
            foreach (var o in area.Objects)
            {
                if (o.IsDestroyed || o is not Waypoint { HasMapNote: true } wp) continue;
                string note = wp.MapNote.Resolve(w.Resources.Talk);
                if (note.Length > 0) list.Add(new Entry(areaName, note, KindLandmark, here, false, new Location(area.Id, wp.Position, wp.FacingDegrees)));
            }
        }
        return list;
    }

    /// <summary>Has the player's client open the list; the pick runs <paramref name="script"/> on the player.</summary>
    public static bool Open(World w, Creature pc, string script)
    {
        if (!pc.HasPlayer || script.Length == 0) return false;
        var entries = Build(w, pc);
        var p = Asked.GetValue(pc, _ => new Pending());
        p.Script = script; p.Entries = entries;
        w.Output?.Notify("destination-panel", pc, new
        {
            places = entries.Select((e, i) => new { index = i, area = e.Area, name = e.Name, kind = e.Kind, here = e.Here, nearest = e.Nearest }).ToArray(),
        }, pc);
        return true;
    }

    /// <summary>The player chose a place of the list (or none, -1): {index}.</summary>
    [ClientRequest("destination-pick")]
    static void Pick(Request r)
    {
        if (!Asked.TryGetValue(r.Player, out var p) || p.Script.Length == 0) return;
        string script = p.Script;
        p.Script = "";
        int index = r.Int("index", -1);
        r.World.LastDestination = index >= 0 && index < p.Entries.Count ? p.Entries[index].Where : null;
        r.World.Scripts?.Run(script, r.Player.Id);
    }
}
