using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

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
    public const string UntilLocal = "OW_SUPPRESSED_UNTIL", QuenchLocal = "OW_QUENCHED_UNTIL";
    const float Tick = 1f, Rescan = 30f;

    readonly World _world;
    readonly HashSet<uint> _items = new();
    float _tick, _rescan = Rescan;

    public ForkItemSuppression(World world) { _world = world; }
    public int Order => 56;

    public static bool Suppressed(World w, Item item) => item.Locals.Ints.GetValueOrDefault(UntilLocal) > w.GameTime;

    /// <summary>Request 748: whether the item's fire is quenched (its other properties work).</summary>
    public static bool Quenched(World w, Item item) => item.Locals.Ints.GetValueOrDefault(QuenchLocal) > w.GameTime;

    /// <summary>
    /// A property that makes or controls fire (quench, PHB p.267): fire damage on hit, and a cast or on-hit spell with the Fire
    /// descriptor. Protection from fire is not one.
    /// </summary>
    public static bool IsFire(World w, ItemProperty p)
    {
        const int DamageBonus = 16, VsGroup = 17, VsRace = 18, VsAlign = 19, OnHitSpell = 82, Fire = 10;
        return p.Type switch
        {
            DamageBonus => p.SubType == Fire,
            VsGroup or VsRace or VsAlign => p.Param1Value == Fire,
            ItemRules.PropCastSpell => FireSpell(w, "iprp_spells", p.SubType),
            OnHitSpell => FireSpell(w, "iprp_onhitspell", p.SubType),
            _ => false,
        };
    }

    static bool FireSpell(World w, string table, int row) =>
        row >= 0 && ForkSpellDescriptors.Has(w, null, w.Resources.TwoDA(table).GetInt(row, "SpellIndex", -1), "Fire");

    /// <summary>Suppresses the item's properties for <paramref name="seconds"/> (a longer one already running stays). 0 or less lifts it.</summary>
    public void Suppress(Item item, float seconds) => Start(item, UntilLocal, seconds);

    /// <summary>Request 748: quenches only the item's fire; returns how many of its properties are fire (none: nothing is done).</summary>
    public int Quench(Item item, float seconds)
    {
        int fire = item.Properties.Count(p => IsFire(_world, p));
        if (fire > 0 || seconds <= 0) Start(item, QuenchLocal, seconds);
        return fire;
    }

    void Start(Item item, string local, float seconds)
    {
        if (seconds <= 0)
        {
            if (!item.Locals.Ints.Remove(local)) return;
        }
        else
        {
            int until = (int)Math.Ceiling(_world.GameTime + seconds);
            if (item.Locals.Ints.GetValueOrDefault(local) < until) item.Locals.Ints[local] = until;
            _items.Add(item.Id);
        }
        Apply(item);
        _world.MarkChanged(item);
    }

    /// <summary>Gives the item all its properties back.</summary>
    public void Lift(Item item)
    {
        bool was = item.Locals.Ints.Remove(UntilLocal) | item.Locals.Ints.Remove(QuenchLocal);
        _items.Remove(item.Id);
        if (!was) return;
        Apply(item);
        _world.MarkChanged(item);
    }

    void Apply(Item item)
    {
        bool all = Suppressed(_world, item), fire = Quenched(_world, item);
        foreach (var p in item.Properties)
            if (all || fire && IsFire(_world, p)) ItemPropertyEffects.Suppress(p);
            else ItemPropertyEffects.Restore(p);
    }

    public void Step(float dt)
    {
        // Now and then look for suppressed items this system doesn't know of (a loaded game).
        if ((_rescan += dt) >= Rescan)
        {
            _rescan = 0;
            foreach (var o in _world.AllObjects)
                if (o is Item i && (i.Locals.Ints.ContainsKey(UntilLocal) || i.Locals.Ints.ContainsKey(QuenchLocal))) _items.Add(i.Id);
        }
        if (_items.Count == 0 || (_tick += dt) < Tick) return;
        _tick = 0;
        foreach (uint id in _items.ToList())
        {
            if (_world.Get<Item>(id) is not { } item) { _items.Remove(id); continue; }
            if (!Suppressed(_world, item) && !Quenched(_world, item)) { Lift(item); continue; }
            if (!Suppressed(_world, item)) item.Locals.Ints.Remove(UntilLocal);
            if (!Quenched(_world, item)) item.Locals.Ints.Remove(QuenchLocal);
            // Taking it off and putting it back on, or a property added meanwhile: still off.
            Apply(item);
        }
    }
}
