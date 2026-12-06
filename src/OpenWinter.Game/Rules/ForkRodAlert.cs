using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Rod of Alertness planted in the ground (DMG p.233, <see cref="ForkRods.Plant"/>): for ten minutes it feels every creature within 120 feet
/// of it that means the holder harm (a creature hostile to her whose attack is aimed at her) and tells her once for each. The rod is on the
/// ground, and the effect is over when ten minutes are (item int OW_ROD_PLANT_UNTIL, the world second) or when someone takes it up.
/// A planted rod found after a load is taken up at the next tick.
/// </summary>
public sealed class ForkRodAlert : IWorldSystem
{
    public const string UntilLocal = "OW_ROD_PLANT_UNTIL";
    public const int Minutes = 10;

    readonly World _w;
    readonly HashSet<uint> _rods = new();
    readonly Dictionary<uint, HashSet<uint>> _told = new();
    float _timer;
    bool _scanned;

    public ForkRodAlert(World w) => _w = w;
    public int Order => 107;

    public void Watch(Item rod) => _rods.Add(rod.Id);

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 2f;
        Tick();
    }

    /// <summary>The creatures hostile to the holder within the range of a point (nearest first).</summary>
    public static List<Creature> Hostiles(World w, Creature holder, Vector3 from, float range) =>
        (holder.Area?.Objects.OfType<Creature>() ?? [])
            .Where(o => o != holder && !o.IsDead && !o.IsDestroyed && Vector3.Distance(o.Position, from) <= range && (w.Factions.IsEnemy(o, holder) || w.Factions.IsEnemy(holder, o)))
            .OrderBy(o => Vector3.Distance(o.Position, from)).ToList();

    public void Tick()
    {
        if (!_scanned)
        {
            _scanned = true;
            foreach (var rod in _w.AllObjects.OfType<Item>()) if (rod.Locals.Ints.GetValueOrDefault(UntilLocal) != 0) _rods.Add(rod.Id);
        }
        foreach (uint id in _rods.ToList())
        {
            if (_w.Get<Item>(id) is not { IsDestroyed: false } rod || rod.Locals.Ints.GetValueOrDefault(UntilLocal) == 0) { _rods.Remove(id); _told.Remove(id); continue; }
            var holder = _w.Get<Creature>((uint)rod.Locals.Ints.GetValueOrDefault(ForkRods.HolderLocal));
            if (_w.Time >= rod.Locals.Ints[UntilLocal] || rod.Area == null || _w.Inventory.Owner(rod) != null || holder == null || holder.IsDestroyed)
            {
                rod.Locals.Ints.Remove(UntilLocal); rod.Locals.Touch(UntilLocal);
                rod.Locals.Ints.Remove(ForkRods.HolderLocal); rod.Locals.Touch(ForkRods.HolderLocal);
                _rods.Remove(id); _told.Remove(id);
                if (holder != null) _w.Output?.SendMessage(holder, "The rod is quiet again.");
                continue;
            }
            if (holder.IsDead || holder.Area != rod.Area) continue;
            var told = _told.TryGetValue(id, out var set) ? set : _told[id] = new HashSet<uint>();
            var combat = _w.System<CombatSystem>();
            foreach (var o in Hostiles(_w, holder, rod.Position, ForkRods.AlarmRange).Where(o => combat.AttemptedTarget(o) == holder.Id && told.Add(o.Id)))
            {
                _w.Output?.SendMessage(holder, "The rod shivers: someone means you harm.");
                _w.Output?.Notify("rod-detect", holder, new { kind = "alert", count = 1, nearest = Describe(rod.Position, o), list = new[] { Describe(rod.Position, o) } }, holder);
            }
        }
    }

    static object Describe(Vector3 from, Creature o)
    {
        var d = o.Position - from;
        return new { id = o.Id, bearing = (int)Math.Round((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360), distance = Math.Round(Vector3.Distance(o.Position, from), 1) };
    }
}
