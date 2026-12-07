using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 734 item 3 (PHB p.274 Scrying, also used by nightmare): the connection a caster holds to its target: a likeness or
/// picture, a possession or garment, a body part, lock of hair or bit of nail (<see cref="ForkScryKnowledge"/> has the save
/// modifiers). An item is a possession of whoever wore it or carried it and parted with it (stolen, given, dropped, sold,
/// looted). A likeness and a body part are what a script says they are (<see cref="Set"/>).
/// </summary>
public static class ForkConnections
{
    /// <summary>Item local string: the creatures whose possession it has been, newest last, one per line.</summary>
    public const string OwnersLocal = "OW_OWNED_BY";
    /// <summary>Item local int prefix + a creature's identity: the OW_CONNECTION_* a script gave the item to it.</summary>
    public const string LinkPrefix = "OW_LINK_";
    const int MaxOwners = 8;

    static string Identity(World w, Creature c) => (c.Tag + "/" + ForkKnownCreatures.NameOf(w, c)).Replace('\n', ' ');

    /// <summary>The creature wore the item or parted with it.</summary>
    internal static void Owned(World w, Creature by, Item item)
    {
        string who = Identity(w, by);
        var owners = (item.Locals.Strings.GetValueOrDefault(OwnersLocal) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (owners.Count > 0 && owners[^1] == who) return;
        owners.Remove(who);
        owners.Add(who);
        if (owners.Count > MaxOwners) owners.RemoveRange(0, owners.Count - MaxOwners);
        item.Locals.Strings[OwnersLocal] = string.Join('\n', owners);
        item.Locals.Touch(OwnersLocal);
    }

    /// <summary>Makes the item a likeness, possession or body part of <paramref name="of"/> (0 takes that back).</summary>
    public static void Set(World w, Item item, Creature of, int connection)
    {
        string key = LinkPrefix + Identity(w, of);
        if (connection <= ForkScryKnowledge.NoConnection) item.Locals.Ints.Remove(key);
        else item.Locals.Ints[key] = Math.Min(connection, ForkScryKnowledge.BodyPart);
        item.Locals.Touch(key);
    }

    /// <summary>What this item is to <paramref name="of"/>.</summary>
    public static int Of(World w, Item item, Creature of)
    {
        string who = Identity(w, of);
        int set = item.Locals.Ints.GetValueOrDefault(LinkPrefix + who);
        if (set < ForkScryKnowledge.Possession && (item.Locals.Strings.GetValueOrDefault(OwnersLocal) ?? "").Split('\n').Contains(who))
            return ForkScryKnowledge.Possession;
        return set;
    }

    /// <summary>The strongest connection among what the viewer carries and wears, bags included.</summary>
    public static int Held(World w, Creature viewer, Creature target)
    {
        if (viewer == target) return ForkScryKnowledge.NoConnection;
        int best = ForkScryKnowledge.NoConnection;
        void Look(Item item)
        {
            best = Math.Max(best, Of(w, item, target));
            foreach (var inside in item.Inventory) Look(inside);
        }
        foreach (var item in viewer.Equipment.Values.Concat(viewer.Inventory)) Look(item);
        return best;
    }

    /// <summary>ScryConnection (push the viewer, the target; pops the strongest connection the viewer holds).</summary>
    [NwnxFunc("OpenWinter", "ScryConnection")]
    static void HeldCall(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var viewer = n.PopObject<Creature>();
        n.Push(viewer == null || target == null ? 0 : Held(n.World, viewer, target));
    }

    /// <summary>ItemConnection (push the item, the creature, the connection to set or -1 to only ask; pops what the item is to it).</summary>
    [NwnxFunc("OpenWinter", "ItemConnection")]
    static void ItemCall(NwnxCall n)
    {
        int set = n.PopInt();
        var of = n.PopObject<Creature>();
        var item = n.PopObject<Item>();
        if (item == null || of == null) { n.Push(0); return; }
        if (set >= 0) Set(n.World, item, of, set);
        n.Push(Of(n.World, item, of));
    }
}
