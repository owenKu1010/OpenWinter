using OpenWinter.Game.Objects;
using Mounts = OpenWinter.Game.Rules.ForkOwnedMounts;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 718, become_mount (Weapons of Legacy): on command the legacy item becomes a mount, a pony for a Small holder and a
/// light horse for others (rows of fork_mountshop by Label), until commanded back. The item stays with the holder but can't be
/// put on, and while it is a mount no other ability of it works. The mount is one of <see cref="ForkOwnedMounts"/> that can't be
/// stabled, trained or outfitted; if it dies the item is itself again.
/// </summary>
public static partial class LegacyAbilities
{
    /// <summary>Item local int: the id of the mount the item is now.</summary>
    public const string MountedLocal = "OW_LEG_MOUNTED";
    const string MountCode = "become_mount";

    public static bool IsMounted(Item item) => item.Locals.Ints.GetValueOrDefault(MountedLocal) > 0;

    static string BecomeMount(World w, Creature c, Item item, Action spend)
    {
        int id = item.Locals.Ints.GetValueOrDefault(MountedLocal);
        if (id > 0)
        {
            Mounts.Dismiss(w, c, id);
            Keep(item, MountedLocal, 0);
            spend();
            Apply(w, c);
            return "";
        }
        if (!Mounts.On(w) || c.Area == null) return "You can't do that now.";
        string label = CreatureRules.CreatureSize(w, c) <= 2 ? "pony" : "light_horse";
        int row = w.Resources.TwoDA(Mounts.Table).Find("Label", label);
        if (row < 0 || (id = Mounts.Conjure(w, c, row)) <= 0) return "Something it needs isn't in the game yet.";
        if (c.Equipment.ContainsValue(item)) w.Inventory.Unequip(c, item, force: true);
        Keep(item, MountedLocal, id);
        spend();
        Apply(w, c);
        return "";
    }

    /// <summary>The mount the holder's item had become is gone (it died): the item is itself again.</summary>
    public static void MountGone(World w, Creature c, int id)
    {
        foreach (var item in c.Equipment.Values.Concat(c.Inventory).Where(i => i.Locals.Ints.GetValueOrDefault(MountedLocal) == id).ToList())
            Keep(item, MountedLocal, 0);
        ApplyLater(w, c, 0.5f);
    }
}
