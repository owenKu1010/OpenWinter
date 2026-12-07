using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The body places a linked soulmeld takes over (Magic of Incarnum p.51): while a soulmeld is linked to a chakra, the magic
/// items worn at that place do nothing. It turns their properties off with <see cref="ForkItemSuppression"/> for ten
/// seconds at a time and renews it every couple of seconds while the link lasts and the item is worn there, so an item
/// taken off, given away or left behind works again by itself, and a swapped helmet is looked at again. The soulmelds and links are the creature's own local
/// ints (<see cref="ForkIncarnum.ShapedMelds"/>), so a loaded game takes it up again by itself.
/// </summary>
public sealed class ForkIncarnumLinks : IWorldSystem
{
    /// <summary>Item local int: the creature whose soulmeld link keeps this item's properties off.</summary>
    public const string ByLocal = "OW_INC_LINKED_BY";
    const float Tick = 2f, Rescan = 30f, Hold = 10f;

    readonly World _world;
    readonly HashSet<uint> _creatures = new();
    float _tick, _rescan = Rescan;

    public ForkIncarnumLinks(World world) { _world = world; }
    public int Order => 57;

    public void Step(float dt)
    {
        if ((_rescan += dt) >= Rescan)
        {
            _rescan = 0;
            foreach (var o in _world.AllObjects)
                if (o is Creature c && (c.Locals.Ints.ContainsKey(ForkIncarnum.LocalCount) || HasMarked(c))) _creatures.Add(c.Id);
        }
        if (_creatures.Count == 0 || (_tick += dt) < Tick) return;
        _tick = 0;
        foreach (uint id in _creatures.ToList())
            if (_world.Get<Creature>(id) is not { IsDestroyed: false } c) _creatures.Remove(id);
            else if (!Reconcile(c)) _creatures.Remove(id);
    }

    static bool HasMarked(Creature c) => c.Equipment.Values.Any(i => i.Locals.Ints.ContainsKey(ByLocal));

    /// <summary>
    /// Makes the creature's worn items match its links: the magic of what is at a linked place off, what is not (any more) back on.
    /// False when there is nothing more to watch (no soulmelds, no item still held off).
    /// </summary>
    public bool Reconcile(Creature c)
    {
        ForkIncarnum.Enforce(_world, c);
        if (ForkIncarnum.Enabled(_world)) ForkIncarnum.Trim(_world, c);   // the pool may have shrunk (Psycarnum Crystal: the psicrystal moved away)
        ForkIncarnum.ApplyBonuses(_world, c);
        // Share Soulmeld: the familiar or companion takes the soulmelds while within 5 feet, and loses them when not.
        foreach (var partner in ForkIncarnum.SharePartners(_world, c)) ForkIncarnum.ApplyBonuses(_world, partner);
        var linked = ForkIncarnum.Enabled(_world) ? ForkIncarnum.LinkedBody(c) & ~ForkIncarnum.SplitChakras(_world, c) : ForkIncarnum.Chakra.None;
        var places = new List<(int Slot, int BaseItem)>();
        foreach (var k in Enum.GetValues<ForkIncarnum.Chakra>())
            if (k != ForkIncarnum.Chakra.None && k != ForkIncarnum.Chakra.Totem && (linked & k) != 0 && ForkIncarnum.PlaceOf(_world, k) is { Slot: >= 0 } p)
                places.Add(p);
        var suppression = _world.System<ForkItemSuppression>();
        bool watching = linked != ForkIncarnum.Chakra.None;
        var worn = new HashSet<uint>();
        foreach (var (slot, item) in c.Equipment)
        {
            bool blocked = places.Any(p => EquipSlot.Bit(p.Slot) == slot && (p.BaseItem < 0 || p.BaseItem == item.BaseItem));
            bool ours = item.Locals.Ints.GetValueOrDefault(ByLocal) == (int)c.Id + 1;
            if (blocked)
            {
                worn.Add(item.Id);
                if (item.Properties.Count > 0) { item.Locals.Ints[ByLocal] = (int)c.Id + 1; suppression.Suppress(item, Hold); }
            }
            else if (ours) Release(suppression, item);
        }
        // Taken off (or given away) while it was held: let it work again.
        foreach (var item in c.Inventory)
            if (!worn.Contains(item.Id) && item.Locals.Ints.GetValueOrDefault(ByLocal) == (int)c.Id + 1) Release(suppression, item);
        foreach (var item in c.Equipment.Values)
            if (!worn.Contains(item.Id) && item.Locals.Ints.GetValueOrDefault(ByLocal) == (int)c.Id + 1) Release(suppression, item);
        if (watching) _creatures.Add(c.Id);
        return watching || c.Locals.Ints.ContainsKey(ForkIncarnum.LocalCount);
    }

    static void Release(ForkItemSuppression suppression, Item item)
    {
        item.Locals.Ints.Remove(ByLocal);
        suppression.Lift(item);
    }
}
