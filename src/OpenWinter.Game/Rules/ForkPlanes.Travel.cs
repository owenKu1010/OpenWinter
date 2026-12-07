using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>How a journey to a plane ended; the numbers are the script functions' (request 148).</summary>
public enum PlaneTravelResult { Arrived = 1, NoSuchPlace = -1, Blocked = -2, Unwilling = -3, BadArgument = -4 }

[Flags]
public enum PlaneTravelFlags
{
    /// <summary>Lands off the mark, as plane shift does (PH 3.5 p.262): a random entry of the plane, and beside it.</summary>
    None = 0,
    /// <summary>Lands on the mark, as greater plane shift does: the first entry, or the one named, exactly.</summary>
    Precise = 1,
    /// <summary>The players of the leader's party within the radius come too.</summary>
    WithPlayers = 2,
    /// <summary>Nothing that bars dimensional travel holds anybody back.</summary>
    IgnoreAnchor = 4,
    /// <summary>
    /// Only between the Material Plane and an Inner Plane, as a gem dragon's planar travel goes (MM II p.79: "pass
    /// instantly between the Material Plane and the Inner Planes"). A supernatural ability, so an anchor still holds.
    /// </summary>
    MaterialInner = 8,
    /// <summary>
    /// Through a portal: an area that bars teleporting (PRC_DISABLE_TELEPORTATION_IN_AREA) doesn't stop it, since a portal is
    /// no teleportation (Sigil, sealed to plane shift and the like, is reached only by its portals: DMG 3.5 p.167; In the Cage p.15, 54).
    /// A creature's own anchor still holds.
    /// </summary>
    Portal = 16,
}

/// <summary>
/// Travel between planes: the entries of a plane, a plane's area put into a module that has none, and moving a party.
///
/// An entry is a waypoint with the local int OW_PLANE_ENTRY set, or the tag OW_PLANE_ENTRY; its plane is its area's.
/// A plane with no area in the module gets one made from the area named in its Area column (as CreateArea does, once:
/// it then stays with the module and its saved games like any other area).
/// Leaving the Material Plane notes the place on the traveller (local location OW_PLANE_RETURN); travel to the Material
/// Plane without an entry goes back there, else to an entry, else to where the module starts.
/// Barred, like teleporting under the PRC's scripts: a traveller with the local int PRC_DISABLE_CREATURE_TELEPORT or
/// PRC_DimAnch stays behind (the leader: nobody goes), and an area whose local int PRC_DISABLE_TELEPORTATION_IN_AREA
/// has bit 1 lets nobody out, bit 2 nobody in. A creature bound to the plane it is on (<see cref="ForkPlaneHazards"/>)
/// won't go: as leader the journey is Unwilling, as one of the party it stays. Within 500 miles of the Outlands' Spire
/// the Astral Plane can't be reached. Nothing but a portal leads into or out of Sigil (<see cref="ForkSigil"/>).
/// </summary>
public static partial class ForkPlanes
{
    public const string EntryLocal = "OW_PLANE_ENTRY", ReturnLocal = "OW_PLANE_RETURN";
    public const string AnchorLocal = "PRC_DISABLE_CREATURE_TELEPORT", AnchorSpellLocal = "PRC_DimAnch", AreaBarLocal = "PRC_DISABLE_TELEPORTATION_IN_AREA";
    internal const int BarOut = 1, BarIn = 2;
    /// <summary>How far beside an entry an off-target arrival lands at most (metres).</summary>
    const float Scatter = 10f;

    /// <summary>The areas of the module that lie on a plane.</summary>
    public static IEnumerable<Area> Areas(World w, string plane)
    {
        string id = Name(plane) ?? Material;
        return w.Areas.Where(a => !a.IsDestroyed && Of(w, a) == id);
    }

