using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// Zones (a fork addition, request 430: Genesis and Create Demiplane "in place"): a round piece of an area a script makes while the
/// game runs, with an edge nobody crosses, a radius that can be set or grow with the calendar (as <see cref="AreaGrowth"/> does for a
/// whole area), and its own local variables that the rules read inside it as they read those of a trigger or of the area:
/// OW_NO_AIR, OW_COLD, OW_HEAT, OW_DIFFICULT, OW_SHELTER, OW_TERRAIN and the rest, wherever the rules ask what a place is marked with
/// (<see cref="ForkTerrain"/>'s Marked and Of, the breath of <see cref="SwimmingSystem"/>, shelter in <see cref="ForkWeatherSystem"/>).
/// A zone's own water (OW_ZONE_WATER, feet) is a water patch (<see cref="ForkWater"/>) kept on its circle.
///
/// The zones are the area's string local OW_ZONES, entries joined with ";", each
/// "id,x,y,radius,open,tag,r0,h0,rate,cap,slow" (metres, tag escaped; r0 above 0 means the radius grows, see <see cref="AreaGrowth"/>:
/// from r0 at game hour h0, rate metres a day to cap, then slow a day), so they are saved with the area. A zone's variables are the area's
/// locals named "ZONE{id}:{name}". The edge is a ring on the walkmesh (<see cref="Walkmesh.Rings"/>) unless the zone is open, so it blocks every
/// way of moving like a wall does, and the pathfinders go round.
///
/// A player inside a zone that sets its own fog, sky, weather or music (OW_ZONE_SUN_FOG ... ) is sent those for himself alone, and the
/// area's own again when he leaves. The clients are told the zones by the notification <c>zones</c>.
/// </summary>
public sealed class AreaZones : IWorldSystem
{
    public const string LocalZones = "OW_ZONES", LocalNext = "OW_ZONE_NEXT", Water = "OW_ZONE_WATER",
        SunFog = "OW_ZONE_SUN_FOG", MoonFog = "OW_ZONE_MOON_FOG", SkyBox = "OW_ZONE_SKYBOX", Weather = "OW_ZONE_WEATHER",
        MusicDay = "OW_ZONE_MUSIC_DAY", MusicNight = "OW_ZONE_MUSIC_NIGHT", MusicBattle = "OW_ZONE_MUSIC_BATTLE", Notice = "zones";
    public const float MinRadius = 1f;
    const float Interval = 1f, Grow = 5f, Tolerance = 0.05f, WaterTolerance = 0.5f;
    const string WaterId = "waterId", WaterRadius = "waterR", WaterFeet = "waterFeet";

    /// <summary>
    /// The zone's own light (request 430 option; ints 0xRRGGBB, string vectors "x,y,z"): the ambient colour (moon and sun), the diffuse colour, the fog colours and the
    /// directions of the sun and the moon. A player who walks in is sent them with a fade; one who walks out gets the area's own back (a direction only when the area set one).
    /// </summary>
    public const string Ambient = "OW_ZONE_AMBIENT", Diffuse = "OW_ZONE_DIFFUSE", SunFogColor = "OW_ZONE_SUN_FOG_COLOR", MoonFogColor = "OW_ZONE_MOON_FOG_COLOR",
        SunDirection = "OW_ZONE_SUN_DIR", MoonDirection = "OW_ZONE_MOON_DIR";
    const float LightFade = 1.5f;

    static readonly string[] EnvKeys = [SunFog, MoonFog, SkyBox, Weather, MusicDay, MusicNight, MusicBattle, Ambient, Diffuse, SunFogColor, MoonFogColor];
    static readonly string[] EnvStrings = [SunDirection, MoonDirection];

    public readonly record struct Zone(int Id, float X, float Y, float Radius, bool Open, string Tag, float R0, int H0, float Rate, float Cap, float Slow)
    {
        public bool Contains(float x, float y) => (x - X) * (x - X) + (y - Y) * (y - Y) <= Radius * Radius;
        public bool Growing => R0 > 0;

        public override string ToString()
        {
            var inv = CultureInfo.InvariantCulture;
            return string.Create(inv, $"{Id},{X:0.###},{Y:0.###},{Radius:0.###},{(Open ? 1 : 0)},{Escape(Tag)},{R0:0.###},{H0},{Rate:0.####},{Cap:0.###},{Slow:0.####}");
        }
    }

