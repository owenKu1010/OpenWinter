using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Skills;

/// <summary>
/// What a tracking check is made against (Player's Handbook, Track; Dungeon Master's Guide, Scent): the ground, how many
/// creatures, the largest one's size (1 fine to 9 colossal, 5 medium), the age, the weather since and what can be seen.
/// </summary>
public readonly record struct TrailConditions(int Ground, int Count = 1, int Size = ForkTrails.Medium, double Hours = 0, double RainHours = 0,
    bool FreshSnow = false, bool Hidden = false, int Visibility = 0, bool Scent = false, bool FalseScent = false)
{
    public int Dc => (Scent ? FalseScent ? 20 : 10 : Ground)
        - Count / 3
        + Size switch { 1 => 8, 2 => 4, 3 => 2, 4 => 1, 6 => -1, 7 => -2, 8 => -4, 9 => -8, _ => 0 }
        + (Scent ? 2 * (int)Hours : (int)(Hours / 24))
        + (int)RainHours
        + (FreshSnow ? 10 : 0)
        + (Hidden ? 5 : 0)
        + (Scent ? 0 : Visibility);
}

/// <summary>
/// Trails (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off): creatures that walk leave prints,
/// and Survival finds and follows them. Nothing is left in flight, underground (burrowing), by the incorporeal, by a creature with
/// Trackless Step in a natural area, nor by one under <see cref="NoTrace"/>. A creature that moves in stealth mode (half speed)
/// hides its trail. Saved games keep them; the oldest are dropped when there are too many.
/// </summary>
public sealed class ForkTrails : IWorldSystem
{
    public const int Medium = 5;
    /// <summary>On a creature (local int, or the tag of an effect): it leaves neither footprints nor scent (pass without trace).</summary>
    public const string NoTrace = "OW_NO_TRACE";
    /// <summary>On a trigger or area: the ground's DC for tracking (5 very soft, 10 soft, 15 firm, 20 hard).</summary>
    public const string GroundLocal = "OW_TRACK_GROUND";
    /// <summary>On a trigger or area: fog (poor visibility).</summary>
    public const string FogLocal = "OW_TRACK_FOG";
    /// <summary>On an area: 1 its nights are moonless or overcast.</summary>
    public const string MoonlessLocal = "OW_MOONLESS";
    /// <summary>On a trigger or area: a false powerful odour covers other scents.</summary>
    public const string FalseOdourLocal = "OW_FALSE_ODOUR";
    /// <summary>On an area: 1 it is another plane (Knowledge (the planes) helps with Survival there).</summary>
    public const string PlaneLocal = "OW_PLANE";
    /// <summary>On a creature: its size for tracking, 1 fine to 9 colossal (the game itself has only tiny to huge).</summary>
    public const string SizeLocal = "OW_TRACK_SIZE";
    public const int FeatTrack = 2569, FeatSwiftTracker = 5254, RangerClass = 7, SwiftTrackerLevel = 8;

    const float Stride = 3f, Reach = 4f, BacktrackReach = 2f, HintEvery = 10f, CrossReach = 2f, GroupReach = 10f, Mile = 1609.344f, SearchRange = 60f, MovedWhileSearching = 0.5f;
    const double Round = 6;
    const int PerCreature = 600, PerArea = 6000, Everywhere = 40000, AheadLimit = 10, SynergyRanks = 5;
    // Each strides 3 m apart, 600 are more than a mile of trail.
    /// <summary>On a creature, by area: the seconds of searching a failed try there still asks for.</summary>
    const string RetryLocal = "OW_TRACK_AGAIN";

    public sealed class Print
    {
        public required Vector3 At;
        public required long Time;
        public required uint Creature;
        public required string Name;
        public required int Size, Faction, Race;
        public FoeKind Kinds;
        public required bool Hidden, Water, InSnow;
        public required double Rain, Snow;
        /// <summary>Where the creature went when it left the area here.</summary>
        public Area? LeftTo;
    }

