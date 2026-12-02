using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The tuning forks plane shift needs on the tabletop (PH 3.5 p.262: "a small, forked metal rod... attuned to the plane";
/// no 3.5 book prices them or says how one is got). Blueprints zh_g8_fork00..26 (one per plane of the Great Wheel, in
/// <see cref="Planes"/> order, tag OW_FORK_&lt;PLANE&gt;) and the untuned zh_g8_forkb come with the ZH content; without them
/// nothing here happens. Only off the classic rules (classic plane shift needs no fork):
/// <list type="bullet">
/// <item>A player who has plane shift or greater plane shift in a spellbook or prepared is given the fork of its home
/// plane once (creature int <see cref="GivenLocal"/>), so it can always go home.</item>
/// <item>Every store sells untuned forks; a store on a plane other than the Material sells that plane's fork and the
/// Material's, and one in the Outlands every plane's (store int <see cref="StockedLocal"/>, once).</item>
/// <item>A creature from another plane (not a player's, not anyone's associate) carries its home plane's fork one time
/// in <see cref="DropChance"/> per cent (module int <see cref="DropChanceLocal"/> overrides; creature int
/// <see cref="RolledLocal"/>, once); it drops with the body like any droppable item.</item>
/// </list>
/// </summary>
public static class ForkPlaneForks
{
    /// <summary>The planes with a fork blueprint, zh_g8_fork + the index in two digits.</summary>
    public static readonly string[] Planes =
    [
        "material", "ethereal", "shadow", "astral", "air", "earth", "fire", "water", "positive", "negative", "ysgard", "limbo",
        "pandemonium", "abyss", "carceri", "hades", "gehenna", "baator", "acheron", "mechanus", "arcadia", "celestia", "bytopia",
        "elysium", "beastlands", "arborea", "outlands",
    ];

    public const string Untuned = "zh_g8_forkb", TagPrefix = "OW_FORK_";
    public const string GivenLocal = "OW_FORK_GIVEN", StockedLocal = "OW_FORK_STOCKED", RolledLocal = "OW_FORK_ROLLED",
        DropChanceLocal = "OW_PLANE_FORK_DROP";
    public const int DropChance = 10;

    /// <summary>Plane shift and greater plane shift (spells.2da, ZH new spells).</summary>
    public static readonly int[] PlaneShiftSpells = [20600, 20601];

    /// <summary>The blueprint of a plane's fork, or null for a plane without one.</summary>
    public static string? Blueprint(string plane)
    {
        int i = Array.IndexOf(Planes, plane.Trim().ToLowerInvariant());
        return i < 0 ? null : "zh_g8_fork" + i.ToString("00");
    }

    public static void Step(World w)
    {
        if (w.ClassicRules) return;
        foreach (var o in w.AllObjects.ToList())
        {
            if (o is Creature c && c.Area != null && !c.IsDead)
            {
                if (c.IsPC) GiveHomeFork(w, c);
                else Roll(w, c);
            }
            else if (o is Store s) Stock(w, s);
        }
    }

    static bool KnowsPlaneShift(Creature c) =>
        c.Classes.Any(cls => Enumerable.Range(0, 10).Any(l =>
            cls.KnownSpells[l].Any(PlaneShiftSpells.Contains) || cls.Memorized[l].Any(m => PlaneShiftSpells.Contains(m.Spell))));

    public static void GiveHomeFork(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(GivenLocal) != 0 || !KnowsPlaneShift(c)) return;
        string home = ForkPlanes.HomeOf(w, c);
        if (Blueprint(home) is not { } bp) return;
        if (w.Inventory.FindByTag(c, TagPrefix + home.ToUpperInvariant()) == null && w.Inventory.CreateOn(bp, c, 1, "") == null) return;
        c.Locals.Ints[GivenLocal] = 1;
        c.Locals.Touch(GivenLocal);
    }

    public static void Roll(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(RolledLocal) != 0) return;
        c.Locals.Ints[RolledLocal] = 1;
        c.Locals.Touch(RolledLocal);
        if (c.AssociateType != 0 || c.Master != GameObject.InvalidId) return;
        string home = ForkPlanes.HomeOf(w, c);
        if (home == ForkPlanes.Material || Blueprint(home) is not { } bp) return;
        int chance = w.Module.Locals.Ints.TryGetValue(DropChanceLocal, out int set) ? set : DropChance;
        if (Random.Shared.Next(100) < chance) w.Inventory.CreateOn(bp, c, 1, "");
    }

    public static void Stock(World w, Store s)
    {
        if (s.Locals.Ints.GetValueOrDefault(StockedLocal) != 0 || s.Area == null) return;
        s.Locals.Ints[StockedLocal] = 1;
        s.Locals.Touch(StockedLocal);
        string here = ForkPlanes.Of(w, s.Area);
        var stock = new List<string> { Untuned };
        if (here == "outlands") stock.AddRange(Planes.Select(p => Blueprint(p)!));
        else if (here != ForkPlanes.Material && Blueprint(here) is { } bp) stock.AddRange([bp, Blueprint(ForkPlanes.Material)!]);
        foreach (var resref in stock)
            if (w.Inventory.CreateOn(resref, s, 1, "") is { } item) item.Infinite = true;
    }
}
