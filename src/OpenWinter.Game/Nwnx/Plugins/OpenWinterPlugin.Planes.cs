using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The planes, asked by scripts (requests 147 and 148); the answers are the plane system's (<see cref="IPlaneRules"/>).</summary>
public static partial class OpenWinterPlugin
{
    static Area? AreaOf(GameObject? o) => o as Area ?? o?.Area;

    /// <summary>AreaPlane (push an area, or anything in one; pops the plane's name, "material" when the area says nothing, "" not in an area).</summary>
    [NwnxFunc("OpenWinter", "AreaPlane")]
    static void AreaPlane(NwnxCall n) => n.Push(AreaOf(n.PopObject()) is { } area ? ForkPlaneRules.Of(n.World).Of(area) : "");

    /// <summary>PlaneTrait (push an area, or anything in one, then the trait; pops the status, then the trait's value).</summary>
    [NwnxFunc("OpenWinter", "PlaneTrait")]
    static void PlaneTrait(NwnxCall n)
    {
        int trait = n.PopInt();
        var rules = ForkPlaneRules.Of(n.World);
        Answer(n, AreaOf(n.PopObject()) is { } area ? rules.Trait(rules.Of(area), trait) : null);
    }

    /// <summary>PlaneTraitOf (push the plane's name, then the trait; pops the status, then the trait's value).</summary>
    [NwnxFunc("OpenWinter", "PlaneTraitOf")]
    static void PlaneTraitOf(NwnxCall n)
    {
        int trait = n.PopInt();
        Answer(n, ForkPlaneRules.Of(n.World).Trait(n.PopString(), trait));
    }

    /// <summary>HomePlane (push the creature; pops the plane it is native to, "" not a creature).</summary>
    [NwnxFunc("OpenWinter", "HomePlane")]
    static void HomePlane(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkPlaneRules.Of(n.World).HomeOf(c) : "");

    /// <summary>MakeHomePlane (push the creature, then the plane; pops 1 done, 2 not a creature or no name).</summary>
    [NwnxFunc("OpenWinter", "MakeHomePlane")]
    static void MakeHomePlane(NwnxCall n)
    {
        string plane = n.PopString();
        if (n.PopObject<Creature>() is not { } c || plane.Length == 0) { n.Push(2); return; }
        ForkPlaneRules.Of(n.World).SetHome(c, plane);
        n.Push(1);
    }

    /// <summary>IsExtraplanar (push the creature; pops 1 away from its home plane, 2 not).</summary>
    [NwnxFunc("OpenWinter", "IsExtraplanar")]
    static void IsExtraplanar(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && ForkPlaneRules.Of(n.World).IsExtraplanar(c) ? 1 : 2);

    /// <summary>PlaneEntryCount (push the plane; pops the status (always 1), then how many entries the module has to it now).</summary>
    [NwnxFunc("OpenWinter", "PlaneEntryCount")]
    static void PlaneEntryCount(NwnxCall n) => Answer(n, ForkPlaneRules.Of(n.World).Entries(n.PopString()).Count);

    /// <summary>CanTeleport (push the creature, the location; pops OW_YES, then 1 or 0): whether anchoring or an area's teleport bar leaves it free to go there. Request 563 item 2.</summary>
    [NwnxFunc("OpenWinter", "CanTeleport")]
    static void CanTeleportCall(NwnxCall n)
    {
        var loc = n.PopLocation();
        n.Push(n.PopObject<Creature>() is { } c && ForkPlanes.CanTeleport(n.World, c, loc) ? 1 : 0);
        n.Push(1);
    }

    /// <summary>PlaneEntry (push the plane, then the index from 0; pops the entry, invalid past the end).</summary>
    [NwnxFunc("OpenWinter", "PlaneEntry")]
    static void PlaneEntry(NwnxCall n)
    {
        int index = n.PopInt();
        var entries = ForkPlaneRules.Of(n.World).Entries(n.PopString());
        n.PushObject(index >= 0 && index < entries.Count ? entries[index].Id : GameObject.InvalidId);
    }

