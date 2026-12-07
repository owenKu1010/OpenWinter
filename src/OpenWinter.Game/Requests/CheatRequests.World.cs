using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Areas;
using OpenWinter.Game.DungeonMaster;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 687 G–J, M, N: the cheat console's creatures, templates and classes, travel, time, weather, waiting and crafting. Allowed and answered
/// as the rest of the console is (<see cref="ForkCheat.Allowed"/>, <c>cheat-result</c>); none of these can be undone
/// from the log (<c>cheat-despawn</c> takes back what <c>cheat-spawn</c> made). The world acts go through
/// <see cref="DMActions"/>, with the player as a server-side actor, so a single player needs no DM client.
/// </summary>
static class CheatWorldRequests
{
    /// <summary>Int local on a creature <c>cheat-spawn</c> made.</summary>
    const string SpawnedLocal = "OW_CHEAT_SPAWN";
    const int MaxSpawn = 20, HostileFaction = 0, CommonerFaction = 1;   // STANDARD_FACTION_*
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

    /// <summary>{plane: id}, {waypoint: tag or id} or {area: resref, tag or id}.</summary>
    [ClientRequest("cheat-jump")]
    static void Jump(Request r) => Do(r, () =>
    {
        GameObject? Named(string name) =>
            r.Element(name) is { ValueKind: JsonValueKind.String } && r.Str(name) is { Length: > 0 } tag
                ? r.World.ByTag(tag).FirstOrDefault(o => name == "waypoint" ? o is Waypoint : o is Area)
                    ?? (name == "area" ? r.World.Areas.FirstOrDefault(a => string.Equals(a.ResRef, tag, StringComparison.OrdinalIgnoreCase)) : null)
                : r.World.Get(r.Id(name));
        if (r.Str("plane") is { Length: > 0 } plane)
        {
            var went = ForkPlanes.Travel(r.World, r.Player, plane, flags: PlaneTravelFlags.IgnoreAnchor);
            return went == PlaneTravelResult.Arrived ? "" : went == PlaneTravelResult.NoSuchPlace ? "no-target" : "failed";
        }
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

    /// <summary>The planes the module knows and how many of its areas lie on each: notification <c>cheat-planes</c> {planes:[{id,areas}]}.</summary>
    [ClientRequest("cheat-planes")]
    static void Planes(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        var planes = ForkPlanes.Known(r.World).Select(id => new { id, areas = ForkPlanes.Areas(r.World, id).Count() }).ToList();
        r.World.Output?.Notify("cheat-planes", r.Player, new { planes }, r.Player);
    }

    /// <summary>{hour: 0–23} and/or {moon: 0–7} (0 new, 4 full: goes on whole days until that phase).</summary>
    [ClientRequest("cheat-time")]
    static void Time(Request r) => Do(r, () =>
    {
        int hour = r.Int("hour", -1), moon = r.Int("moon", -1);
        if (hour is < -1 or > 23 || moon is < -1 or > 7 || hour < 0 && moon < 0) return "bad-value";
        if (moon >= 0)
        {
            int cycle = ForkMoon.Cycle(r.World), days = 0;
            long today = r.World.Clock.DayNumber;
            int PhaseOn(long day) => (ForkMoon.DayOf(r.World, day) * 8 + cycle / 2) / cycle % 8;
            while (days <= cycle && PhaseOn(today + days) != moon) days++;
            if (days > cycle) return "failed";                  // a short cycle that has no such phase
            Pass(r.World, days * 24 * r.World.Clock.HourMs);
        }
        return hour < 0 ? "" : Done(DMActions.SetTime(r.World, Actor(r), hour, 0));
    });

    /// <summary>
    /// {days: 1–365} or {rounds: 1–14400}: the clock goes on, so durations, cooldowns and what counts by the day come due.
    /// Uses that rest gives back are not given back (cheat-restore does that).
    /// </summary>
    [ClientRequest("cheat-wait")]
    static void Wait(Request r) => Do(r, () =>
    {
        int days = r.Int("days"), rounds = r.Int("rounds");
        if (days is < 0 or > 365 || rounds is < 0 or > 14400 || days + rounds == 0) return "bad-value";
        Pass(r.World, days * 24 * r.World.Clock.HourMs + rounds * 6000L);
        return "";
    });

    static void Pass(World w, long ms)
    {
        if (ms <= 0) return;
        var k = w.Clock;
        k.AddMilliseconds(ms);
        Nwnx.NwnxCalendar.Check(w);
        w.SkipTime(ms / 1000.0);
        if (w.Output is not GameServer server) return;
        var message = new TimeMessage { Hour = k.Hour, Minute = k.Minute, Second = k.Second, MinutesPerHour = k.MinutesPerHour, DawnHour = k.DawnHour, DuskHour = k.DuskHour }.Write();
        foreach (var session in server.Sessions) if (session.Area != null) session.Send(message);
    }

    /// <summary>Every item work, graft and rite under way ends now. "none" when there was nothing.</summary>
    [ClientRequest("cheat-craft-finish")]
    static void FinishCrafting(Request r) => Do(r, () =>
    {
        var w = r.World;
        int done = w.System<ItemCreationJobs>().FinishNow();
        foreach (var c in w.AllObjects.OfType<Creature>().Where(c => !c.IsDestroyed).ToList())
        {
            if (ForkGraft.FinishNow(w, c)) done++;
            if (w.System<ForkKoboldRite>().FinishNow(c)) done++;
            if (w.System<ForkDragonRite>().FinishNow(c)) done++;
        }
        return done > 0 ? "" : "none";
    });

    /// <summary>{on}: the player's own crafting costs no gold, experience or blank.</summary>
    [ClientRequest("cheat-freecraft")]
    static void FreeCraft(Request r) => Do(r, () =>
    {
        if (r.Bool("on")) r.Player.Locals.Ints[ItemCrafting.FreeCraftLocal] = 1;
        else r.Player.Locals.Ints.Remove(ItemCrafting.FreeCraftLocal);
        r.Player.Locals.Touch(ItemCrafting.FreeCraftLocal);
        return "";
    });

    /// <summary>The area marks of the environment rules the console may set, and the most each takes.</summary>
    static readonly (string Field, string Local, int Most)[] Marks =
    [
        ("cold", ForkWeatherSystem.ColdLocal, 5), ("heat", ForkWeatherSystem.HeatLocal, 5), ("dust", ForkWeatherSystem.DustLocal, 5),
        ("altitude", ForkWeatherSystem.AltitudeLocal, 3), ("wind", ForkWind.WindLocal, 300), ("lava", Combat.ForkHazards.LavaLocal, 2),
    ];

    /// <summary>
    /// The player's area. {weather}: 0 clear, 1 rain, 2 snow, -1 the area's own again (an interior answers "failed").
    /// {cold, heat, dust, altitude, wind, lava}: sets that mark on the area, 0 takes it off.
    /// </summary>
    [ClientRequest("cheat-weather")]
    static void Weather(Request r) => Do(r, () =>
    {
        if (r.Player.Area is not { } area) return "failed";
        var set = Marks.Where(m => r.Element(m.Field) != null).Select(m => (m.Local, Value: r.Int(m.Field, -1), m.Most)).ToList();
        bool sky = r.Element("weather") != null;
        if (!sky && set.Count == 0 || set.Any(m => m.Value < 0 || m.Value > m.Most) || sky && r.Int("weather", -2) is < -1 or > 2) return "bad-value";
        foreach (var (local, value, _) in set)
        {
            if (value == 0) area.Locals.Ints.Remove(local); else area.Locals.Ints[local] = value;
            area.Locals.Touch(local);
            KeepWeather(area, local, value != 0);
        }
        return sky ? Done(DMActions.SetWeather(r.World, Actor(r), area, r.Int("weather"))) : "";
    });

    /// <summary>
    /// 687: the vehicle marks of the area the player stands in (<c>cheat-areamark {mark?: "water"|"rail", on?}</c>), answered by the
    /// notification <c>cheat-areamark</c> {area, water, rail}; without a mark it only asks. Marking also notes this spot among the
    /// player's known places, so it can be chosen from elsewhere.
    /// </summary>
    [ClientRequest("cheat-areamark")]
    static void AreaMark(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        if (r.Player.Area is not { } area) { Answer(r, "failed"); return; }
        string name = area.DisplayName(r.World.Resources.Talk);
        if (r.Element("mark") != null)
        {
            string? mark = r.Str("mark") switch { "water" => ForkVehicles.WaterMark, "rail" => ForkVehicles.RailMark, _ => null };
            if (mark == null) { Answer(r, "bad-value"); return; }
            if (r.Bool("on"))
            {
                area.Locals.Ints[mark] = 1;
                if (!ForkPlaces.List(r.Player).Any(p => p.Area.Equals(area.ResRef, StringComparison.OrdinalIgnoreCase)))
                    ForkPlaces.Add(r.World, r.Player, name, r.Player.Location);
            }
            else
            {
                area.Locals.Ints.Remove(mark);
                area.Locals.Strings.Remove(mark);
            }
            area.Locals.Touch(mark);
            Answer(r, "");
        }
        bool Has(string mark) => area.Locals.Ints.GetValueOrDefault(mark) != 0 || (area.Locals.Strings.GetValueOrDefault(mark) ?? "").Length > 0;
        r.World.Output?.Notify("cheat-areamark", r.Player, new { area = name, water = Has(ForkVehicles.WaterMark), rail = Has(ForkVehicles.RailMark) }, r.Player);
    }

    /// <summary>Area string: the names cheat-mark has put on the area itself, one a line, for its clear.</summary>
    const string MarkedLocal = "OW_CHEAT_MARKS";
    /// <summary>Area int 1: the console fixed the weather itself, so that taking its wind and dust off lets it change again.</summary>
    const string FixedByCheat = "OW_CHEAT_FIXED";
    const string CircleTag = "OW_CHEAT";
    const float CircleSame = 2f, CircleRadius = 5f;

    // A wind or dust mark of an outdoor area would be blown away by the random weather.
    static void KeepWeather(Area area, string local, bool on)
    {
        if (local != ForkWind.WindLocal && local != ForkWeatherSystem.DustLocal) return;
        if (on && area.Locals.Ints.GetValueOrDefault(ForkRandomWeather.FixedLocal) == 0)
        {
            area.Locals.Ints[ForkRandomWeather.FixedLocal] = 1;
            area.Locals.Ints[FixedByCheat] = 1;
        }
        else if (!on && area.Locals.Ints.ContainsKey(FixedByCheat)
            && !area.Locals.Ints.ContainsKey(ForkWind.WindLocal) && !area.Locals.Ints.ContainsKey(ForkWeatherSystem.DustLocal))
        {
            area.Locals.Ints.Remove(ForkRandomWeather.FixedLocal);
            area.Locals.Ints.Remove(FixedByCheat);
        }
        else return;
        area.Locals.Touch(ForkRandomWeather.FixedLocal);
    }

    static bool Markable(string name) =>
        name.Length is > 0 and <= 64 && !name.Contains(':') && !name.Contains('\n') && name != MarkedLocal && name != FixedByCheat
        && (name.StartsWith("OW_", StringComparison.Ordinal) || name.StartsWith("PRC_", StringComparison.Ordinal)
            || name.StartsWith("ZH_", StringComparison.Ordinal))
        && name != WorldObjects.AreaZones.LocalZones && name != WorldObjects.AreaZones.LocalNext;

    static void Unset(GameObject o, string name)
    {
        o.Locals.Ints.Remove(name);
        o.Locals.Floats.Remove(name);
        o.Locals.Strings.Remove(name);
        o.Locals.Touch(name);
    }

    static IEnumerable<(string Name, object Value)> Values(GameObject o, string prefix) =>
        o.Locals.Ints.Select(x => (x.Key, (object)x.Value))
            .Concat(o.Locals.Floats.Select(x => (x.Key, (object)x.Value)))
            .Concat(o.Locals.Strings.Select(x => (x.Key, (object)x.Value)))
            .Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal) && Markable(x.Key[prefix.Length..]))
            .Select(x => (x.Key[prefix.Length..], x.Item2)).ToList();

