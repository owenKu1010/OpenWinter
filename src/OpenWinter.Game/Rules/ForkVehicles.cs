using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 692: the elemental vehicles of Eberron Campaign Setting ch.10, as journeys rather than things on the map. An item with the
/// local string <see cref="Local"/> ("airship", "galleon" or "rail") is the vehicle; using it (Unique Power) offers the places the
/// character knows (<see cref="ForkPlaces"/>) that it can go to: an airship anywhere; a galleon only from and to areas marked
/// <see cref="WaterMark"/>; the lightning rail only between areas marked <see cref="RailMark"/>. On leaving, the driver makes an opposed
/// Charisma check with the bound elemental (not needed with a dragonmark feat or under charm monster); a failure keeps it where it is.
/// The party members and associates close by go along, as many as it carries. The clock moves on by the distance over the vehicle's
/// speed: airship 20 miles an hour (15 aboard), galleon 20 (20 aboard), rail 25 (no limit). The distance is that between the two
/// areas' map positions (area ints <see cref="MilesX"/>, <see cref="MilesY"/>); where an area has none, the module int
/// <see cref="DefaultMiles"/>, else 100 miles. Not modelled: a hull on the map, sailing it, fights at sea or in the air, encounters on the way, cargo.
/// </summary>
public static class ForkVehicles
{
    public const string Local = "OW_VEHICLE", WaterMark = "OW_WATER_ROUTE", RailMark = "OW_RAIL_STATION";
    public const string MilesX = "OW_MILES_X", MilesY = "OW_MILES_Y", DefaultMiles = "OW_VEHICLE_MILES";
    /// <summary>The driver's local object while it is choosing where to go: the vehicle item.</summary>
    public const string PendingLocal = "OW_VEHICLE_PENDING";
    /// <summary>The bound elemental's Charisma (a Huge or greater elemental, MM).</summary>
    public const int ElementalCharisma = 11;
    const float Aboard = 30f;

    public sealed record Kind(string Id, string Name, int MilesPerHour, int Capacity, string Mark);

    public static readonly Kind[] Kinds =
    [
        new("airship", "元素飞空艇", 20, 15, ""),
        new("galleon", "元素帆船", 20, 20, WaterMark),
        new("rail", "闪电列车", 25, int.MaxValue, RailMark),
    ];

    public static Func<int> D20 = () => Random.Shared.Next(1, 21);

