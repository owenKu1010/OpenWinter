using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The plane system as the script functions see it (requests 147 and 148): <see cref="ForkPlanes"/> behind the
/// <see cref="IPlaneRules"/> contract. The world makes it by itself.
///
/// Traits by number (<see cref="IPlaneRules.Trait"/>; null for a value the table spells otherwise or a number not here):
/// 1 kind (0 Material, 1 transitive, 2 inner, 3 outer, 4 demiplane);
/// 2 gravity (0 normal, 1 heavy, 2 light, 3 none, 4 objective, 5 subjective);
/// 3 time (0 normal, 1 flowing, 2 erratic, 3 timeless);
/// 4 morphic (0 alterable, 1 highly, 2 magic, 3 divine, 4 static, 5 sentient);
/// 5 element (0 none, 1 air, 2 earth, 3 fire, 4 water, 5 mixed, 6 random, 7 cold);
/// 6 energy (0 none, 1 positive minor, 2 positive major, 3 negative minor, 4 negative major, 5 mixed);
/// 7 good and evil, 8 law and chaos (0 none, 1 good/law mild, 2 good/law strong, 3 evil/chaos mild, 4 evil/chaos
/// strong, 5 neutral mild, 6 neutral strong);
/// 9 magic (0 normal, 1 wild, 2 dead, 3 limited).
/// </summary>
public sealed class ForkPlaneSystem(World world) : IPlaneRules, IWorldSystem
{
    public const int TraitKind = 1, TraitGravity = 2, TraitTime = 3, TraitMorphic = 4, TraitElement = 5, TraitEnergy = 6,
        TraitGoodEvil = 7, TraitLawChaos = 8, TraitMagic = 9;

    /// <summary>Area local string: the name a "where to" list shows for the plane the area is on, when no table names it.</summary>
    public const string AreaNameLocal = "OW_PLANE_NAME";

    static readonly Dictionary<int, (string Column, string[] Values)> Codes = new()
    {
        [TraitGravity] = ("Gravity", ["normal", "heavy", "light", "none", "objective", "subjective"]),
        [TraitTime] = ("Time", ["normal", "flowing", "erratic", "timeless"]),
        [TraitMorphic] = ("Morphic", ["alterable", "highly", "magic", "divine", "static", "sentient"]),
        [TraitElement] = ("Element", ["none", "air", "earth", "fire", "water", "mixed", "random", "cold"]),
        [TraitEnergy] = ("Energy", ["none", "positive-minor", "positive-major", "negative-minor", "negative-major", "mixed"]),
        [TraitGoodEvil] = ("GoodEvil", ["none", "good-mild", "good-strong", "evil-mild", "evil-strong", "neutral-mild", "neutral-strong"]),
        [TraitLawChaos] = ("LawChaos", ["none", "law-mild", "law-strong", "chaos-mild", "chaos-strong", "neutral-mild", "neutral-strong"]),
        [TraitMagic] = ("Magic", ["normal", "wild", "dead", "limited"]),
    };

    /// <summary>
    /// Creature local int OW_PLANE_SEEN_&lt;plane&gt;: the player character has been on that plane, so greater plane shift
    /// takes it there exactly (Spell Compendium p.159). Set for every player a moment after it arrives.
    /// </summary>
    public const string SeenLocal = "OW_PLANE_SEEN_";
    const float SeenInterval = 1f;
    float _wait;

    /// <summary>What the dominant element and energy do round by round.</summary>
    public ForkPlaneEnergy Energy { get; } = new(world);
    /// <summary>The magic traits on the spells cast there.</summary>
    public ForkPlaneMagic Magic { get; } = new(world);
    /// <summary>Limbo's drifting elements, Pandemonium's wind, the planes that bind (see <see cref="ForkPlaneHazards"/>).</summary>
    public ForkPlaneHazards Hazards { get; } = new(world);
    /// <summary>The natives who come upon travellers (see <see cref="ForkPlaneEncounters"/>).</summary>
    public ForkPlaneEncounters Encounters { get; } = new(world);

