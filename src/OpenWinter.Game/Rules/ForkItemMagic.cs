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
    public const string ArtifactLocal = "OW_ARTIFACT";

    /// <summary>Request 441 (3): whether the item is an artifact (its item local integer OW_ARTIFACT is not 0, or the Artifact column of its baseitems.2da row is).</summary>
    public static bool IsArtifact(World w, Item item) =>
        item.Locals.Ints.GetValueOrDefault(ArtifactLocal) != 0 || w.Resources.TwoDA("baseitems").GetInt(item.BaseItem, "Artifact", 0) != 0;

    /// <summary>Request 441 (3): whether the object stands in a place where magic fails (an Antimagic Field, see <see cref="NullField"/>); an item counts where it lies or where its carrier stands.</summary>
    public static bool InAntimagic(World w, GameObject o)
    {
        var at = o is Item { Possessor: var p } && p != GameObject.InvalidId && w.Get(p) is { } holder ? holder : o;
        return NullField.Magic(w, at.Area, at.Position);
    }

    /// <summary>Request 584 (b): whether an Antimagic Field touches the item: not a non-magic one (<see cref="ForkMaterial.NonMagic"/>, local OW_NONMAGIC).</summary>
    public static bool AffectedByAntimagic(World w, Item item) => !ForkMaterial.NonMagic(w, item) && InAntimagic(w, item);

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