    sealed class Ground
    {
        public readonly List<Print> Prints = new();
        public readonly Dictionary<uint, Print> Last = new();
        public readonly Dictionary<uint, int> Counts = new();
        public double Rain, Snow;      // milliseconds of it so far
        public long Seen = -1;
        public int Weather;
    }

    /// <summary>A trail someone is following.</summary>
    public sealed class Following
    {
        public required uint Lead;
        public required HashSet<uint> Quarry;
        public required string Name;
        public required Area Area;
        public required Print At;
        public bool Scent;
        public int Dc;
        internal float Distance, SinceHint;
        internal int Pace;
        internal bool Doubled;
        internal string Toward = "";
        internal readonly HashSet<uint> Crossed = new();
    }

    sealed record Search(int Skill, double Until, Area Area, Vector3 At, bool Long);

    sealed record Found(Print Nearest, HashSet<uint> Quarry, TrailConditions Conditions)
    {
        public int Dc => Conditions.Dc;
    }

    readonly World _world;
    readonly Dictionary<Area, Ground> _areas = new();
    readonly Dictionary<uint, Search> _searches = new();
    readonly Dictionary<uint, Following> _following = new();
    double _nextWeather;

    public int Order => 31; // after the weather

    public ForkTrails(World world)
    {
        _world = world;
        world.CreatureMoved += Moved;
        world.CreatureLeftArea += Left;
        world.ObjectRemoved += o =>
        {
            if (o is Area a) _areas.Remove(a);
        };
    }

    bool On => ForkRaceGaps.Tabletop(_world);

    public Following? FollowedBy(Creature c) => _following.GetValueOrDefault(c.Id);

    public bool IsSearching(Creature c) => _searches.ContainsKey(c.Id);

    /// <summary>The seconds of searching left, or 0.</summary>
    public double SearchLeft(Creature c) => _searches.TryGetValue(c.Id, out var s) ? Math.Max(0, s.Until - _world.RuleTime) : 0;

    public IReadOnlyList<Print> Prints(Area area) => _areas.TryGetValue(area, out var g) ? g.Prints : Array.Empty<Print>();

    // ------------------------------------------------------------------ leaving a trail

    /// <summary>A creature walked from a place to where it is now.</summary>
    public void Moved(Creature c, Vector3 before)
    {
        if (!On) return;
        Mark(c, Stride);
        if (_following.TryGetValue(c.Id, out var follow)) Follow(c, follow, Vector3.Distance(before, c.Position));
    }

    /// <summary>Leaves a print where the creature stands, if it leaves any and its last one is far enough.</summary>
    public Print? Mark(Creature c, float apart = 0)
    {
        if (c.Area is not { } area || !On || !LeavesTrail(c, area)) return null;
        var g = Of(area);
        if (g.Last.TryGetValue(c.Id, out var last) && last.LeftTo == null && Vector3.DistanceSquared(last.At, c.Position) < apart * apart) return null;
        Weigh(area, g);
        var p = new Print
        {
            At = c.Position, Time = _world.Clock.TotalMs, Creature = c.Id, Name = Skills.NameOf(c), Size = SizeOf(c), Faction = c.Faction, Race = c.Race, Kinds = ForkFavoredEnemy.KindsOf(_world, c),
            Hidden = c.StealthMode, Water = CreatureRules.IsSwimming(_world, c) || ForkTerrain.Of(_world, area, c.Position) == Terrain.Aquatic,
            InSnow = g.Weather == 2, Rain = g.Rain, Snow = g.Snow,
        };
        g.Prints.Add(p);
        g.Last[c.Id] = p;
        int count = g.Counts[c.Id] = g.Counts.GetValueOrDefault(c.Id) + 1;
        if (count > PerCreature) Drop(g, g.Prints.FindIndex(x => x.Creature == c.Id));
        if (g.Prints.Count > PerArea) Drop(g, 0);
        return p;
    }

    static void Drop(Ground g, int i)
    {
        if (i < 0) return;
        var p = g.Prints[i];
        g.Prints.RemoveAt(i);
        if (--g.Counts[p.Creature] <= 0) { g.Counts.Remove(p.Creature); g.Last.Remove(p.Creature); }
    }

