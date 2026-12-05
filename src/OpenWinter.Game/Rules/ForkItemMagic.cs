using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Taking the magic out of an item (request 432 item 3; PHB Mordenkainen's Disjunction: an item that fails its Will save becomes a
/// mundane item for good). Both rule sets: the engine only does the stripping, the spell script rolls the save, the artifact
/// exception and the Antimagic area. Every item property goes, the temporary ones too; the base item, its appearance and the
/// plain armor class of armor stay (enhancement bonuses are properties, so they go). Returns how many were taken off.
/// </summary>
public static class ForkItemMagic
{
    public static int Strip(World w, Item item)
    {
        if (item.IsDestroyed || item.Properties.Count == 0) return 0;
        int before = w.Inventory.Rules.GoldValue(item);
        var gone = item.Properties.ToList();
        item.Properties.Clear();
        item.Reprice();
        item.HeldValue = before;
        item.HeldAt = w.Time;
        item.RemovedProperties = gone;
        w.MarkChanged(item);
        return gone.Count;
    }
}