    static string Escape(string s) => s.Replace("%", "%25").Replace(",", "%2C").Replace(";", "%3B");
    static string Unescape(string s) => s.Replace("%2C", ",").Replace("%3B", ";").Replace("%25", "%");

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Area, Tuple<string, Zone[]>> Cache = new();

    /// <summary>The zones of an area (what cannot be read is left out).</summary>
    public static Zone[] Zones(Area area)
    {
        string text = area.Locals.Strings.GetValueOrDefault(LocalZones) ?? "";
        if (text.Length == 0) return [];
        if (Cache.TryGetValue(area, out var had) && ReferenceEquals(had.Item1, text)) return had.Item2;
        var inv = CultureInfo.InvariantCulture;
        var list = new List<Zone>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = entry.Split(',');
            if (f.Length != 11 || !int.TryParse(f[0], out int id) || !int.TryParse(f[4], out int open) || !int.TryParse(f[7], out int h0)) continue;
            var n = new float[7];
            bool ok = true;
            foreach (var (i, at) in new[] { (1, 0), (2, 1), (3, 2), (6, 3), (8, 4), (9, 5), (10, 6) })
                ok &= float.TryParse(f[i], NumberStyles.Float, inv, out n[at]) && float.IsFinite(n[at]);
            if (ok) list.Add(new Zone(id, n[0], n[1], n[2], open != 0, Unescape(f[5]), n[3], h0, n[4], n[5], n[6]));
        }
        var zones = list.ToArray();
        Cache.AddOrUpdate(area, Tuple.Create(text, zones));
        return zones;
    }

    /// <summary>Whether the area has any zone (cheap, for the rules that ask all the time).</summary>
    public static bool Any(Area area) => area.Locals.Strings.TryGetValue(LocalZones, out var t) && t.Length > 0;

    public static Zone? Find(Area area, int id) => Zones(area) is var all && Array.FindIndex(all, z => z.Id == id) is var i && i >= 0 ? all[i] : null;

    static void Write(World w, Area area, IEnumerable<Zone> zones, bool announce = true)
    {
        string text = string.Join(';', zones.Select(z => z.ToString()));
        if (text.Length == 0) area.Locals.Strings.Remove(LocalZones); else area.Locals.Strings[LocalZones] = text;
        area.Locals.Touch(LocalZones);
        Settle(w, area);
        if (announce) Announce(w, area);
    }

    static string Key(int id, string name) => "ZONE" + id.ToString(CultureInfo.InvariantCulture) + ":" + name;

    // ---------------------------------------------------------------- making, changing and removing

    /// <summary>Makes a zone: a circle of the radius (at least <see cref="MinRadius"/>, and no more than reaches the nearest side of the area); its number.</summary>
    public static int Create(World w, Area area, Vector2 centre, float radius, string tag)
    {
        if (!float.IsFinite(radius) || !float.IsFinite(centre.X) || !float.IsFinite(centre.Y) || radius <= 0) return 0;
        var now = Zones(area);
        int id = Math.Max(area.Locals.Ints.GetValueOrDefault(LocalNext), now.Length == 0 ? 0 : now.Max(z => z.Id)) + 1;
        area.Locals.Ints[LocalNext] = id;
        area.Locals.Touch(LocalNext);
        Write(w, area, now.Append(new Zone(id, centre.X, centre.Y, Fit(area, centre, radius), false, tag ?? "", 0, 0, 0, 0, 0)));
        return id;
    }

    static float Fit(Area area, Vector2 c, float radius)
    {
        float room = AreaGrowth.Room(area, c);
        return Math.Max(MinRadius, room > 0 ? Math.Min(radius, room) : radius);
    }

    static bool Change(World w, Area area, int id, Func<Zone, Zone> change)
    {
        var now = Zones(area);
        int at = Array.FindIndex(now, z => z.Id == id);
        if (at < 0) return false;
        var next = now.ToArray();
        next[at] = change(now[at]);
        Write(w, area, next);
        return true;
    }

    /// <summary>Sets the radius for good (any growth stops); false when there is no such zone.</summary>
    public static bool SetRadius(World w, Area area, int id, float radius) =>
        float.IsFinite(radius) && radius > 0 && Change(w, area, id, z => z with { Radius = Fit(area, new Vector2(z.X, z.Y), radius), R0 = 0, Rate = 0, Cap = 0, Slow = 0 });

    /// <summary>Starts growth by the calendar from <paramref name="from"/> metres now: <paramref name="perDay"/> a day to <paramref name="cap"/>, then <paramref name="slow"/> a day. A start of 0 or less ends growth and keeps the radius.</summary>
    public static bool StartGrowth(World w, Area area, int id, float from, float perDay, float cap, float slow) =>
        Change(w, area, id, z => from > 0 && float.IsFinite(from + perDay + cap + slow)
            ? z with { Radius = Fit(area, new Vector2(z.X, z.Y), from), R0 = Fit(area, new Vector2(z.X, z.Y), from), H0 = Hours(w), Rate = Math.Max(0, perDay), Cap = Math.Max(from, cap), Slow = Math.Max(0, slow) }
            : z with { R0 = 0, Rate = 0, Cap = 0, Slow = 0 });

    /// <summary>Raises what the growth grows to (casting again); false when the zone isn't growing.</summary>
    public static bool ExtendGrowth(World w, Area area, int id, float metres)
    {
        if (Find(area, id) is not { Growing: true } z) return false;
        float now = RadiusNow(w, area, z);
        return Change(w, area, id, q => q with { Radius = now, R0 = now, H0 = Hours(w), Cap = Math.Max(now, q.Cap) + Math.Max(0, metres) });
    }

    /// <summary>Opens or closes the edge: while open anybody crosses.</summary>
    public static bool SetOpen(World w, Area area, int id, bool open) => Change(w, area, id, z => z with { Open = open });

    /// <summary>Takes a zone away with its variables (and the water it made); false when there is none.</summary>
    public static bool Remove(World w, Area area, int id)
    {
        var now = Zones(area);
        if (now.All(z => z.Id != id)) return false;
        DropWater(w, area, id);
        string prefix = Key(id, "");
        Forget(area.Locals.Ints, area, prefix);
        Forget(area.Locals.Floats, area, prefix);
        Forget(area.Locals.Strings, area, prefix);
        Write(w, area, now.Where(z => z.Id != id));
        return true;
    }

    static void Forget<T>(Dictionary<string, T> d, Area area, string prefix)
    {
        foreach (var k in d.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) { d.Remove(k); area.Locals.Touch(k); }
    }

    static int Hours(World w) => (int)Math.Min(int.MaxValue, w.Clock.TotalHours);

    /// <summary>The radius the zone has now by its calendar (the radius it was set to when it doesn't grow).</summary>
    public static float RadiusNow(World w, Area area, Zone z)
    {
        if (!z.Growing) return z.Radius;
        float days = Math.Max(0, w.Clock.TotalHours - z.H0) / 24f;
        return Fit(area, new Vector2(z.X, z.Y), AreaGrowth.RadiusAfter(z.R0, z.Rate, z.Cap, z.Slow, days));
    }

    // ---------------------------------------------------------------- asking

    /// <summary>The zone a point is in (the smallest of those it is in), 0 for none.</summary>
    public static int At(Area area, float x, float y)
    {
        int best = 0;
        float small = float.MaxValue;
        foreach (var z in Zones(area))
            if (z.Contains(x, y) && z.Radius < small) { best = z.Id; small = z.Radius; }
        return best;
    }

    /// <summary>The zone an object stands in, 0 for none (also for one that is in no area).</summary>
    public static int Of(GameObject o) => o.Area is { } area && Any(area) ? At(area, o.Position.X, o.Position.Y) : 0;

    /// <summary>The number of the zone with that tag, the index-th one (0 for none; an empty tag takes the first zone).</summary>
    public static int Named(Area area, string tag, int index = 0)
    {
        var all = Zones(area).Where(z => tag.Length == 0 || z.Tag == tag).ToArray();
        return index >= 0 && index < all.Length ? all[index].Id : 0;
    }

    /// <summary>
    /// What the zones at a place mark it with: raises <paramref name="high"/> to the highest of their local ints of that name and lowers
    /// <paramref name="low"/> to the lowest (below zero: a shelter). For the rules that ask what a place is marked with, as they ask a trigger.
    /// </summary>
    internal static void Mark(Area area, Vector3 at, string local, ref int high, ref int low)
    {
        if (!Any(area)) return;
        foreach (var z in Zones(area))
        {
            if (!z.Contains(at.X, at.Y)) continue;
            int here = area.Locals.Ints.GetValueOrDefault(Key(z.Id, local));
            if (here == 0) continue;
            high = Math.Max(high, here);
            low = Math.Min(low, here);
        }
    }

    /// <summary>The kind of land (a string local OW_TERRAIN) a zone at the place gives, else null.</summary>
    internal static string? Text(Area area, Vector3 at, string local)
    {
        if (!Any(area)) return null;
        foreach (var z in Zones(area).OrderBy(z => z.Radius))
            if (z.Contains(at.X, at.Y) && area.Locals.Strings.GetValueOrDefault(Key(z.Id, local)) is { Length: > 0 } s) return s;
        return null;
    }

    /// <summary>Whether any zone of the area has that local int set.</summary>
    public static bool Marks(Area area, string local) => Any(area) && Zones(area).Any(z => area.Locals.Ints.GetValueOrDefault(Key(z.Id, local)) != 0);

    public static void SetInt(Area area, int id, string name, int value) => Set(area.Locals.Ints, area, Key(id, name), value);
    public static void SetFloat(Area area, int id, string name, float value) => Set(area.Locals.Floats, area, Key(id, name), value);
    public static void SetString(Area area, int id, string name, string value) => Set(area.Locals.Strings, area, Key(id, name), value);
    public static int GetInt(Area area, int id, string name) => area.Locals.Ints.GetValueOrDefault(Key(id, name));
    public static float GetFloat(Area area, int id, string name) => area.Locals.Floats.GetValueOrDefault(Key(id, name));
    public static string GetString(Area area, int id, string name) => area.Locals.Strings.GetValueOrDefault(Key(id, name)) ?? "";

    static void Set<T>(Dictionary<string, T> d, Area area, string key, T value)
    {
        if (EqualityComparer<T>.Default.Equals(value, default!) || value is string { Length: 0 }) d.Remove(key); else d[key] = value;
        area.Locals.Touch(key);
    }

    // ---------------------------------------------------------------- keeping the world in step with the zones

    /// <summary>Puts the zones' edges on the walkmesh, moves who stands in an edge, and keeps each zone's water.</summary>
    static void Settle(World w, Area area)
    {
        var rings = Zones(area).Where(z => !z.Open).Select(z => (z.X, z.Y, z.Radius)).ToArray();
        if (!area.Walkmesh.Rings.SequenceEqual(rings))
        {
            area.Walkmesh.Rings = rings;
            area.ResetPathfinders();
        }
        foreach (var z in Zones(area)) KeepWater(w, area, z);
        if (rings.Length > 0) Unstick(w, area, rings);
    }

    /// <summary>Whoever stands in the wall of an edge is put on the side it was nearer.</summary>
    static void Unstick(World w, Area area, (float X, float Y, float Radius)[] rings)
    {
        foreach (var c in area.Objects.OfType<Creature>())
            foreach (var r in rings)
            {
                float dx = c.Position.X - r.X, dy = c.Position.Y - r.Y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (MathF.Abs(d - r.Radius) > Walkmesh.RingHalfWidth + 0.02f) continue;
                float to = d < r.Radius ? r.Radius - Walkmesh.RingHalfWidth - 0.1f : r.Radius + Walkmesh.RingHalfWidth + 0.1f;
                float k = d < 1e-4f ? 0 : to / d;
                float x = d < 1e-4f ? r.X + to : r.X + dx * k, y = d < 1e-4f ? r.Y : r.Y + dy * k;
                if (CreatureRules.GroundFor(w, c).GroundHeight(x, y, c.Position.Z, 2f) is { } z) c.Position = new Vector3(x, y, z);
                break;
            }
    }

    static void KeepWater(World w, Area area, Zone z)
    {
        float feet = GetFloat(area, z.Id, Water);
        int id = GetInt(area, z.Id, WaterId);
        float had = GetFloat(area, z.Id, WaterRadius), hadFeet = GetFloat(area, z.Id, WaterFeet);
        bool current = id > 0 && ForkWater.Patches(area).Any(p => p.Id == id);
        if (current && Math.Abs(hadFeet - feet) < 0.01f && Math.Abs(had - z.Radius) < WaterTolerance) return;
        if (!current && feet == 0) { if (id > 0) SetInt(area, z.Id, WaterId, 0); return; }
        if (current) ForkWater.Remove(w, area, id);
        int made = feet == 0 ? 0 : ForkWater.Add(w, area, new Vector2(z.X, z.Y), z.Radius, feet);
        SetInt(area, z.Id, WaterId, made);
        SetFloat(area, z.Id, WaterRadius, made > 0 ? z.Radius : 0);
        SetFloat(area, z.Id, WaterFeet, made > 0 ? feet : 0);
    }

    static void DropWater(World w, Area area, int zone)
    {
        int id = GetInt(area, zone, WaterId);
        if (id > 0) ForkWater.Remove(w, area, id);
    }

    // ---------------------------------------------------------------- telling the clients

    /// <summary>
    /// The payload of <c>zones</c>: <c>zones</c> is a list of <c>{id, tag, x, y, radius, open, rate (metres a day while it grows, else 0),
    /// cap, ints, floats, strings}</c> (metres; the zone's own variables named OW_*, which the client reads for how to draw the inside).
    /// </summary>
    public static object Data(World w, Area area) => new
    {
        zones = Zones(area).Select(z => (object)new
        {
            id = z.Id, tag = z.Tag, x = z.X, y = z.Y, radius = z.Radius, open = z.Open,
            rate = z.Growing && z.Radius < z.Cap ? z.Rate : z.Growing ? z.Slow : 0f, cap = z.Growing ? z.Cap : z.Radius,
            ints = Named(area.Locals.Ints, z.Id), floats = Named(area.Locals.Floats, z.Id), strings = Named(area.Locals.Strings, z.Id),
        }).ToList(),
    };

    static Dictionary<string, T> Named<T>(Dictionary<string, T> all, int id)
    {
        string prefix = Key(id, "OW_");
        return all.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(p => p.Key[(prefix.Length - 3)..], p => p.Value);
    }

    /// <summary>A zone's variable changed: the water it keeps, and the clients are told.</summary>
    public static void Changed(World w, Area area) { Settle(w, area); Announce(w, area); }

    public static void Announce(World w, Area area, Creature? to = null) => w.Output?.Notify(Notice, area, Data(w, area), to);

    /// <summary>On arrival: the zones of the area, when it has any.</summary>
    public static void SendTo(World w, Creature pc, Area area)
    {
        if (Any(area)) Announce(w, area, pc);
    }

    // ---------------------------------------------------------------- the clock

    readonly World _world;
    float _wait = Interval, _grow = Grow;
    readonly Dictionary<uint, (uint Area, int Zone)> _seen = new();

    public AreaZones(World world) { _world = world; }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        float passed = _wait;
        _wait = 0;
        bool growStep = (_grow += passed) >= Grow;
        if (growStep) _grow = 0;
        bool anyZones = false;
        foreach (var area in _world.Areas)
        {
            bool has = Any(area);
            anyZones |= has;
            if (!has)
            {
                if (area.Walkmesh.Rings.Count > 0) { area.Walkmesh.Rings = []; area.ResetPathfinders(); }
                continue;
            }
            if (growStep) Regrow(area);
            else if (!area.Walkmesh.Rings.SequenceEqual(Zones(area).Where(z => !z.Open).Select(z => (z.X, z.Y, z.Radius)))) Settle(_world, area);   // a loaded save
        }
        if (anyZones || _seen.Count > 0) Environments();
    }

    void Regrow(Area area)
    {
        var now = Zones(area);
        var next = now.Select(z => RadiusNow(_world, area, z) is var r && Math.Abs(r - z.Radius) >= Tolerance ? z with { Radius = r } : z).ToArray();
        if (next.SequenceEqual(now)) { Settle(_world, area); return; }
        Write(_world, area, next);
    }

    // What a player inside a zone sees and hears of its own: fog, sky, weather, music.
    void Environments()
    {
        foreach (var pc in _world.AllObjects.OfType<Creature>().Where(c => c.IsPC && c.Area != null).ToList())
        {
            var area = pc.Area!;
            int now = Any(area) ? EnvironmentZone(area, pc.Position) : 0;
            _seen.TryGetValue(pc.Id, out var was);
            if (was.Area != area.Id) was = (area.Id, 0);        // arriving: the area's own is what he was sent
            if (was.Zone != now) Switch(pc, area, was.Zone, now);
            if (now != 0 || was.Zone != 0 || _seen.ContainsKey(pc.Id)) _seen[pc.Id] = (area.Id, now);
        }
        foreach (var id in _seen.Keys.Where(id => _world.Get<Creature>(id) is not { IsPC: true }).ToList()) _seen.Remove(id);
    }

    static bool HasEnvironment(Area area, int id) => EnvKeys.Any(k => area.Locals.Ints.ContainsKey(Key(id, k))) || EnvStrings.Any(k => area.Locals.Strings.ContainsKey(Key(id, k)));

    static int EnvironmentZone(Area area, Vector3 at)
    {
        int best = 0;
        float small = float.MaxValue;
        foreach (var z in Zones(area))
            if (z.Contains(at.X, at.Y) && z.Radius < small && HasEnvironment(area, z.Id)) { best = z.Id; small = z.Radius; }
        return best;
    }

    static uint SwapRedBlue(uint c) => ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF);

    static Vector3? ParseVector(string? text)
    {
        var p = (text ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 3 && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
            && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ? new Vector3(x, y, z) : null;
    }

    // The light and fog colours and the light directions a zone sets for who stands in it.
    void LightSwitch(Creature pc, Area area, int was, int now)
    {
        if (_world.Output is not { } output) return;
        bool Set(int zone, string key) => zone != 0 && area.Locals.Ints.ContainsKey(Key(zone, key));
        bool SetText(int zone, string key) => zone != 0 && area.Locals.Strings.ContainsKey(Key(zone, key));
        bool Changed(int zone, params string[] keys) => zone != 0 && (Find(area, zone) == null || keys.Any(k => Set(zone, k)));
        uint Pick(string key, string own) => now != 0 && area.Locals.Ints.TryGetValue(Key(now, key), out int v) ? (uint)v & 0xFFFFFF : SwapRedBlue((uint)area.Are.GetInt(own)) & 0xFFFFFF;
        foreach (var (type, key, own) in new[] { (0, Ambient, "MoonAmbientColor"), (1, Diffuse, "MoonDiffuseColor"), (2, Ambient, "SunAmbientColor"), (3, Diffuse, "SunDiffuseColor") })
            if (Set(now, key) || (was != 0 && Changed(was, key)))
                output.Notify("area-light-color", area, new { colorType = type, color = Pick(key, own), fadeTime = LightFade }, pc);
        foreach (var (type, key, own) in new[] { (1, SunFogColor, "SunFogColor"), (2, MoonFogColor, "MoonFogColor") })
            if (Set(now, key) || (was != 0 && Changed(was, key)))
                output.Notify("fog-color", area, new { fogType = type, color = Pick(key, own), fadeTime = LightFade }, pc);
        var env = AreaSettings.Of(_world, area);
        foreach (var (type, key) in new[] { (1, SunDirection), (0, MoonDirection) })
        {
            bool here = SetText(now, key);
            if (!here && !(was != 0 && (Find(area, was) == null || SetText(was, key)))) continue;
            Vector3? to = here ? ParseVector(area.Locals.Strings[Key(now, key)])
                : type == 1 ? (env.SunDirectionSet ? env.SunDirection : null) : (env.MoonDirectionSet ? env.MoonDirection : null);
            if (to is { } d) output.Notify("area-light-direction", area, new { type, direction = new[] { d.X, d.Y, d.Z }, fade = LightFade }, pc);
        }
    }

    void Switch(Creature pc, Area area, int was, int now)
    {
        if (_world.Output is not { } output) return;
        var env = AreaSettings.Of(_world, area);
        bool Has(int zone, params string[] keys) => zone != 0 && keys.Any(k => area.Locals.Ints.ContainsKey(Key(zone, k)));
        // a zone that is gone left everything it may have set
        bool Left(params string[] keys) => was != 0 && (Find(area, was) == null || Has(was, keys));
        int Pick(string key, int own) => now != 0 && area.Locals.Ints.TryGetValue(Key(now, key), out int v) ? v : own;

        LightSwitch(pc, area, was, now);
        if (Has(now, SunFog, MoonFog) || Left(SunFog, MoonFog))
            output.Notify("area-fog", area, new { sun = Pick(SunFog, env.SunFog), moon = Pick(MoonFog, env.MoonFog) }, pc);
        if (Has(now, SkyBox) || Left(SkyBox))
            output.Notify("area-skybox", area, new { skybox = Pick(SkyBox, env.SkyBox) }, pc);
        if (Has(now, Weather) || Left(Weather))
            output.Notify("weather", area, new { weather = area.IsInterior ? 0 : Pick(Weather, WeatherSystem.Current(area, env)), lightning = env.ChanceLightning }, pc);
        if (Has(now, MusicDay, MusicNight, MusicBattle) || Left(MusicDay, MusicNight, MusicBattle))
            output.Notify("area-audio", area, new
            {
                musicDay = Pick(MusicDay, env.MusicDay), musicNight = Pick(MusicNight, env.MusicNight), musicBattle = Pick(MusicBattle, env.MusicBattle),
                musicDelay = env.MusicDelay, musicPlaying = env.MusicPlaying, battlePlaying = env.BattlePlaying,
                ambientDay = env.AmbientDay, ambientNight = env.AmbientNight, ambientDayVolume = env.AmbientDayVolume,
                ambientNightVolume = env.AmbientNightVolume, ambientPlaying = env.AmbientPlaying,
            }, pc);
    }
}
