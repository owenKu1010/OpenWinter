using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Portals and planar merchants set up on placeables by locals alone, no script (DMG 3.5 p.150 "Planar Portals"; the
/// Outlands' gate-towns, p.165; Sigil's door-portals and their keys). Used (clicked) by a creature:
/// <list type="bullet">
/// <item>local string OW_PLANE_PORTAL = a plane: takes the user, and the players of its party within 15 m, there, as
/// greater plane shift does: onto the entry whose tag is the local string OW_PLANE_PORTAL_TO when set, else the plane's
/// first entry. A portal that wants a key (local string OW_PLANE_PORTAL_KEY = an item's tag; a portal key may be any
/// object, p.150) opens only for one who carries it. Anchors and the planes' bonds hold as for any plane travel.</item>
/// <item>local string OW_PLANE_STORE = a store's tag: opens that store (the nearest of the tag, in the same area first)
/// to a player, as a merchant does.</item>
/// </list>
/// Either way the placeable's OnUsed runs after, as for any placeable.
/// </summary>
public static class ForkPlanePortals
{
    public const string PortalLocal = "OW_PLANE_PORTAL", ToLocal = "OW_PLANE_PORTAL_TO", KeyLocal = "OW_PLANE_PORTAL_KEY";
    public const string StoreLocal = "OW_PLANE_STORE";
    /// <summary>How near a party's players must be to go through with the one who uses the portal (metres).</summary>
    public const float Reach = 15f;

    /// <summary>What a placeable with these locals does when used; false when it has none of them.</summary>
    public static bool Use(World w, Placeable p, Creature by)
    {
        if (p.Locals.Strings.GetValueOrDefault(StoreLocal) is { Length: > 0 } storeTag)
        {
            if (by.IsPC && Store(w, p, storeTag) is { } store) w.Inventory.OpenStore(store, by, 0, 0);
            return true;
        }
        if (p.Locals.Strings.GetValueOrDefault(PortalLocal) is not { Length: > 0 } plane) return false;
        if (p.Locals.Strings.GetValueOrDefault(KeyLocal) is { Length: > 0 } key && w.Inventory.FindByTag(by, key) == null)
        {
            Tell(w, by, "The portal does not open: it wants its key.");
            return true;
        }
        GameObject? entry = p.Locals.Strings.GetValueOrDefault(ToLocal) is { Length: > 0 } to
            ? w.ByTag(to).FirstOrDefault(o => o.Area != null && !o.IsDestroyed) : null;
        var result = ForkPlanes.Travel(w, by, plane, entry, PlaneTravelFlags.Precise | PlaneTravelFlags.WithPlayers, Reach);
        switch (result)
        {
            case PlaneTravelResult.Blocked: Tell(w, by, "Something holds you back from the portal."); break;
            case PlaneTravelResult.Unwilling: Tell(w, by, "You do not wish to leave this plane."); break;
            case PlaneTravelResult.NoSuchPlace: Tell(w, by, "The portal leads nowhere."); break;
        }
        return true;
    }

    static Store? Store(World w, Placeable p, string tag)
    {
        var all = w.ByTag(tag).OfType<Store>().Where(s => !s.IsDestroyed).ToList();
        return all.Where(s => s.Area == p.Area).OrderBy(s => System.Numerics.Vector3.Distance(s.Position, p.Position)).FirstOrDefault()
            ?? all.FirstOrDefault();
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