    void Left(Creature c, Area from)
    {
        if (On && _areas.TryGetValue(from, out var g) && g.Last.TryGetValue(c.Id, out var last)) last.LeftTo = _world.Whereabouts(c).Area;
    }

    /// <summary>Whether the creature leaves a trail where it is.</summary>
    public bool LeavesTrail(Creature c, Area area)
    {
        if (c.IsDead || ForkFlight.IsAloft(c) || CreatureRules.IsFlying(c) || CreatureRules.IsBurrowing(c)) return false;
        if (c.Locals.Ints.GetValueOrDefault(NoTrace) != 0 || c.Locals.Ints.GetValueOrDefault("X2_L_IS_INCORPOREAL") != 0) return false;
        if (c.Effects.Any(e => e.Tag == NoTrace)) return false;
        return !(area.IsNatural && CreatureRules.HasFeat(_world, c, SkillIds.FeatTracklessStep, ignoreUses: true));
    }

    /// <summary>1 fine to 9 colossal.</summary>
    public static int SizeOf(Creature c)
    {
        int set = c.Locals.Ints.GetValueOrDefault(SizeLocal);
        if (set is >= 1 and <= 9) return set;
        return c.Size >= SkillIds.SizeTiny ? Math.Min(9, c.Size - SkillIds.SizeTiny + 3) : Medium;
    }

    Ground Of(Area area)
    {
        if (!_areas.TryGetValue(area, out var g)) _areas[area] = g = new Ground();
        return g;
    }

    /// <summary>Counts the rain and snow since the area was last looked at (what fell then, for as long as the calendar moved).</summary>
    void Weigh(Area area, Ground g)
    {
        long now = _world.Clock.TotalMs;
        if (g.Seen >= 0 && now > g.Seen)
        {
            if (g.Weather == 1) g.Rain += now - g.Seen;
            else if (g.Weather == 2) g.Snow += now - g.Seen;
        }
        g.Seen = now;
        g.Weather = WeatherSystem.Current(area, AreaSettings.Of(_world, area));
    }

    public void Step(float dt)
    {
        if (!On) return;
        foreach (var (id, s) in _searches.ToArray())
        {
            if (_world.Get(id) is not Creature c || c.IsDead) { _searches.Remove(id); continue; }
            // The long search after a failure is a search of the surroundings, so it may walk about there.
            if (c.Area != s.Area || Vector3.Distance(c.Position, s.At) > (s.Long ? SearchRange : MovedWhileSearching))
            {
                _searches.Remove(id);
                if (s.Long) Wait(c, s.Area, (int)Math.Ceiling(s.Until - _world.RuleTime));
                Tell(c, "You stop searching for tracks.");
            }
            else if (_world.RuleTime >= s.Until)
            {
                _searches.Remove(id);
                if (s.Long) Wait(c, s.Area, 0);
                Resolve(c, s.Skill);
            }
        }
        if (_world.Time < _nextWeather) return;
        _nextWeather = _world.Time + 1;
        foreach (var (area, g) in _areas) Weigh(area, g);
        for (int over = _areas.Values.Sum(g => g.Prints.Count) - Everywhere; over > 0; over--) Drop(_areas.Values.MaxBy(g => g.Prints.Count)!, 0);
        foreach (uint id in _following.Keys.ToArray())
            if (_world.Get(id) is not Creature) _following.Remove(id);
    }

    // ------------------------------------------------------------------ finding one

    /// <summary>The Track feat: rangers have it from 1st level, the PRC's feat counts, and so does any feat whose feat.2da
    /// ForkTrack column is 1 (request 416 item 4: the wolf totem barbarian's Track at 5th level).</summary>
    public bool HasTrack(Creature c) => UrbanFeats(_world).Any(f => CreatureRules.HasFeat(_world, c, f, ignoreUses: true))
        // Request 614: urban tracking takes the place of Track (Unearthed Arcana, urban ranger): it works in a city and only there.
        ? c.Area != null && ForkTerrain.Of(_world, c.Area, c.Position) == Terrain.City
        : c.Classes.Any(x => x.Class == RangerClass && x.Level > 0) || CreatureRules.HasFeat(_world, c, FeatTrack, ignoreUses: true)
            || TrackFeats(_world).Any(f => CreatureRules.HasFeat(_world, c, f, ignoreUses: true));

