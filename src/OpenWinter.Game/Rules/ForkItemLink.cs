using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 319: an item that is tied to a creature — a likeness of it, something it owned, a part of its body (XPH Remote
/// Viewing, PHB Scrying: their holder reaches that creature more easily). Both rule sets. Kept in the item's locals
/// <see cref="CreatureLocal"/> (object id|tag|name) and <see cref="KindLocal"/>, so saved with the item. Only scripts
/// set it.
/// </summary>
public static class ForkItemLink
{
    public const string CreatureLocal = "OW_LINK_CREATURE", KindLocal = "OW_LINK_KIND";
    /// <summary>The kinds, a closer tie the higher.</summary>
    public const int None = 0, Likeness = 1, Possession = 2, Body = 3;

    /// <summary>Ties an item to a creature, or (kind 0) unties it. False when it can't.</summary>
    public static bool Set(World w, Item item, Creature? c, int kind)
    {
        if (kind == None)
        {
            item.Locals.Strings.Remove(CreatureLocal);
            item.Locals.Ints.Remove(KindLocal);
        }
        else
        {
            if (c == null || kind is < Likeness or > Body) return false;
            item.Locals.Strings[CreatureLocal] = $"{c.Id}|{c.Tag.Replace('|', '/')}|{ForkKnownCreatures.NameOf(w, c)}";
            item.Locals.Ints[KindLocal] = kind;
        }
        item.Locals.Touch(CreatureLocal);
        item.Locals.Touch(KindLocal);
        return true;
    }

    static ForkKnownCreatures.Known? Read(Item item)
    {
        string[] bits = item.Locals.Strings.GetValueOrDefault(CreatureLocal, "").Split('|', 3);
        return bits.Length == 3 && uint.TryParse(bits[0], out uint id) ? new(id, bits[1], bits[2]) : null;
    }

    /// <summary>The creature the item is tied to, when it can be found in the running module.</summary>
    public static Creature? Of(World w, Item item) => Read(item) is { } k ? ForkKnownCreatures.Find(w, k) : null;

    /// <summary>How the item is tied to this creature (0: not).</summary>
    public static int KindFor(World w, Item item, Creature c)
    {
        if (Read(item) is not { } k) return None;
        // A player's character may have no tag: after a load it is told by its name.
        bool same = ForkKnownCreatures.Find(w, k) == c || (k.Tag.Length == 0 && c.IsPC && c.Tag.Length == 0 && ForkKnownCreatures.NameOf(w, c) == k.Name);
        return same ? Math.Clamp(item.Locals.Ints.GetValueOrDefault(KindLocal), None, Body) : None;
    }

    /// <summary>The closest tie to the target among what the holder carries and wears (0: none).</summary>
    public static int Best(World w, Creature holder, Creature target) =>
        holder.Inventory.SelectMany(i => i.Inventory.Prepend(i)).Concat(holder.Equipment.Values).Select(i => KindFor(w, i, target)).DefaultIfEmpty(None).Max();

    /// <summary>ItemLinkSet (push the item, the creature, the kind; pops 1 when done, 2 when it can't).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ItemLinkSet")]
    static void SetCall(Nwnx.NwnxCall n)
    {
        int kind = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(n.PopObject<Item>() is { } item && Set(n.World, item, c, kind) ? 1 : 2);
    }

    /// <summary>ItemLinkCreature (push the item; pops the creature it is tied to, or OBJECT_INVALID).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ItemLinkCreature")]
    static void CreatureCall(Nwnx.NwnxCall n) =>
        n.Push(Nwnx.NwnxValue.Object(n.PopObject<Item>() is { } item && Of(n.World, item) is { } c ? c.Id : GameObject.InvalidId));

    /// <summary>ItemLinkKind (push the item or a holder, the creature; pops the kind of tie, 0 none).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ItemLinkKind")]
    static void KindCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        var o = n.PopObject();
        n.Push(c == null ? None : o switch { Item i => KindFor(n.World, i, c), Creature h => Best(n.World, h, c), _ => None });
    }
}
