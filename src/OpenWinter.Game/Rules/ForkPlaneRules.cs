using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the script functions about planes ask (a fork addition, requests 147 and 148). The plane system is a world
/// system that implements this; the functions find it through <see cref="ForkPlaneRules.Of"/>. Without one the answers
/// come from the variables alone (<see cref="ForkPlaneRules.Bare"/>): every area is where its OW_PLANE says, nothing has
/// traits or entries and no one travels.
/// </summary>
public interface IPlaneRules
{
    /// <summary>The plane an area lies on; "material" when it says nothing.</summary>
    string Of(Area area);
    /// <summary>The plane a creature is native to.</summary>
    string HomeOf(Creature c);
    void SetHome(Creature c, string plane);
    /// <summary>Away from its home plane (and not on a transitive plane, MM glossary).</summary>
    bool IsExtraplanar(Creature c);
    /// <summary>A trait of a plane (the numbers are the plane system's), or null where the plane or trait isn't known.</summary>
    int? Trait(string plane, int trait);
    /// <summary>The entries to a plane that exist in the module now.</summary>
    IReadOnlyList<GameObject> Entries(string plane);
    /// <summary>
    /// Takes the leader and those who go with it to a plane, at the entry or (null) the plane's own, creating its area
    /// when the module has none. Returns a <see cref="ForkPlaneRules"/> result.
    /// </summary>
    int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius);
    /// <summary>Where a creature can be offered to go: the planes open to it and the entries it has been through.</summary>
    IReadOnlyList<PlaneDestination> Destinations(Creature c);
}

/// <summary>One line of the "where to" list: the plane, the entry (null = the plane's own) and the name shown.</summary>
public readonly record struct PlaneDestination(string Plane, GameObject? Entry, string Name);

public static class ForkPlaneRules
{
    public const string Material = "material", AreaVariable = "OW_PLANE", HomeVariable = "OW_HOME_PLANE";

    /// <summary>Results of <see cref="IPlaneRules.Travel"/> (0 is left to mean an engine without the function).</summary>
    public const int Done = 1, NoSuchPlane = -1, Blocked = -2, Unwilling = -3, BadArgument = -4;

    /// <summary>Flags of <see cref="IPlaneRules.Travel"/>.</summary>
    public const int Precise = 1, WithPlayers = 2, IgnoreAnchor = 4, MaterialInner = 8;

    /// <summary>The module string variable naming the script that runs after a plane travel arrived (request 148).</summary>
    public const string ArriveScript = "OW_ON_PLANE_ARRIVE", ArrivedVariable = "OW_PLANE_ARRIVED";

    /// <summary>
    /// After a plane travel (OW_PlaneTravel) went: the leader's string variable OW_PLANE_ARRIVED holds the plane, and the
    /// module script named by OW_ON_PLANE_ARRIVE runs with the leader as OBJECT_SELF (a cut scene, a welcome, a trap).
    /// </summary>
    public static void Arrived(World w, Creature leader, string plane)
    {
        leader.Locals.Strings[ArrivedVariable] = plane;
        if (w.Module.Locals.Strings.TryGetValue(ArriveScript, out var script) && script.Length > 0) w.Scripts?.Run(script, leader.Id);
    }

    /// <summary>The plane system of this world, or the answers the variables alone give.</summary>
    public static IPlaneRules Of(World w) => w.Systems.OfType<IPlaneRules>().FirstOrDefault() ?? Bare;

    public static readonly IPlaneRules Bare = new VariablesOnly();

    sealed class VariablesOnly : IPlaneRules
    {
        static string Name(string? stored) => string.IsNullOrWhiteSpace(stored) ? Material : stored.Trim().ToLowerInvariant();
        public string Of(Area area) => Name(area.Locals.Strings.GetValueOrDefault(AreaVariable));
        public string HomeOf(Creature c) => Name(c.Locals.Strings.GetValueOrDefault(HomeVariable));
        public void SetHome(Creature c, string plane) => c.Locals.Strings[HomeVariable] = Name(plane);
        public bool IsExtraplanar(Creature c) =>
            c.Area is { } area && Of(area) is var here && here != HomeOf(c) && here is not ("astral" or "ethereal" or "shadow");
        public int? Trait(string plane, int trait) => null;
        public IReadOnlyList<GameObject> Entries(string plane) => [];
        public int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius) => NoSuchPlane;
        public IReadOnlyList<PlaneDestination> Destinations(Creature c) => [];
    }
}