    /// <summary>The feats that are urban tracking (feat.2da ForkTrack 2).</summary>
    public static int[] UrbanFeats(World w)
    {
        var t = w.Resources.TwoDA("feat");
        return UrbanCache.GetValue(t, d => d.Columns.Any(x => x.Equals(TrackColumn, StringComparison.OrdinalIgnoreCase))
            ? Enumerable.Range(0, d.RowCount).Where(r => d.GetInt(r, TrackColumn, 0) == 2).ToArray()
            : Array.Empty<int>());
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, int[]> UrbanCache = new();

    /// <summary>feat.2da column: 1 the feat counts as Track.</summary>
    public const string TrackColumn = "ForkTrack";

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, int[]> TrackCache = new();

    /// <summary>The feats that count as Track (feat.2da ForkTrack 1), besides the PRC's own.</summary>
    public static int[] TrackFeats(World w)
    {
        var t = w.Resources.TwoDA("feat");
        return TrackCache.GetValue(t, d => d.Columns.Any(x => x.Equals(TrackColumn, StringComparison.OrdinalIgnoreCase))
            ? Enumerable.Range(0, d.RowCount).Where(r => r != FeatTrack && d.GetInt(r, TrackColumn, 0) == 1).ToArray()
            : Array.Empty<int>());
    }

    /// <summary>Swift Tracker: an 8th level ranger, or the PRC's feat.</summary>
    public bool HasSwiftTracker(Creature c) =>
        c.Classes.Any(x => x.Class == RangerClass && x.Level >= SwiftTrackerLevel) || CreatureRules.HasFeat(_world, c, FeatSwiftTracker, ignoreUses: true);

    /// <summary>Starts looking for tracks; it takes a full round, standing still, and after a failure an hour (ten minutes indoors).</summary>
    public bool Begin(Creature c, int skill)
    {
        if (c.Area is not { } area || _searches.ContainsKey(c.Id)) return false;
        int left = Math.Min(c.Locals.Ints.GetValueOrDefault($"{RetryLocal}_{area.ResRef}"), RetrySeconds(area));
        _searches[c.Id] = new Search(skill, _world.RuleTime + Math.Max(Round, left), area, c.Position, left > 0);
        Tell(c, left > 0 ? "You search this area again; after a failure it takes far longer. Don't go far." : "You search the ground for tracks.");
        return true;
    }

    /// <summary>A failed try asks for an hour of searching before the next, ten minutes indoors.</summary>
    int RetrySeconds(Area area) => (int)((area.IsInterior ? _world.Clock.HourMs / 6 : _world.Clock.HourMs) / 1000);

    void Wait(Creature c, Area area, int? seconds = null)
    {
        string key = $"{RetryLocal}_{area.ResRef}";
        int left = seconds ?? RetrySeconds(area);
        if (left > 0) c.Locals.Ints[key] = left;
        else c.Locals.Ints.Remove(key);
        c.Locals.Touch(key);
    }

    /// <summary>The check at the end of the search.</summary>
    public bool Resolve(Creature c, int skill)
    {
        if (c.Area is not { } area) return false;
        bool scent = ForkClassRules.HasScent(_world, c), tracker = scent || HasTrack(c);
        // Creatures that haven't moved since they came have left their prints where they stand.
        foreach (var o in area.Objects.OfType<Creature>().ToArray())
            if (Flat(o.Position, c.Position) <= SearchRange && !Ours(c, o.Id)) Mark(o, 1);
        var groups = Groups(c, area, scent);
        if (groups.Count == 0) { Tell(c, "No tracks are found nearby."); return true; }
        // Without Track any tracks can be found, by Survival or Search, but only plain ones followed, and only by Survival.
        bool search = !tracker && Bonus(c, SkillIds.Search, area, scent) > Bonus(c, skill, area, scent);
        int use = search ? SkillIds.Search : skill;
        var easiest = groups.MinBy(g => g.Dc - Extra(c, use, area, scent, g.Nearest))!;
        var roll = Skills.Check(c, use, easiest.Dc, Extra(c, use, area, scent, easiest.Nearest));
        // One roll for every trail, with each skill's own bonus against each.
        int die = roll.Total - Bonus(c, use, area, scent, easiest.Nearest);
        bool Makes(int s, Found g) => die + Bonus(c, s, area, scent, g.Nearest) >= g.Dc;
        var found = groups.Where(g => Makes(use, g)).Take(5).ToList();
        if (found.Count == 0)
        {
            Wait(c, area);
            Tell(c, "You fail to make out the tracks.");
            return false;
        }
        _following.Remove(c.Id);
        foreach (var g in found)
        {
            var p = g.Nearest;
            string what = $"踪迹：{p.Name}{(g.Quarry.Count > 1 ? $" 等 {g.Quarry.Count} 个" : "")}，{SkillSystem.Compass(p.At - c.Position)}方约 {Metres(p.At, c)} 米，{Age(p)}";
            if (!tracker && (g.Dc > 10 || !Makes(skill, g))) { Tell(c, what + "。没有「追踪」专长，跟不下去。"); continue; }
            string way = Toward(area, p) is { Length: > 0 } t ? $"，往{t}去" : "";
            Tell(c, what + way + "。");
            if (_following.ContainsKey(c.Id)) continue;
            _following[c.Id] = new Following { Lead = p.Creature, Quarry = g.Quarry, Name = p.Name, Area = area, At = p, Scent = scent, Dc = g.Dc };
            Tell(c, $"你跟上了{p.Name}的踪迹（难度 {g.Dc}）。");
        }
        return true;
    }

    SkillSystem Skills => _world.System<SkillSystem>();

    /// <summary>The trails to be found near the creature, nearest first, as groups that went together.</summary>
    List<Found> Groups(Creature c, Area area, bool scent)
    {
        var g = Of(area);
        Weigh(area, g);
        var ours = new Dictionary<uint, bool>();
        bool Mine(uint id) => ours.TryGetValue(id, out bool mine) ? mine : ours[id] = Ours(c, id);
        var near = g.Prints.Where(p => Flat(p.At, c.Position) <= SearchRange && !Mine(p.Creature) && Readable(c, p, scent))
            .GroupBy(p => p.Creature).Select(x => x.OrderBy(p => Flat(p.At, c.Position)).ThenByDescending(p => p.Time).First())
            .OrderBy(p => Flat(p.At, c.Position)).ToList();
        var list = new List<Found>();
        var taken = new HashSet<uint>();
        foreach (var p in near)
        {
            if (taken.Contains(p.Creature)) continue;
            var together = near.Where(o => o == p || !taken.Contains(o.Creature) && o.Faction == p.Faction
                && g.Prints.Any(x => x.Creature == o.Creature && Together(x, p))).ToList();
            foreach (var o in together) taken.Add(o.Creature);
            list.Add(new Found(p, together.Select(o => o.Creature).ToHashSet(),
                Conditions(area, g, p, together.Count, together.Max(o => o.Size), together.All(o => o.Hidden), scent)));
        }
        return list;
    }

    static bool Together(Print a, Print b) => Flat(a.At, b.At) <= GroupReach && Math.Abs(a.Time - b.Time) <= 60_000;

    /// <summary>A trail through water can't be seen, nor smelled but by one that breathes water.</summary>
    bool Readable(Creature c, Print p, bool scent) => !p.Water || scent && CreatureRules.BreathesWater(_world, c);

    /// <summary>The tracker itself, its party and their associates.</summary>
    bool Ours(Creature c, uint id)
    {
        if (id == c.Id) return true;
        if (_world.Get(id) is not Creature o) return false;
        var master = o;
        for (int i = 0; i < 4 && _world.Get(master.Master) is Creature m; i++) master = m;
        if (master.Id == c.Id) return true;
        if (!c.IsPC || !master.IsPC) return false;
        var parties = _world.System<Society.PartyService>();
        return parties.Members(parties.Ensure(c)).Contains(master);
    }

    TrailConditions Conditions(Area area, Ground g, Print p, int count, int size, bool hidden, bool scent)
    {
        double hour = _world.Clock.HourMs;
        return new TrailConditions(GroundDc(area, p), count, size, Math.Max(0, (_world.Clock.TotalMs - p.Time) / hour), (g.Rain - p.Rain) / hour,
            g.Snow > p.Snow && !p.InSnow, hidden, Visibility(area, p.At), scent, ForkTerrain.Marked(area, p.At, FalseOdourLocal) > 0);
    }

    /// <summary>How the ground takes prints: what it is marked with, fresh snow, else by the kind of land.</summary>
    int GroundDc(Area area, Print p)
    {
        if (ForkTerrain.Marked(area, p.At, GroundLocal) is > 0 and var set) return set;
        if (p.InSnow) return 5;
        return ForkTerrain.Of(_world, area, p.At) switch
        {
            Terrain.Frozen or Terrain.Marsh => 5,
            Terrain.Desert or Terrain.Beach => 10,
            Terrain.Forest or Terrain.Plains or Terrain.Hills => 15,
            Terrain.Mountain or Terrain.Rock or Terrain.Underground or Terrain.City => 20,
            _ => area.IsNatural && !area.IsInterior ? 15 : 20,
        };
    }

    /// <summary>Poor visibility; only the largest counts: overcast or moonless night 6, moonlight 3, fog or precipitation 3.</summary>
    public int Visibility(Area area, Vector3 at)
    {
        int worst = ForkTerrain.Marked(area, at, FogLocal) > 0 ? 3 : 0;
        if (area.IsInterior || area.IsUnderground) return worst;
        bool falls = WeatherSystem.Current(area, AreaSettings.Of(_world, area)) != 0;
        if (_world.Clock.IsNight) return falls || area.Locals.Ints.GetValueOrDefault(MoonlessLocal) > 0 ? 6 : 3;
        return falls ? 3 : worst;
    }

    /// <summary>
    /// Scent by Wisdom if that is better than Survival, and 2 for each field of study that helps (Player's Handbook, Survival)
    /// and for a favoured enemy's trail (Ranger).
    /// </summary>
    int Extra(Creature c, int skill, Area area, bool scent, Print? p = null)
    {
        if (skill == SkillIds.Search) return 0;
        bool Knows(string label) => Skills.Added(label) is var row and >= 0 && SkillSystem.Ranks(c, row) >= SynergyRanks;
        int extra = SkillSystem.Ranks(c, SkillIds.Search) >= SynergyRanks ? 2 : 0;
        if (area.Locals.Ints.GetValueOrDefault(PlaneLocal) > 0) { if (Knows("KnowPlanes")) extra += 2; }
        else if (area.IsUnderground) { if (Knows("KnowDungeon")) extra += 2; }
        else if (area.IsNatural && Knows("KnowNature")) extra += 2;
        if (p != null) extra += Favored(c, skill, p);
        return (scent ? Math.Max(extra, CreatureRules.AbilityModifier(_world, c, NwRules.AbilityWis) - Skills.Bonus(c, skill)) : extra)
            + ForkTemplates.TrackBonus(_world, c) + ForkForms.TrackBonus(_world, c);   // request 719, 12; 731, 10
    }

    /// <summary>What a check on this trail adds to the roll.</summary>
    public int TrailBonus(Creature c, int skill, Print p) => c.Area is { } area ? Bonus(c, skill, area, ForkClassRules.HasScent(_world, c), p) : 0;

    int Favored(Creature c, int skill, Print p) =>
        (ForkFavoredEnemy.Helps(_world, c, skill) ? ForkFavoredEnemy.Bonus(_world, c, p.Race, p.Kinds) : 0)
        + ForkClassRules.TableSkillBonus(_world, c, _world.Get(p.Creature) as Creature, _world.Resources.TwoDA("skills").Get(skill, "Label"));

    int Bonus(Creature c, int skill, Area area, bool scent, Print? p = null) =>
        Skills.CanUse(c, skill) ? Skills.Bonus(c, skill) + Extra(c, skill, area, scent, p) : -100;

    // ------------------------------------------------------------------ following it

    /// <summary>
    /// What the pace costs: nothing up to half speed (walking, or a mode that halves it), 5 at the normal speed (running, as the
    /// game's detect mode counts it) and 20 up to twice that (hasted); no trail can be followed faster. A swift tracker loses
    /// nothing at the normal speed and 10 above.
    /// </summary>
    public static int? PacePenalty(float ratio, bool swift) => ratio switch
    {
        <= 0.51f => 0,
        <= 1.01f => swift ? 0 : 5,
        <= 2.01f => swift ? 10 : 20,
        _ => null,
    };

    int? PacePenalty(Creature c)
    {
        float normal = c.RunRate * CreatureRules.RaceSpeedFactor(_world, c) * DervishRules.SpeedFactor(_world, c);
        return normal <= 0 ? 0 : PacePenalty(Movement.MaxSpeed(_world, c, out _, rooted: false) / normal, HasSwiftTracker(c));
    }

    void Follow(Creature c, Following f, float moved)
    {
        if (c.Area is not { } area || c.IsDead) return;
        var g = Of(area);
        if (PacePenalty(c) is not { } pace) { Lose(c, "You move too fast to follow the trail.", retry: false); return; }
        f.Pace = Math.Max(f.Pace, pace);
        if (area != f.Area)
        {
            // A new area: the trail goes on where the quarry came in, or it didn't come this way.
            var entry = g.Prints.Where(p => f.Quarry.Contains(p.Creature) && p.Time >= f.At.Time && Flat(p.At, c.Position) <= SearchRange && Readable(c, p, f.Scent))
                .OrderBy(p => p.Time).FirstOrDefault();
            if (entry == null) { Lose(c, "The trail does not go on here."); return; }
            f.Area = area;
            f.Lead = entry.Creature;
            f.At = entry;
            f.Toward = "";
            if (!Again(c, f, g, area)) return;
        }
        f.Distance += moved;
        f.SinceHint += moved;
        var ahead = Ahead(c, f, g);
        int reached = ahead.FindLastIndex(p => Flat(p.At, c.Position) <= Reach);
        if (reached >= 0)
        {
            f.At = ahead[reached];
            bool crossed = false;
            foreach (var p in g.Prints)
                if (p.Time >= f.At.Time && !f.Quarry.Contains(p.Creature) && p.Creature != c.Id && Flat(p.At, f.At.At) <= CrossReach
                    && !f.Crossed.Contains(p.Creature) && !Ours(c, p.Creature)) { f.Crossed.Add(p.Creature); crossed = true; }
            bool doubled = Doubled(g, f.At), turned = doubled && !f.Doubled;
            f.Doubled = doubled;
            bool split = Split(g, f);
            if ((crossed || turned || split || f.Distance >= Mile) && !Again(c, f, g, area)) return;
            ahead = Ahead(c, f, g);
        }
        if (Flat(f.At.At, c.Position) > Reach) return;
        if (ahead.Count == 0)
        {
            if (f.At.LeftTo is { } to)
            {
                if (f.Toward != "leaves") Tell(c, $"{f.Name}的踪迹从这里离开，通往「{Skills.NameOf(to)}」。");
                f.Toward = "leaves";
            }
            else Lose(c, "The trail ends here.", retry: false);
            return;
        }
        string toward = SkillSystem.Compass(ahead[Math.Min(2, ahead.Count - 1)].At - c.Position);
        if (toward == f.Toward && f.SinceHint < HintEvery) return;
        f.Toward = toward;
        f.SinceHint = 0;
        Tell(c, $"{f.Name}的踪迹往{toward}去，{Age(f.At)}。");
    }

    /// <summary>The trail doubles back on itself here: prints of the same creature from another time lie beside this one.</summary>
    static bool Doubled(Ground g, Print at)
    {
        var own = g.Prints.Where(p => p.Creature == at.Creature).ToList();
        int i = own.IndexOf(at);
        bool Along(int step)
        {
            // A long way walked, and yet beside where it was.
            float walked = 0;
            for (int k = i + step; k >= 0 && k < own.Count; k += step)
            {
                walked += Flat(own[k].At, own[k - step].At);
                if (walked > 2 * BacktrackReach && Flat(own[k].At, at.At) <= BacktrackReach) return true;
            }
            return false;
        }
        return i >= 0 && (Along(1) || Along(-1));
    }

    /// <summary>The trails part: those of the group whose prints of this time lie elsewhere are no longer followed.</summary>
    static bool Split(Ground g, Following f)
    {
        bool split = false;
        foreach (uint id in f.Quarry.ToArray())
        {
            if (id == f.Lead) continue;
            var then = g.Prints.Where(p => p.Creature == id && Math.Abs(p.Time - f.At.Time) <= 60_000)
                .MinBy(p => Math.Abs(p.Time - f.At.Time));
            if (then == null || Flat(then.At, f.At.At) <= GroupReach) continue;
            f.Quarry.Remove(id);
            split = true;
        }
        return split;
    }

    /// <summary>The next prints of the trail.</summary>
    List<Print> Ahead(Creature c, Following f, Ground g)
    {
        var list = new List<Print>(AheadLimit);
        // The print it stands on may have been worn away: then on with what was left after it.
        for (int i = g.Prints.IndexOf(f.At) + 1; i < g.Prints.Count && list.Count < AheadLimit; i++)
            if (g.Prints[i] is var p && p.Creature == f.Lead && p.Time >= f.At.Time && Readable(c, p, f.Scent)) list.Add(p);
        return list;
    }

    /// <summary>Another check: a mile on, where others crossed the trail, and in a new area.</summary>
    bool Again(Creature c, Following f, Ground g, Area area)
    {
        int skill = Skills.Added(SkillSystem.SkillSurvival);
        if (skill < 0) { _following.Remove(c.Id); return false; }
        Weigh(area, g);
        var here = f.Quarry.Select(q => g.Prints.LastOrDefault(x => x.Creature == q && Together(x, f.At))).OfType<Print>().Where(x => x.Creature != f.At.Creature).Append(f.At).ToList();
        f.Dc = Conditions(area, g, f.At, here.Count, here.Max(x => x.Size), here.All(x => x.Hidden), f.Scent).Dc;
        int pace = f.Pace;
        f.Pace = 0;
        f.Distance = 0;
        bool able = f.Scent || HasTrack(c) || f.Dc <= 10;
        if (able && Skills.Check(c, skill, f.Dc, Extra(c, skill, area, f.Scent, f.At) - pace).Success) return true;
        Lose(c, able ? "You lose the trail." : "The ground is too hard: without the Track feat (ranger) only obvious tracks can be followed.");
        return false;
    }

    void Lose(Creature c, string text, bool retry = true)
    {
        _following.Remove(c.Id);
        if (retry && c.Area is { } area) Wait(c, area);
        Tell(c, text);
    }

    // ------------------------------------------------------------------ text

    string Toward(Area area, Print p)
    {
        var g = Of(area);
        var next = g.Prints.Skip(g.Prints.IndexOf(p) + 1).Where(x => x.Creature == p.Creature).Take(3).LastOrDefault();
        return next == null ? "" : SkillSystem.Compass(next.At - p.At);
    }

    string Age(Print p)
    {
        double hours = (_world.Clock.TotalMs - p.Time) / (double)_world.Clock.HourMs;
        return hours < 1 ? "是刚留下的" : hours < 24 ? $"约 {(int)hours} 小时前留下" : $"约 {(int)(hours / 24)} 天前留下";
    }

    static int Metres(Vector3 at, Creature c) => Math.Max(5, (int)MathF.Round(Flat(at, c.Position) / 5) * 5);

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y));

    void Tell(Creature c, string text)
    {
        if (c.IsPC) _world.Output?.SendMessage(c, text);
    }
}
