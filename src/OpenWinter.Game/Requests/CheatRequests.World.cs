using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Areas;
using OpenWinter.Game.DungeonMaster;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 687 G–J: the cheat console's creatures, templates and classes, travel, time and weather. Allowed and answered
/// as the rest of the console is (<see cref="ForkCheat.Allowed"/>, <c>cheat-result</c>); none of these can be undone
/// from the log (<c>cheat-despawn</c> takes back what <c>cheat-spawn</c> made). The world acts go through
/// <see cref="DMActions"/>, with the player as a server-side actor, so a single player needs no DM client.
/// </summary>
static class CheatWorldRequests
{
    /// <summary>Int local on a creature <c>cheat-spawn</c> made.</summary>
    const string SpawnedLocal = "OW_CHEAT_SPAWN";
    const int MaxSpawn = 20, HostileFaction = 1, CommonerFaction = 2;
    const float NearbyRange = 20f;
    const int NearbyMost = 60;

    static DmActor Actor(Request r) => new("cheat", r.Player);

    static void Answer(Request r, string reason) =>
        r.World.Output?.Notify("cheat-result", r.Player, new { ok = reason.Length == 0, reason, log = ForkCheat.Log(r.Player) }, r.Player);

    static void Do(Request r, Func<string> act) => Answer(r, ForkCheat.Allowed(r.World, r.Player) ? act() : "disabled");

    static string Done(bool ok) => ok ? "" : "failed";