    static string CirclePrefix(int id) => "ZONE" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";

    /// <summary>
    /// 687: marks a place to test with (<c>cheat-mark {scope: "area"|"here"|"object"|"module", name, type: "int"|"float"|"string",
    /// value?, radius?, target?}</c>; only OW_, PRC_ and ZH_ names; without a value the mark goes). "here" is a circle around the player
    /// (metres, 5 unless said; one within 2 m of an earlier one is that one). <c>{clear:true}</c> takes off all it put on this area.
    /// Without a name: notification <c>cheat-mark</c> {area, pnp, marks:[{scope, name, value, id, radius, x, y}]}.
    /// </summary>
    [ClientRequest("cheat-mark")]
    static void PlaceMark(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        if (r.Player.Area is not { } area) { Answer(r, "failed"); return; }
        if (r.Bool("clear")) { ClearMarks(r.World, area); Answer(r, ""); return; }
        if (r.Element("name") == null)
        {
            var marks = Values(area, "").Select(v => (object)new { scope = "area", name = v.Name, value = v.Value, id = 0, radius = 0f, x = 0f, y = 0f })
                .Concat(WorldObjects.AreaZones.Zones(area).Where(z => z.Tag == CircleTag).SelectMany(z => Values(area, CirclePrefix(z.Id))
                    .Select(v => (object)new { scope = "here", name = v.Name, value = v.Value, id = z.Id, radius = z.Radius, x = z.X, y = z.Y }))).ToList();
            r.World.Output?.Notify("cheat-mark", r.Player, new { area = area.DisplayName(r.World.Resources.Talk), pnp = Combat.ForkClassRules.Pnp(r.World), marks }, r.Player);
            return;
        }
        Answer(r, SetMark(r, area));
    }