    /// <summary>The entries of a plane in the module as it is now, in the order of its areas.</summary>
    public static IReadOnlyList<Waypoint> Entries(World w, string plane) =>
        Areas(w, plane).SelectMany(a => a.Objects.OfType<Waypoint>())
            .Where(p => !p.IsDestroyed && (p.Locals.Ints.GetValueOrDefault(EntryLocal) != 0 || p.Tag.Equals(EntryLocal, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>Whether the module has, or can be given, a place on the plane.</summary>
    public static bool Reachable(World w, string plane) =>
        Areas(w, plane).Any() || (Info(w, plane)["Area"] is { Length: > 0 } source && w.Resources.Contains(source, ResType.Are));

    /// <summary>The plane's area of the module, made from the plane's own when the module has none; null when there is neither.</summary>
    public static Area? Ensure(World w, string plane)
    {
        if (Areas(w, plane).FirstOrDefault() is { } there) return there;
        var info = Info(w, plane);
        if (info["Area"] is not { Length: > 0 } source || AreaInstancing.Create(w, source, "OW_PLANE_" + info.Id.ToUpperInvariant(), "") is not { } made)
            return null;
        made.Locals.Strings[PlaneLocal] = info.Id;
        made.Locals.Touch(PlaneLocal);
        return made;
    }

    /// <summary>Whether something bars the creature from dimensional travel.</summary>
    public static bool Anchored(Creature c) =>
        c.Locals.Ints.GetValueOrDefault(AnchorLocal) > 0 || c.Locals.Ints.GetValueOrDefault(AnchorSpellLocal) != 0 || ForkDimensionalAnchor.Has(c);

    /// <summary>
    /// Request 563 item 2: whether <paramref name="c"/> can be teleported (a spell, a power, a door) to <paramref name="to"/>: not while
    /// anchored (<see cref="Anchored"/>), and not out of an area with bit 1 or into one with bit 2 of PRC_DISABLE_TELEPORTATION_IN_AREA.
    /// </summary>
    public static bool CanTeleport(World w, Creature c, Location to)
    {
        if (Anchored(c)) return false;
        if (c.Area is { } from && (from.Locals.Ints.GetValueOrDefault(AreaBarLocal) & BarOut) != 0 && w.Get(to.Area) != from) return false;
        return w.Get(to.Area) is not Area target || (target.Locals.Ints.GetValueOrDefault(AreaBarLocal) & BarIn) == 0 || target == c.Area;
    }

    /// <summary>Whether one of two planes is the Material Plane and the other an Inner Plane (elemental or energy).</summary>
    public static bool MaterialAndInner(World w, string from, string to) =>
        (Info(w, from).Kind, Info(w, to).Kind) is (PlaneKind.Material, PlaneKind.Inner) or (PlaneKind.Inner, PlaneKind.Material);

    /// <summary>Where on a plane a journey without a named entry ends, or null when the module has no place there.</summary>
    static Location? Arrival(World w, Creature leader, string plane, PlaneTravelFlags flags)
    {
        if (plane == Material && leader.Locals.Locations.TryGetValue(ReturnLocal, out var back) && w.Get(back.Area) is Area { IsDestroyed: false })
            return back;
        var area = Ensure(w, plane);
        var entries = Entries(w, plane);
        if (entries.Count > 0)
            return entries[(flags & PlaneTravelFlags.Precise) == 0 ? Random.Shared.Next(entries.Count) : 0].Location;
        if (area == null) return null;
        if (plane == Material && w.FindArea(w.Module.EntryArea) is { } start && Of(w, start) == Material)
            return new Location(start.Id, w.Module.EntryPosition, 0);
        return new Location(area.Id, new Vector3(area.Width * 5f, area.Height * 5f, 0), 0);
    }

    /// <summary>A spot beside the mark that has ground under it, or the mark itself.</summary>
    static Location Beside(World w, Location mark)
    {
        if (w.Get(mark.Area) is not Area area) return mark;
        for (int tries = 0; tries < 8; tries++)
        {
            float angle = (float)(Random.Shared.NextDouble() * Math.Tau), far = (float)(Random.Shared.NextDouble() * Scatter);
            var at = mark.Position + new Vector3(MathF.Cos(angle) * far, MathF.Sin(angle) * far, 0);
            if (area.Walkmesh.HighestGround(at.X, at.Y) is { } z) return mark with { Position = new Vector3(at.X, at.Y, z) };
        }
        return mark;
    }

    /// <summary>
    /// Takes the leader, and with <see cref="PlaneTravelFlags.WithPlayers"/> the players of its party within the radius, to a
    /// plane: to the entry, or without one to where <see cref="Arrival"/> says. Their associates follow as on any
    /// change of area. Anyone barred stays; a barred leader, or a barred area at either end, stops the journey.
    /// </summary>
    public static PlaneTravelResult Travel(World w, Creature leader, string plane, GameObject? entry = null,
        PlaneTravelFlags flags = PlaneTravelFlags.None, float radius = 0)
    {
        string id = entry?.Area is { } marked ? Of(w, marked) : Name(plane) ?? Material;
        if (leader.Area is not { } from) return PlaneTravelResult.NoSuchPlace;
        if (entry == null && Of(w, from) == id) return PlaneTravelResult.Arrived;   // already there: nothing to do
        bool free = (flags & PlaneTravelFlags.IgnoreAnchor) != 0;
        bool portal = (flags & PlaneTravelFlags.Portal) != 0;
        if (!free && (Anchored(leader) || (!portal && (from.Locals.Ints.GetValueOrDefault(AreaBarLocal) & BarOut) != 0))) return PlaneTravelResult.Blocked;
        if (ForkPlaneHazards.HeldHere(w, leader)) return PlaneTravelResult.Unwilling;   // bound to Hades or Elysium
        if (id == "astral" && ForkPlaneHazards.AstralCut(w, from)) return PlaneTravelResult.Blocked;   // near the Spire
        if ((flags & PlaneTravelFlags.MaterialInner) != 0 && !MaterialAndInner(w, Of(w, from), id)) return PlaneTravelResult.Blocked;
        if ((entry?.Area != null ? entry.Location : Arrival(w, leader, id, flags)) is not { } to || w.Get(to.Area) is not Area target)
            return PlaneTravelResult.NoSuchPlace;
        if (!free && !portal && (target.Locals.Ints.GetValueOrDefault(AreaBarLocal) & BarIn) != 0) return PlaneTravelResult.Blocked;
        if (!portal && (ForkSigil.InSigil(from) || ForkSigil.InSigil(target))) return PlaneTravelResult.Blocked;   // Sigil: only its portals, whoever travels
        if ((flags & PlaneTravelFlags.Precise) == 0) to = Beside(w, to);

        var going = new List<Creature> { leader };
        if ((flags & PlaneTravelFlags.WithPlayers) != 0 && leader.IsPC)
            going.AddRange(PartyService.Of(w).PartyOf(leader).Where(m => m != leader && m.Area == from && !m.IsDead
                && Vector3.Distance(m.Position, leader.Position) <= radius && (free || !Anchored(m)) && !ForkPlaneHazards.HeldHere(w, m)));
        bool leaving = Of(w, from) == Material && Of(w, target) != Material;
        foreach (var c in going)
        {
            if (leaving)
            {
                c.Locals.Locations[ReturnLocal] = c.Location;
                c.Locals.Touch(ReturnLocal);
            }
            ActionQueues.Clear(w, c);
            Movement.Stop(c);
            w.Jump(c, to);
        }
        return PlaneTravelResult.Arrived;
    }
}