    public static Kind? Of(Item? item) =>
        item?.Locals.Strings.GetValueOrDefault(Local) is { Length: > 0 } id ? Kinds.FirstOrDefault(k => k.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase)) : null;

    static bool Marked(GameObject area, string mark) =>
        mark.Length == 0 || area.Locals.Ints.GetValueOrDefault(mark) != 0 || (area.Locals.Strings.GetValueOrDefault(mark) ?? "").Length > 0;

    static void Tell(World w, Creature c, string text) => w.Output?.SendMessage(c, text);

    /// <summary>Miles between two areas.</summary>
    public static float Miles(World w, Areas.Area from, Areas.Area to)
    {
        static bool Placed(Areas.Area a) => a.Locals.Ints.ContainsKey(MilesX) || a.Locals.Ints.ContainsKey(MilesY);
        if (Placed(from) && Placed(to))
            return Vector2.Distance(new(from.Locals.Ints.GetValueOrDefault(MilesX), from.Locals.Ints.GetValueOrDefault(MilesY)),
                new(to.Locals.Ints.GetValueOrDefault(MilesX), to.Locals.Ints.GetValueOrDefault(MilesY)));
        return w.Module.Locals.Ints.GetValueOrDefault(DefaultMiles) is > 0 and var miles ? miles : 100;
    }

    public static int Hours(Kind kind, float miles) => Math.Max(1, (int)MathF.Ceiling(miles / kind.MilesPerHour));

    /// <summary>The indices (into <see cref="ForkPlaces.List"/>) of the known places the vehicle can take the driver to from here, with the hours each takes.</summary>
    public static List<(int Index, int Hours)> Destinations(World w, Creature driver, Kind kind)
    {
        var found = new List<(int, int)>();
        if (driver.Area is not { } here || !Marked(here, kind.Mark)) return found;
        var places = ForkPlaces.List(driver);
        for (int i = 0; i < places.Count; i++)
            if (w.Get(ForkPlaces.Where(w, places[i]).Area) is Areas.Area there && there != here && Marked(there, kind.Mark))
                found.Add((i, Hours(kind, Miles(w, here, there))));
        return found;
    }

    /// <summary>The vehicle is used: the player is shown where it can go.</summary>
    public static bool Use(World w, Creature driver, Item item)
    {
        if (Of(item) is not { } kind) return false;
        if (driver.InCombat) { Tell(w, driver, "战斗中无法启程。"); return false; }
        if (driver.Area is { } here && !Marked(here, kind.Mark)) { Tell(w, driver, kind.Id == "rail" ? "这里没有闪电列车的车站。" : "这里没有可供航行的港口。"); return false; }
        var to = Destinations(w, driver, kind);
        if (to.Count == 0) { Tell(w, driver, "没有你知道、而且能抵达的目的地。"); return false; }
        driver.Locals.Objects[PendingLocal] = item.Id;
        driver.Locals.Ints.Remove(ForkPlaces.LocalPick);
        var places = ForkPlaces.List(driver);
        w.Output?.Notify("places", driver, new
        {
            ask = true,
            picked = -1,
            places = to.Select(d =>
            {
                var p = places[d.Index];
                var area = w.Get(ForkPlaces.Where(w, p).Area) as Areas.Area;
                return new { index = d.Index, name = $"{p.Name}（{d.Hours} 小时）", area = p.Area, areaName = area?.DisplayName(w.Resources.Talk) ?? "", familiarity = p.Familiarity, here = true };
            }).ToArray(),
        }, driver);
        return true;
    }

    /// <summary>The player answered the list (<paramref name="index"/> -1: cancelled). False when no vehicle was waiting.</summary>
    public static bool Answered(World w, Creature driver, int index)
    {
        if (!driver.Locals.Objects.Remove(PendingLocal, out uint id)) return false;
        if (index >= 0 && w.Get<Item>(id) is { } item) Travel(w, driver, item, index);
        return true;
    }

    static bool Exempt(World w, Creature driver)
    {
        var feats = w.Resources.TwoDA("feat");
        if (driver.Feats.Any(f => feats.Get(f, "LABEL").Contains("Dragonmark", StringComparison.OrdinalIgnoreCase))) return true;
        var spells = w.Resources.TwoDA("spells");
        return driver.Effects.Any(e => e.SpellId >= 0 && spells.Get(e.SpellId, "Label").Contains("Charm_Monster", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Sets out for the known place <paramref name="index"/>. False when it can't go there or the elemental won't.</summary>
    public static bool Travel(World w, Creature driver, Item item, int index)
    {
        if (Of(item) is not { } kind || driver.InCombat || driver.IsDead || driver.Area is not { } from) return false;
        var trip = Destinations(w, driver, kind).FirstOrDefault(d => d.Index == index);
        if (trip.Hours == 0) return false;
        if (!Exempt(w, driver))
        {
            int mine = D20() + CreatureRules.AbilityModifier(w, driver, NwRules.AbilityCha), its = D20() + (ElementalCharisma - 10) / 2;
            if (mine <= its) { Tell(w, driver, $"束缚的元素不肯听命（魅力对抗 {mine} 对 {its}）。可以再试一次。"); return false; }
        }
        var to = ForkPlaces.Where(w, ForkPlaces.List(driver)[index]);
        var travellers = new List<Creature> { driver };
        bool Near(Creature c) => c != driver && !c.IsDead && !c.IsDestroyed && c.Area == from && Vector3.Distance(c.Position, driver.Position) <= Aboard;
        travellers.AddRange(Society.PartyService.Of(w).PartyOf(driver).Where(Near));
        var ids = travellers.Select(c => c.Id).ToHashSet();
        travellers.AddRange(from.Objects.OfType<Creature>().Where(c => ids.Contains(c.Master) && !ids.Contains(c.Id) && Near(c)).ToList());
        if (travellers.Count > kind.Capacity)
        {
            Tell(w, driver, $"{kind.Name}最多载 {kind.Capacity} 人，其余的留在原地。");
            travellers = travellers.Take(kind.Capacity).ToList();
        }
        double seconds = trip.Hours * (double)w.Clock.HourMs / 1000.0;
        w.SkipTime(seconds);
        w.Clock.Advance(seconds);
        foreach (var c in travellers)
        {
            w.Jump(c, to);
            Tell(w, c, $"{kind.Name}航行了 {trip.Hours} 小时。");
        }
        return true;
    }
}