    /// <summary>
    /// PlaneTravel (push the leader, the plane, the entry or an invalid object for the plane's own, the flags, the
    /// radius in metres; after it went the module's OW_ON_PLANE_ARRIVE script runs (request 148); pops 1 gone, -1 no such plane, -2 blocked, -3 unwilling, -4 a bad argument). Flags: 1 arrive at
    /// the entry exactly, 2 take the other players along, 4 a dimensional anchor doesn't hold, 8 only between the Material
    /// Plane and an Inner Plane (a gem dragon's planar travel; anywhere else -2).
    /// </summary>
    [NwnxFunc("OpenWinter", "PlaneTravel")]
    static void PlaneTravel(NwnxCall n)
    {
        float radius = n.PopFloat();
        int flags = n.PopInt();
        var entry = n.PopObject();
        string plane = n.PopString();
        if (n.PopObject<Creature>() is not { } leader || plane.Length == 0) { n.Push(ForkPlaneRules.BadArgument); return; }
        int result = ForkPlaneRules.Of(n.World).Travel(leader, plane, entry, flags, radius);
        if (result == ForkPlaneRules.Done) ForkPlaneRules.Arrived(n.World, leader, plane);
        n.Push(result);
    }

    /// <summary>
    /// SendHome (push the creature, the flags as PlaneTravel's; pops what PlaneTravel pops, or -5 when it is not extraplanar where it
    /// is): the creature goes back to the plane it is native to (ForkPlanes.HomeOf; a player to where it left the Material Plane).
    /// Request 456 item 30.
    /// </summary>
    [NwnxFunc("OpenWinter", "SendHome")]
    static void SendHome(NwnxCall n)
    {
        int flags = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(ForkPlaneRules.BadArgument); return; }
        if (!ForkPlanes.IsExtraplanar(n.World, c)) { n.Push(-5); return; }
        string home = ForkPlanes.HomeOf(n.World, c);
        int result = ForkPlaneRules.Of(n.World).Travel(c, home, null, flags, 0f);
        if (result == ForkPlaneRules.Done) ForkPlaneRules.Arrived(n.World, c, home);
        n.Push(result);
    }

    /// <summary>PlaneDestinationCount (push the creature; pops the status, then the length of its "where to" list).</summary>
    [NwnxFunc("OpenWinter", "PlaneDestinationCount")]
    static void PlaneDestinationCount(NwnxCall n) =>
        Answer(n, n.PopObject<Creature>() is { } c ? ForkPlaneRules.Of(n.World).Destinations(c).Count : null);

    /// <summary>
    /// PlaneDestination (push the creature, then the index from 0; pops the status, then the plane, the entry (invalid =
    /// the plane's own) and the name to show). What a destination panel lists; the choice goes to PlaneTravel.
    /// </summary>
    [NwnxFunc("OpenWinter", "PlaneDestination")]
    static void PlaneDestinationAt(NwnxCall n)
    {
        int index = n.PopInt();
        var list = n.PopObject<Creature>() is { } c ? ForkPlaneRules.Of(n.World).Destinations(c) : [];
        bool found = index >= 0 && index < list.Count;
        var d = found ? list[index] : default;
        n.Push(d.Name ?? "");
        n.PushObject(d.Entry?.Id ?? GameObject.InvalidId);
        n.Push(d.Plane ?? "");
        n.Push(found ? 1 : 2);
    }

    /// <summary>AbilityPoints (push the creature, the ability 0-5, the kind 0 damage, 1 drain, 2 both; pops OW_YES, then the points). Request 563 item 3.</summary>
    [NwnxFunc("OpenWinter", "AbilityPoints")]
    static void AbilityPointsCall(NwnxCall n)
    {
        int kind = n.PopInt(), ability = n.PopInt();
        var c = n.PopObject<Creature>();
        int points = c == null || ability is < 0 or > 5 ? 0
            : (kind != 1 ? ForkAbilityRecovery.Points(c, ability, false) : 0) + (kind != 0 ? ForkAbilityRecovery.Points(c, ability, true) : 0);
        n.Push(points);
        n.Push(1);
    }

    /// <summary>HealAbilityDamage (push the creature, the ability 0-5 or -1 for each, the points; pops OW_YES, then the points healed; drain is never healed). Request 563 item 3.</summary>
    [NwnxFunc("OpenWinter", "HealAbilityDamage")]
    static void HealAbilityDamageCall(NwnxCall n)
    {
        int points = n.PopInt(), ability = n.PopInt();
        int healed = 0;
        if (n.PopObject<Creature>() is { } c)
            healed = ability < 0 ? ForkAbilityRecovery.Recover(n.World, c, points) : ForkAbilityRecovery.Heal(n.World, c, ability, points);
        n.Push(healed);
        n.Push(1);
    }
}
