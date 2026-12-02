namespace OpenWinter.Client.Gameplay;

public static class ItemPowerChoice
{
    /// <summary>
    /// A shortcut that holds a whole item (property -1) with several powers cannot know which one is meant, and used to take
    /// the first, so the others could only be used from the inventory: it asks. A shortcut dragged from the item's own
    /// ring names its power (property 0 or more) and uses just that.
    /// </summary>
    public static bool Asks(bool paired, int property, int powers) => !paired && property < 0 && powers >= 2;
}