    public void Step(float dt)
    {
        Energy.Step();
        Hazards.Step();
        Encounters.Step();
        if ((_wait += dt) < SeenInterval) return;
        _wait = 0;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => x.IsPC && x.Area != null).ToList())
            MarkSeen(c, ForkPlanes.Of(world, c));
        ForkPlaneForks.Step(world);
        ForkSigil.Step(world);
        foreach (var store in world.AllObjects.OfType<Store>().ToList()) ForkPlanePortals.Stock(world, store);
    }

    /// <summary>Notes that the creature has been on the plane.</summary>
    public static void MarkSeen(Creature c, string plane)
    {
        string key = SeenLocal + plane.ToUpperInvariant();
        if (c.Locals.Ints.GetValueOrDefault(key) != 0) return;
        c.Locals.Ints[key] = 1;
        c.Locals.Touch(key);
    }

    /// <summary>Whether the creature has been on the plane (its home plane counts).</summary>
    public static bool HasSeen(World w, Creature c, string plane) =>
        c.Locals.Ints.GetValueOrDefault(SeenLocal + plane.Trim().ToUpperInvariant()) != 0
        || ForkPlanes.HomeOf(w, c).Equals(plane.Trim(), StringComparison.OrdinalIgnoreCase);

    public string Of(Area area) => ForkPlanes.Of(world, area);

    public string HomeOf(Creature c) => ForkPlanes.HomeOf(world, c);

    public void SetHome(Creature c, string plane)
    {
        c.Locals.Strings[ForkPlanes.HomeLocal] = plane.Trim().ToLowerInvariant();
        c.Locals.Touch(ForkPlanes.HomeLocal);
    }

    public bool IsExtraplanar(Creature c) => ForkPlanes.IsExtraplanar(world, c);

    public int? Trait(string plane, int trait)
    {
        var info = ForkPlanes.Info(world, plane);
        if (trait == TraitKind) return (int)info.Kind;
        if (!Codes.TryGetValue(trait, out var code)) return null;
        string cell = info[code.Column].Trim().ToLowerInvariant();
        if (cell.Length == 0) return 0;   // the Material Plane's way
        int i = Array.IndexOf(code.Values, cell);
        return i >= 0 ? i : null;
    }

    /// <summary>
    /// A trait of one place by number, as <see cref="Trait"/> numbers it: the area's own (OW_PLANE_GRAVITY and so on,
    /// a word or its number) first, else its plane's. Null for a value nobody spells so. Kind is always the plane's.
    /// </summary>
    public static int? TraitOf(World w, Area area, int trait)
    {
        if (trait == TraitKind) return (int)ForkPlanes.Info(w, ForkPlanes.Of(w, area)).Kind;
        if (!Codes.TryGetValue(trait, out var code)) return null;
        string cell = ForkPlanes.Trait(w, area, code.Column);
        if (cell.Length == 0) return 0;
        if (int.TryParse(cell, out int n)) return n >= 0 && n < code.Values.Length ? n : null;
        int i = Array.IndexOf(code.Values, cell);
        return i >= 0 ? i : null;
    }

    /// <summary>Gravity where an area is: 0 normal, 1 heavy, 2 light, 3 none, 4 objective, 5 subjective (unknown counts as normal).</summary>
    public static int GravityCode(World w, Area area) => TraitOf(w, area, TraitGravity) ?? 0;

    public IReadOnlyList<GameObject> Entries(string plane) => ForkPlanes.Entries(world, plane);

    public int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius)
    {
        if (string.IsNullOrWhiteSpace(plane) && entry?.Area == null) return ForkPlaneRules.BadArgument;
        return (int)ForkPlanes.Travel(world, leader, plane, entry, (PlaneTravelFlags)(flags & 15), Math.Max(0, radius));
    }

    /// <summary>
    /// Every plane the module has a place on, or can be given one, but the one the creature is on: the tables' planes
    /// first, then those only areas name (a demiplane made in play, say), each with its plane's own entry.
    /// </summary>
    public IReadOnlyList<PlaneDestination> Destinations(Creature c)
    {
        string here = ForkPlanes.Of(world, c);
        var list = new List<PlaneDestination>();
        var seen = new HashSet<string> { here };
        foreach (string id in ForkPlanes.Known(world))
            if (seen.Add(id) && ForkPlanes.Reachable(world, id))
                list.Add(new PlaneDestination(id, null, Name(id)));
        foreach (var area in world.Areas)
            if (!area.IsDestroyed && ForkPlanes.Of(world, area) is var id && seen.Add(id))
                list.Add(new PlaneDestination(id, null, Name(id)));
        return list;
    }

    string Name(string plane)
    {
        if (ForkPlanes.Info(world, plane)["Name"] is { Length: > 0 } named) return named;
        foreach (var area in ForkPlanes.Areas(world, plane))
            if (area.Locals.Strings.GetValueOrDefault(AreaNameLocal) is { Length: > 0 } own) return own;
        return plane;
    }
}