    static string SetMark(Request r, Area area)
    {
        string name = r.Str("name") ?? "", type = r.Str("type") ?? "int", scope = r.Str("scope") ?? "area";
        if (!Markable(name) || type is not ("int" or "float" or "string")) return "bad-value";
        int number = 0;
        float real = 0;
        string text = "";
        bool has = r.Element("value") is { ValueKind: not JsonValueKind.Null };
        if (has)
        {
            var v = r.Element("value")!.Value;
            if (type == "int" && !(v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out number))) return "bad-value";
            if (type == "float" && !(v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out real) && float.IsFinite(real))) return "bad-value";
            if (type == "string") { if (v.ValueKind != JsonValueKind.String) return "bad-value"; text = v.GetString()!; }
        }
        void Put(GameObject o, string key)
        {
            Unset(o, key);
            if (!has) return;
            if (type == "int") o.Locals.Ints[key] = number;
            else if (type == "float") o.Locals.Floats[key] = real;
            else o.Locals.Strings[key] = text;
            o.Locals.Touch(key);
        }
        switch (scope)
        {
            case "area":
                Put(area, name);
                var names = (area.Locals.Strings.GetValueOrDefault(MarkedLocal) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(n => n != name).ToList();
                if (has) names.Add(name);
                area.Locals.Strings[MarkedLocal] = string.Join('\n', names);
                area.Locals.Touch(MarkedLocal);
                KeepWeather(area, name, has);
                return "";
            case "here":
                var at = r.Player.Position;
                var circle = WorldObjects.AreaZones.Zones(area).Where(z => z.Tag == CircleTag && Vector2.Distance(new Vector2(z.X, z.Y), new Vector2(at.X, at.Y)) <= CircleSame)
                    .Select(z => z.Id).FirstOrDefault();
                float radius = r.Element("radius") is { ValueKind: JsonValueKind.Number } m ? m.GetSingle() : 0;
                if (circle == 0)
                {
                    if (!has) return "";
                    circle = WorldObjects.AreaZones.Create(r.World, area, new Vector2(at.X, at.Y), radius > 0 ? radius : CircleRadius, CircleTag);
                }
                else if (radius > 0) WorldObjects.AreaZones.SetRadius(r.World, area, circle, radius);
                if (circle == 0) return "failed";
                Put(area, CirclePrefix(circle) + name);
                return "";
            case "object":
                if (r.Obj<GameObject>("target") is not { } target) return "no-target";
                Put(target, name);
                return "";
            case "module":
                Put(r.World.Module, name);
                return "";
            default:
                return "bad-value";
        }
    }

    static void ClearMarks(World w, Area area)
    {
        foreach (var name in (area.Locals.Strings.GetValueOrDefault(MarkedLocal) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Unset(area, name);
            KeepWeather(area, name, false);
        }
        area.Locals.Strings.Remove(MarkedLocal);
        area.Locals.Touch(MarkedLocal);
        foreach (var z in WorldObjects.AreaZones.Zones(area).Where(z => z.Tag == CircleTag).ToList()) WorldObjects.AreaZones.Remove(w, area, z.Id);
    }

    /// <summary>cheat-effect's states: key, shown name, EFFECT_TYPE_* (empty: made another way), its integers, save (1 Fort, 2 Ref, 3 Will) and SAVING_THROW_TYPE_*.</summary>
    static readonly (string Key, string Name, string Type, int[] Ints, int Save, string Versus)[] TestEffects =
    [
        ("stun", "震慑", "STUNNED", [6], 1, ""), ("paralyze", "麻痹", "PARALYZE", [8], 1, ""), ("sleep", "睡眠", "SLEEP", [9], 3, "MIND_SPELLS"),
        ("fear", "恐惧", "FRIGHTENED", [3], 3, "FEAR"), ("confuse", "混乱", "CONFUSED", [2], 3, "MIND_SPELLS"), ("charm", "魅惑", "CHARMED", [1], 3, "MIND_SPELLS"),
        ("blind", "目盲", "BLINDNESS", [16], 1, ""), ("deaf", "耳聋", "DEAF", [], 1, ""), ("silence", "沉默", "SILENCE", [], 3, ""),
        ("slow", "缓慢", "SLOW", [], 3, ""), ("entangle", "纠缠", "ENTANGLE", [], 2, ""), ("knockdown", "倒地", "KNOCKDOWN", [], 2, ""),
        ("petrify", "石化", "PETRIFY", [15], 1, ""), ("poison", "中毒", "POISON", [0], 1, "POISON"), ("disease", "疾病", "DISEASE", [0], 1, "DISEASE"),
        ("curse", "诅咒", "CURSE", [2, 2, 2, 2, 2, 2], 3, ""), ("negativelevel", "负向等级", "NEGATIVELEVEL", [1, 0], 1, "NEGATIVE"),
        ("abilitydamage", "属性伤害（力量 −4）", "ABILITY_DECREASE", [0, 4], 1, ""), ("fatigue", "疲劳", "", [], 1, ""),
        ("exhausted", "力竭", "", [], 1, ""), ("sicken", "反胃", "", [], 1, ""), ("daze", "晕眩", "DAZED", [5], 3, "MIND_SPELLS"),
    ];

    /// <summary>
    /// 687: puts a state on a creature to test with (<c>cheat-effect {target?, effect, rounds?, save?}</c>; rounds 10 unless said, 0 for
    /// good; <c>cheat-clear</c> takes it off). No saving throw unless <c>save</c> (DC 10 + half the player's level). Without
    /// <c>effect</c> the states are listed: notification <c>cheat-effect</c> {effects:[{key,name}]}.
    /// </summary>
    [ClientRequest("cheat-effect")]
    static void TestEffect(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        if (r.Element("effect") == null)
        {
            r.World.Output?.Notify("cheat-effect", r.Player, new { effects = TestEffects.Select(e => new { key = e.Key, name = e.Name }).ToList() }, r.Player);
            return;
        }
        var row = TestEffects.FirstOrDefault(e => e.Key == r.Str("effect"));
        int rounds = r.Int("rounds", 10);
        if (row.Key == null || rounds < 0) { Answer(r, "bad-value"); return; }
        var who = r.Element("target") == null ? r.Player : r.Obj<Creature>("target");
        if (who == null || who.IsDead) { Answer(r, "no-target"); return; }
        Answer(r, PutTestEffect(r.World, r.Player, who, row, rounds * 6f, r.Bool("save")));
    }

    static string PutTestEffect(World w, Creature by, Creature who, (string Key, string Name, string Type, int[] Ints, int Save, string Versus) row, float seconds, bool save)
    {
        var k = Scripting.EffectConstants.Of(w);
        if (save)
        {
            int versus = row.Versus.Length == 0 ? NwRules.SaveTypeAll : k["SAVING_THROW_TYPE_" + row.Versus];
            int made = CreatureRules.RollSave(w, who, row.Save, 10 + by.TotalLevel / 2, versus, by);
            if (made != CreatureRules.SaveFailed) return made == CreatureRules.SaveImmune ? "immune" : "saved";
        }
        if (row.Key is "fatigue" or "exhausted")
        {
            int before = ForkFatigue.Level(w, who);
            for (int i = row.Key == "fatigue" ? 1 : 2; i > 0; i--)
                if (seconds > 0) ForkFatigue.TireFor(w, who, seconds); else ForkFatigue.Tire(w, who);
            return ForkFatigue.Level(w, who) > before ? "" : "immune";
        }
        int duration = seconds > 0 ? k.Temporary : k.Permanent;
        var effects = w.System<EffectSystem>();
        Effect Make(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = type == "DISEASE" ? k.Supernatural : k.Magical, Creator = by.Id, Tag = TestEffectTag };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        if (row.Key == "sicken")
        {
            foreach (var e in new[] { Make("ATTACK_DECREASE", 2, 0), Make("SAVING_THROW_DECREASE", NwRules.SaveAll, 2, NwRules.SaveTypeAll), Make("SKILL_DECREASE", NwRules.SkillAll, 2) })
                effects.Apply(ForkConditions.MarkEffect(e, ForkConditions.Sickened, 0, 0), duration, who, seconds);
            return ForkConditions.Has(who, ForkConditions.Sickened) ? "" : "immune";
        }
        effects.Apply(Make(row.Type, row.Ints), duration, who, seconds);
        return who.Effects.Any(e => e.Tag == TestEffectTag && e.Type == k["EFFECT_TYPE_" + row.Type]) ? "" : "immune";
    }

    const string TestEffectTag = "OW_CHEAT_EFFECT";

    /// <summary>687: every door and container within 20 m is unlocked and every trap there disarmed (<c>cheat-unlock</c>).</summary>
    [ClientRequest("cheat-unlock")]
    static void Unlock(Request r) => Do(r, () =>
    {
        if (r.Player.Area is not { } area) return "failed";
        foreach (var o in area.Objects.Where(o => !o.IsDestroyed && Vector3.Distance(o.Position, r.Player.Position) <= NearbyRange).ToList())
        {
            if (o is ITrappable { IsTrapped: true }) TrapSystem.Disarm(r.World, o, r.Player);
            if (o is ILockable { IsLocked: true } locked)
            {
                locked.IsLocked = false;
                r.World.MarkChanged(o);
                r.World.RunEvent(o, "OnUnlock", new Scripting.EventContext().Set("UnlockedBy", r.Player.Id));
            }
        }
        return "";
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
