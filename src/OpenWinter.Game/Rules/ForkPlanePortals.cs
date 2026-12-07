using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Portals and planar merchants set up on placeables by locals alone, no script (DMG 3.5 p.150 "Planar Portals"; the
/// Outlands' gate-towns, p.165; Sigil's door-portals and their keys). Used (clicked) by a creature:
/// <list type="bullet">
/// <item>local string OW_PLANE_PORTAL = a plane: takes the user, and the players of its party within 15 m, there, as
/// greater plane shift does: onto the entry whose tag is the local string OW_PLANE_PORTAL_TO when set, else the plane's
/// first entry. A portal that wants a key (local string OW_PLANE_PORTAL_KEY = an item's tag; a portal key may be any
/// object, p.150) opens only for one who carries it. Anchors and the planes' bonds hold as for any plane travel.
/// With the local string OW_PLANE_PORTAL_AREA = an area blueprint, the portal leads into that area, made from the
/// blueprint the first time when the module has none of it (as CreateArea does; it is then on the portal's plane unless
/// its own OW_PLANE says otherwise): onto the OW_PLANE_PORTAL_TO waypoint there, else its first waypoint. So a place such
/// as Sigil can be reached only by its portals, not by plane shift (its waypoints need not be plane entries).</item>
/// <item>local string OW_PLANE_STORE = a store's tag: opens that store (the nearest of the tag, in the same area first)
/// to a player, as a merchant does.</item>
/// <item>local int OW_PLANE_UNBIND = a price in gold: a spellcasting service (PH p.132: caster level x spell level x 10 gp,
/// and 5 gp a point of the XP the spell costs) that casts wish for one bound to Hades or Elysium, taking the price.</item>
/// </list>
/// Either way the placeable's OnUsed runs after, as for any placeable.
/// A store with the local string OW_PLANE_STOCK (blueprints with ";" between) is given one of each, in unlimited number,
/// once (store int OW_PLANE_STOCKED): the planar merchants' wares, such as the planes' special materials. Under any rules.
/// </summary>
public static class ForkPlanePortals
{
    public const string PortalLocal = "OW_PLANE_PORTAL", ToLocal = "OW_PLANE_PORTAL_TO", KeyLocal = "OW_PLANE_PORTAL_KEY",
        AreaLocal = "OW_PLANE_PORTAL_AREA";
    public const string UnbindLocal = "OW_PLANE_UNBIND";
    public const string StoreLocal = "OW_PLANE_STORE", StockLocal = "OW_PLANE_STOCK", StockedLocal = "OW_PLANE_STOCKED";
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
        if (p.Locals.Ints.GetValueOrDefault(UnbindLocal) is > 0 and var price)
        {
            Unbind(w, by, price);
            return true;
        }
        if (p.Locals.Strings.GetValueOrDefault(PortalLocal) is not { Length: > 0 } plane) return false;
        if (p.Locals.Strings.GetValueOrDefault(KeyLocal) is { Length: > 0 } key && w.Inventory.FindByTag(by, key) == null)
        {
            Tell(w, by, "The portal does not open: it wants its key.");
            return true;
        }
        string to = p.Locals.Strings.GetValueOrDefault(ToLocal) ?? "";
        GameObject? entry;
        if (p.Locals.Strings.GetValueOrDefault(AreaLocal) is { Length: > 0 } blueprint)
        {
            if (Place(w, blueprint, plane) is not { } area)
            {
                Tell(w, by, "The portal leads nowhere.");
                return true;
            }
            var marks = area.Objects.OfType<Waypoint>().Where(o => !o.IsDestroyed).ToList();
            entry = marks.FirstOrDefault(o => to.Length > 0 && o.Tag.Equals(to, StringComparison.OrdinalIgnoreCase)) ?? marks.FirstOrDefault();
            if (entry == null)
            {
                Tell(w, by, "The portal leads nowhere.");
                return true;
            }
        }
        else entry = to.Length > 0 ? w.ByTag(to).FirstOrDefault(o => o.Area != null && !o.IsDestroyed) : null;
        var result = ForkPlanes.Travel(w, by, plane, entry, PlaneTravelFlags.Precise | PlaneTravelFlags.WithPlayers | PlaneTravelFlags.Portal, Reach);
        switch (result)
        {
            case PlaneTravelResult.Blocked: Tell(w, by, "Something holds you back from the portal."); break;
            case PlaneTravelResult.Unwilling: Tell(w, by, "You do not wish to leave this plane."); break;
            case PlaneTravelResult.NoSuchPlace: Tell(w, by, "The portal leads nowhere."); break;
        }
        return true;
    }

    /// <summary>A bought wish for one a plane holds: pays the price and frees; says why not.</summary>
    static void Unbind(World w, Creature by, int price)
    {
        if (ForkPlaneHazards.TrappedOn(by) == null) Tell(w, by, "Nothing holds you here: there is nothing to undo.");
        else if (by.Gold < price) Tell(w, by, "You do not have the gold a wish costs.");
        else if (w.Inventory.ChangeGold(by, -price))
        {
            ForkPlaneHazards.Free(by);
            Tell(w, by, "The plane's hold on you is broken: you remember who you were.");
        }
    }

    /// <summary>The module's area made from the blueprint, made now if there is none; null when the blueprint isn't there.</summary>
    public static Area? Place(World w, string blueprint, string plane)
    {
        if (w.Areas.FirstOrDefault(a => !a.IsDestroyed && (a.ResRef.Equals(blueprint, StringComparison.OrdinalIgnoreCase)
                || (a.SourceResRef ?? "").Equals(blueprint, StringComparison.OrdinalIgnoreCase))) is { } there) return there;
        if (WorldObjects.AreaInstancing.Create(w, blueprint, blueprint.ToUpperInvariant(), "") is not { } made) return null;
        if (made.Locals.Strings.GetValueOrDefault(ForkPlanes.PlaneLocal) is not { Length: > 0 })
        {
            made.Locals.Strings[ForkPlanes.PlaneLocal] = plane;
            made.Locals.Touch(ForkPlanes.PlaneLocal);
        }
        return made;
    }

    /// <summary>Puts a store's OW_PLANE_STOCK wares in it, once.</summary>
    public static void Stock(World w, Store s)
    {
        if (s.Area == null || s.Locals.Ints.GetValueOrDefault(StockedLocal) != 0
            || s.Locals.Strings.GetValueOrDefault(StockLocal) is not { Length: > 0 } list) return;
        s.Locals.Ints[StockedLocal] = 1;
        s.Locals.Touch(StockedLocal);
        foreach (var resref in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (w.Inventory.CreateOn(resref, s, 1, "") is { } item) item.Infinite = true;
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
