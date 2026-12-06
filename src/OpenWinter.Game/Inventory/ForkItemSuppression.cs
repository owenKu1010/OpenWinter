using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// An item whose magical properties are suppressed for a while (request 116: Dispel Magic or Dispel Psionics on an item,
/// PHB p.223, XPH p.92: 1d4 rounds). <see cref="Suppress"/> sets the item's local int <see cref="UntilLocal"/> (game time,
/// seconds) and turns every property off the way an NWNX subscriber does (<see cref="ItemPropertyEffects"/>): the wearer's
/// bonuses, immunities, the weapon's enhancement, on-hit and damage properties all stop counting. When the time is up the
/// properties come back. The local is saved, so a suppression carries over a saved game. Both rule sets alike.
/// </summary>
public sealed class ForkItemSuppression : IWorldSystem
{
    /// <summary>Item local int: the game time (seconds) its properties are suppressed until.</summary>
    public const string UntilLocal = "OW_SUPPRESSED_UNTIL";
    const float Tick = 1f, Rescan = 30f;

    readonly World _world;
    readonly HashSet<uint> _items = new();
    float _tick, _rescan = Rescan;

    public ForkItemSuppression(World world) { _world = world; }
    public int Order => 56;

    public static bool Suppressed(World w, Item item) => item.Locals.Ints.GetValueOrDefault(UntilLocal) > w.GameTime;

    /// <summary>Suppresses the item's properties for <paramref name="seconds"/> (a longer one already running stays). 0 or less lifts it.</summary>
    public void Suppress(Item item, float seconds)
    {
        if (seconds <= 0) { Lift(item); return; }
        int until = (int)Math.Ceiling(_world.GameTime + seconds);
        if (item.Locals.Ints.GetValueOrDefault(UntilLocal) < until) item.Locals.Ints[UntilLocal] = until;
        _items.Add(item.Id);
        foreach (var p in item.Properties) ItemPropertyEffects.Suppress(p);
        _world.MarkChanged(item);
    }

    /// <summary>Gives the item its properties back.</summary>
    public void Lift(Item item)
    {
        bool was = item.Locals.Ints.Remove(UntilLocal);
        _items.Remove(item.Id);
        if (!was) return;
        foreach (var p in item.Properties) ItemPropertyEffects.Restore(p);
        _world.MarkChanged(item);
    }

    public void Step(float dt)
    {
        // Now and then look for suppressed items this system doesn't know of (a loaded game).
        if ((_rescan += dt) >= Rescan)
        {
            _rescan = 0;
            foreach (var o in _world.AllObjects)
                if (o is Item i && i.Locals.Ints.ContainsKey(UntilLocal)) _items.Add(i.Id);
        }
        if (_items.Count == 0 || (_tick += dt) < Tick) return;
        _tick = 0;
        foreach (uint id in _items.ToList())
        {
            if (_world.Get<Item>(id) is not { } item) { _items.Remove(id); continue; }
            if (!Suppressed(_world, item)) { Lift(item); continue; }
            // Taking it off and putting it back on, or a property added meanwhile: still off.
            foreach (var p in item.Properties) ItemPropertyEffects.Suppress(p);
        }
    }
}
