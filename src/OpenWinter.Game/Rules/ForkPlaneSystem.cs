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
/// 5 element (0 none, 1 air, 2 earth, 3 fire, 4 water, 5 mixed, 6 random);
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
        [TraitElement] = ("Element", ["none", "air", "earth", "fire", "water", "mixed", "random"]),
        [TraitEnergy] = ("Energy", ["none", "positive-minor", "positive-major", "negative-minor", "negative-major", "mixed"]),
        [TraitGoodEvil] = ("GoodEvil", ["none", "good-mild", "good-strong", "evil-mild", "evil-strong", "neutral-mild", "neutral-strong"]),
        [TraitLawChaos] = ("LawChaos", ["none", "law-mild", "law-strong", "chaos-mild", "chaos-strong", "neutral-mild", "neutral-strong"]),
        [TraitMagic] = ("Magic", ["normal", "wild", "dead", "limited"]),
    };

    public void Step(float dt) { }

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

    public IReadOnlyList<GameObject> Entries(string plane) => ForkPlanes.Entries(world, plane);

    public int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius)
    {
        if (string.IsNullOrWhiteSpace(plane) && entry?.Area == null) return ForkPlaneRules.BadArgument;
        return (int)ForkPlanes.Travel(world, leader, plane, entry, (PlaneTravelFlags)(flags & 7), Math.Max(0, radius));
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
