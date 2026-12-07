using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Things out of the time stream for a while (request 577 item 2, XPH Time Hop style removals): an item lying on the ground or a placeable
/// of no more than a weight limit (300 pounds by default) goes where nobody sees or touches it, and is back in place when the time is up.
/// It stays in its area (so it is saved with it): it is put on the layer <see cref="ForkPlaneLayer.OutOfTime"/>, which no one perceives
/// (the clients are not sent it) or touches (no pick-up, use, attack or spell), and a placeable's footprint stops blocking walkers.
/// A placeable has no weight of its own: the script gives it as the int local <see cref="WeightLocal"/> (pounds), and one without it
/// is too heavy to be moved.
/// </summary>
public sealed class ForkOutOfTime : IWorldSystem
{
    /// <summary>Object ints: the second (game time) it is back; the layer it was on before.</summary>
    public const string UntilLocal = "OW_OOT_UNTIL", PreviousLocal = "OW_OOT_PREV";
    /// <summary>Placeable int: its weight in pounds (a script sets it).</summary>
    public const string WeightLocal = "OW_WEIGHT_LB";
    public const int Done = 1, NotAThing = -1, TooHeavy = -2, NoTime = -3;
    public const int DefaultPounds = 300;

    readonly World _world;
    readonly HashSet<uint> _out = new();
    bool _scanned;
    float _wait;

    public ForkOutOfTime(World world) { _world = world; }
    public int Order => 59;

    /// <summary>The weight of the thing in pounds, or -1 when it has no known weight.</summary>
    public static int Pounds(World w, GameObject o) => o switch
    {
        Item item => (CreatureRules.ItemWeight(w, item) + 9) / 10,
        Placeable p when !p.Static && p.Locals.Ints.TryGetValue(WeightLocal, out int lb) => lb + p.Inventory.Sum(i => (CreatureRules.ItemWeight(w, i) + 9) / 10),
        _ => -1,
    };

    public static bool IsOut(GameObject? o) => o != null && o.Locals.Ints.ContainsKey(UntilLocal);

    /// <summary>
    /// Takes the thing out of the time stream for <paramref name="seconds"/> (again while out: the time is set anew). <see cref="Done"/>,
    /// <see cref="NotAThing"/> (a creature, a door, an item somebody carries, or no area), <see cref="TooHeavy"/> (over the limit, no weight known, or a static placeable)
    /// or <see cref="NoTime"/>.
    /// </summary>
    public int Take(GameObject? o, float seconds, int maxPounds = DefaultPounds)
    {
        if (o is not (Item or Placeable) || o.IsDestroyed || o.Area == null || o is Item { Possessor: not GameObject.InvalidId }) return NotAThing;
        if (!(seconds > 0)) return NoTime;
        int lb = Pounds(_world, o);
        if (lb < 0 || lb > maxPounds) return TooHeavy;
        var ints = o.Locals.Ints;
        if (!ints.ContainsKey(UntilLocal))
        {
            ints[PreviousLocal] = ints.GetValueOrDefault(ForkPlaneLayer.Local);
            ints[ForkPlaneLayer.Local] = ForkPlaneLayer.OutOfTime;
            o.Locals.Touch(ForkPlaneLayer.Local);
            o.Locals.Touch(PreviousLocal);
            if (o is Placeable && o.Area.Walkmesh.HasOwner((int)o.Id)) o.Area.Walkmesh.SetOwnerEnabled((int)o.Id, false);
        }
        ints[UntilLocal] = (int)Math.Ceiling(_world.Time + seconds);
        o.Locals.Touch(UntilLocal);
        _out.Add(o.Id);
        _world.MarkChanged(o);
        return Done;
    }

    /// <summary>Puts the thing back now. False when it was not out.</summary>
    public bool Return(GameObject? o)
    {
        if (o == null || !o.Locals.Ints.Remove(UntilLocal)) return false;
        int prev = o.Locals.Ints.GetValueOrDefault(PreviousLocal);
        o.Locals.Ints.Remove(PreviousLocal);
        if (prev == 0) o.Locals.Ints.Remove(ForkPlaneLayer.Local); else o.Locals.Ints[ForkPlaneLayer.Local] = prev;
        o.Locals.Touch(UntilLocal);
        o.Locals.Touch(PreviousLocal);
        o.Locals.Touch(ForkPlaneLayer.Local);
        if (o is Placeable && o.Area != null && o.Area.Walkmesh.HasOwner((int)o.Id)) o.Area.Walkmesh.SetOwnerEnabled((int)o.Id, true);
        _out.Remove(o.Id);
        _world.MarkChanged(o);
        return true;
    }

    public void Step(float dt)
    {
        if (!_scanned)
        {
            // After loading a game: whatever is still out.
            _scanned = true;
            foreach (var o in _world.AllObjects.ToList())
                if (o is Item or Placeable && IsOut(o)) { _out.Add(o.Id); if (o is Placeable && o.Area != null && o.Area.Walkmesh.HasOwner((int)o.Id)) o.Area.Walkmesh.SetOwnerEnabled((int)o.Id, false); }
        }
        if (_out.Count == 0 || (_wait += dt) < 0.5f) return;
        _wait = 0;
        foreach (var id in _out.ToList())
        {
            var o = _world.Get(id);
            if (o == null || o.IsDestroyed) _out.Remove(id);
            else if (o.Locals.Ints.GetValueOrDefault(UntilLocal) is var until && _world.Time >= until) Return(o);
        }
    }
}
