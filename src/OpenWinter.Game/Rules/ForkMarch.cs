using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// How long a player has walked since the last rest (request 629; DMG p.164 Forced March, whose rule — the Constitution checks after eight hours — is the
/// weather system's): the creature's int <see cref="WalkedLocal"/> counts the game seconds it spent moving on land (not flying, swimming, burrowing
/// or clinging), kept in a marker local that goes with a rest (<c>OW_UNTIL_REST_</c>, which the engine clears when the creature rests), so the count
/// starts over after one. Tabletop rules only.
/// </summary>
public sealed class ForkMarch : IWorldSystem
{
    public const string WalkedLocal = "OW_WALKED_SECONDS", RestMark = "OW_UNTIL_REST_WALKED";
    /// <summary>A step of at least this many metres between two looks (every <see cref="Every"/> seconds) is walking.</summary>
    const float MinStep = 0.1f, Every = 0.5f;

    readonly World _world;
    readonly Dictionary<uint, (Vector3 At, float Part)> _seen = new();
    float _wait;

    public ForkMarch(World world) { _world = world; }
    public int Order => 61;

    /// <summary>The game seconds the creature has walked since it last rested.</summary>
    public static int Walked(Creature c) => c.Locals.Ints.GetValueOrDefault(WalkedLocal);

    public void Step(float dt)
    {
        if ((_wait += dt) < Every) return;
        float elapsed = _wait;
        _wait = 0;
        if (!_world.Pnp(PnpRule.Fatigue)) return;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.IsPC && !x.IsDead && x.Area != null).ToList())
        {
            var ints = c.Locals.Ints;
            // A rest cleared the marker: the count starts over.
            if (ints.ContainsKey(WalkedLocal) && !ints.ContainsKey(RestMark)) { ints.Remove(WalkedLocal); c.Locals.Touch(WalkedLocal); _seen.Remove(c.Id); }
            _seen.TryGetValue(c.Id, out var last);
            var here = c.Position;
            bool known = last.At != default || _seen.ContainsKey(c.Id);
            _seen[c.Id] = (here, last.Part);
            if (!known || Vector2.Distance(new(here.X, here.Y), new(last.At.X, last.At.Y)) < MinStep) continue;
            if (CreatureRules.IsFlying(c) || CreatureRules.IsSwimming(_world, c) || CreatureRules.IsBurrowing(c) || CreatureRules.IsClinging(c)) continue;
            float total = last.Part + elapsed;
            int whole = (int)total;
            _seen[c.Id] = (here, total - whole);
            if (whole <= 0) continue;
            ints[WalkedLocal] = Walked(c) + whole;
            ints[RestMark] = 1;
            c.Locals.Touch(WalkedLocal);
            c.Locals.Touch(RestMark);
        }
    }

    /// <summary>WalkedSeconds (push the creature; pops the game seconds it has walked since its last rest, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "WalkedSeconds")]
    static void WalkedSecondsCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Walked(c) : 0);
}
