using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Immovable Rod's load (<see cref="ForkRods.ImmovableLoad"/>, 8,000 pounds in the book): every second the weight on each fixed rod is added up,
/// and when it is over the limit the rod lets go: it falls to the ground like a released rod and everyone on it is told. What counts as on the rod:
/// the creatures whose feet are within a metre of it sideways and up to a third of a metre above its height (their body by size, <see cref="BodyPounds"/>,
/// and what they carry), and the rod's item int OW_ROD_HANGS, the pounds something else hangs from it (a module's chandelier, a rope: the module sets it).
/// </summary>
public sealed class ForkRodLoad : IWorldSystem
{
    public const string HangsLocal = "OW_ROD_HANGS";
    public const float Reach = 1f, Above = 0.34f, Below = 0.2f;

    readonly World _w;
    readonly HashSet<uint> _rods = new();
    float _timer;
    bool _scanned;

    public ForkRodLoad(World w) => _w = w;
    public int Order => 107;

    /// <summary>A rod set fixed: it is watched from now (one found fixed after a load is taken up at the first tick).</summary>
    public void Watch(Item rod) => _rods.Add(rod.Id);

    /// <summary>A creature's body in pounds by size (NWN size 1 tiny to 5 huge; the book's typical weights; medium is the default).</summary>
    public static int BodyPounds(Creature c) => c.Size switch { <= 1 => 8, 2 => 60, 3 => 150, 4 => 2000, _ => 16000 };

    /// <summary>The pounds on this rod now: creatures standing on it (body and what they carry) and what hangs from it.</summary>
    public static int Load(World w, Item rod) => Load(w, rod, out _);

    public static int Load(World w, Item rod, out List<Creature> on)
    {
        on = new();
        int pounds = Math.Max(0, rod.Locals.Ints.GetValueOrDefault(HangsLocal));
        if (rod.Area is not { } area) return pounds;
        foreach (var c in area.Objects.OfType<Creature>())
        {
            if (c.IsDestroyed || c.IsDead) continue;
            if (Vector2.Distance(new Vector2(c.Position.X, c.Position.Y), new Vector2(rod.Position.X, rod.Position.Y)) > Reach) continue;
            float up = c.Position.Z - rod.Position.Z;
            if (up < -Below || up > Above) continue;
            on.Add(c);
            pounds += BodyPounds(c) + CreatureRules.CarriedWeight(w, c) / 10;
        }
        return pounds;
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 1f;
        Tick();
    }

    public void Tick()
    {
        if (!_scanned)
        {
            _scanned = true;
            foreach (var rod in _w.AllObjects.OfType<Item>())
                if (rod.Locals.Ints.GetValueOrDefault(ForkRods.FixedLocal) != 0) _rods.Add(rod.Id);
        }
        foreach (uint id in _rods.ToList())
        {
            if (_w.Get<Item>(id) is not { IsDestroyed: false } rod || rod.Locals.Ints.GetValueOrDefault(ForkRods.FixedLocal) == 0) { _rods.Remove(id); continue; }
            int load = Load(_w, rod, out var on);
            if (load <= ForkRods.ImmovableLoad) continue;
            foreach (var c in on) _w.Output?.SendMessage(c, $"The rod gives way under {load} pounds (it holds {ForkRods.ImmovableLoad}).");
            ForkRods.Drop(_w, rod, load);
            _rods.Remove(id);
        }
    }
}