    [ClientRequest("cheat-spawn")]
    static void Spawn(Request r) => Do(r, () =>
    {
        if (r.Player.Area is not { } area) return "failed";
        int count = r.Int("count", 1);
        if (count is < 1 or > MaxSpawn) return "bad-value";
        var actor = Actor(r);
        int made = 0;
        for (int i = 0; i < count; i++)
        {
            float angle = r.Player.FacingDegrees * MathF.PI / 180 + i * MathF.Tau / MathF.Max(8, count);
            var pos = r.Player.Position + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * (3 + i / 8);
            if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z) is { } z) pos.Z = z; else pos = r.Player.Position;
            if (DMCreator.Spawn(r.World, actor, "creature", r.Str("resref"), area, pos, angle + MathF.PI) is not Creature c) break;
            c.Locals.Ints[SpawnedLocal] = 1;
            DMActions.SetFaction(r.World, actor, c, r.Bool("hostile") ? HostileFaction : CommonerFaction);
            made++;
        }
        return made > 0 ? "" : "bad-value";
    });

    [ClientRequest("cheat-despawn")]
    static void Despawn(Request r) => Do(r, () =>
    {
        foreach (var c in r.World.Areas.SelectMany(a => a.Objects).OfType<Creature>()
                     .Where(c => !c.IsPC && c.Locals.Ints.GetValueOrDefault(SpawnedLocal) == 1).ToList())
            r.World.Destroy(c);
        return "";
    });

    [ClientRequest("cheat-creature")]
    static void Act(Request r) => Do(r, () =>
    {
        if (r.World.Get(r.Id("target")) is not Creature c) return "no-target";
        var actor = Actor(r);
        return r.Str("action") switch
        {
            "heal" => Done(DMActions.Heal(r.World, actor, c)),
            "kill" => Done(DMActions.Kill(r.World, actor, c)),
            "destroy" => Done(DMActions.Destroy(r.World, actor, c)),
            "ai" => Done(DMActions.ToggleAI(r.World, actor, c)),
            _ => "bad-value",
        };
    });

    /// <summary>A refusal of <see cref="ForkTemplates.Apply"/> answers "template:&lt;its code&gt;".</summary>
    [ClientRequest("cheat-template")]
    static void Template(Request r) => Do(r, () =>
    {
        if (r.World.Get(r.Id("target")) is not Creature c) return "no-target";
        int code = ForkTemplates.Apply(r.World, c, r.Str("label"));
        return code == ForkTemplates.Done ? "" : "template:" + code;
    });

    /// <summary>Levels of one class, chosen as an automatic level-up chooses; a player's character is given the experience first.</summary>
    [ClientRequest("cheat-class")]
    static void Class(Request r) => Do(r, () =>
    {
        if (r.World.Get(r.Id("target")) is not Creature c) return "no-target";
        int cls = r.Int("class", -1), levels = r.Int("levels", 1);
        var classes = r.World.Resources.TwoDA("classes");
        if (cls < 0 || cls >= classes.RowCount || levels is < 1 or > 40) return "bad-value";
        CreatureRules.EnsureInit(r.World, c);
        for (int i = 0; i < levels; i++)
        {
            int next = c.TotalLevel + 1;
            if (c.IsPC && next <= CreatureRules.MaxLevel && CreatureRules.XPForLevel(r.World, next) is var need and < int.MaxValue && c.Experience < need)
                CreatureRules.SetXP(r.World, c, need);
            if (Society.HenchmanLevels.LevelUp(r.World, c, cls, true, Society.HenchmanLevels.ClassInvalid) == 0) return "failed";
        }
        return "";
    });

    /// <summary>{waypoint: tag or id} or {area: resref, tag or id}.</summary>
    [ClientRequest("cheat-jump")]
    static void Jump(Request r) => Do(r, () =>
    {
        GameObject? Named(string name) =>
            r.Element(name) is { ValueKind: JsonValueKind.String } && r.Str(name) is { Length: > 0 } tag
                ? r.World.ByTag(tag).FirstOrDefault(o => name == "waypoint" ? o is Waypoint : o is Area)
                    ?? (name == "area" ? r.World.Areas.FirstOrDefault(a => string.Equals(a.ResRef, tag, StringComparison.OrdinalIgnoreCase)) : null)
                : r.World.Get(r.Id(name));
        Area area;
        Vector3 pos;
        if (r.Element("waypoint") != null)
        {
            if (Named("waypoint") is not Waypoint { Area: { } there } point) return "no-target";
            (area, pos) = (there, point.Position);
        }
        else
        {
            if (Named("area") is not Area to) return "no-target";
            area = to;
            // A waypoint or a door of the area, else its middle.
            var at = to.Objects.OfType<Waypoint>().Cast<GameObject>().FirstOrDefault() ?? to.Objects.OfType<Door>().FirstOrDefault();
            pos = at?.Position ?? new Vector3(to.Width * Area.TileSize / 2, to.Height * Area.TileSize / 2, 0);
            if (at == null && to.Walkmesh.HighestGround(pos.X, pos.Y) is { } z) pos.Z = z;
        }
        return Done(DMActions.JumpToPoint(r.World, Actor(r), area, pos));
    });

    [ClientRequest("cheat-time")]
    static void Time(Request r) => Do(r, () =>
        r.Int("hour", -1) is var hour and >= 0 and <= 23 ? Done(DMActions.SetTime(r.World, Actor(r), hour, 0)) : "bad-value");

    /// <summary>The player's area: 0 clear, 1 rain, 2 snow, -1 the area's own again. An interior answers "failed".</summary>
    [ClientRequest("cheat-weather")]
    static void Weather(Request r) => Do(r, () =>
    {
        if (r.Int("weather", -2) is not (>= -1 and <= 2 and var weather)) return "bad-value";
        return r.Player.Area is { } area ? Done(DMActions.SetWeather(r.World, Actor(r), area, weather)) : "failed";
    });

    /// <summary>The creatures and placeables around the player, nearest first: notification <c>cheat-nearby</c> {objects:[{id,name,kind}]}.</summary>
    [ClientRequest("cheat-nearby")]
    static void Nearby(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        var talk = r.World.Resources.Talk;
        var objects = (r.Player.Area?.Objects ?? Enumerable.Empty<GameObject>())
            .Where(o => o is Creature or Placeable && o != r.Player && !o.IsDestroyed && Vector3.Distance(o.Position, r.Player.Position) <= NearbyRange)
            .OrderBy(o => Vector3.Distance(o.Position, r.Player.Position)).Take(NearbyMost)
            .Select(o => new
            {
                id = o.Id,
                name = o is Creature c ? c.DisplayName(talk) : o.Name.Resolve(talk),
                kind = o is Creature ? "creature" : "placeable",
            }).ToList();
        r.World.Output?.Notify("cheat-nearby", r.Player, new { objects }, r.Player);
    }
}
