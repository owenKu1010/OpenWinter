using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Places where magic or psionics do not work (PHB Antimagic Field, XPH Null Psionics Field), a fork addition under
/// the tabletop rules; under the classic rules nothing is ever inside one.
/// <para>
/// A field is an object (a creature, a placeable, an area of effect, a waypoint) with the local int OW_NULLFIELD
/// (1 magic, 2 psionics, 3 both) and the local float OW_NULLFIELD_FEET (its radius, 10 when unset): it moves with
/// the object and ends when the local is cleared or the object is gone. An area with the local int OW_NULLFIELD is
/// one whole. By the default rule magic and psionics are one (XPH p.55): either kind of field stops both. A module
/// with the local int OW_NULLFIELD_SEPARATE keeps them apart.
/// </para>
/// <para>
/// Inside one, powers cannot be manifested and spells cannot be cast; what else fails is the scripts' to ask
/// (<see cref="Magic"/>, <see cref="Psionic"/>). A creature going in or out raises OW_ON_NULL_FIELD on it (KIND: the
/// bits it is now inside, WAS: before, ENTERED: 1 when a bit was added), looked for twice a second.
/// </para>
/// <para>
/// A <b>cone</b> (the beholder's central eye, MM 3.5 p.26) is an object with the local int OW_NULLCONE (the kind) and
/// the local float OW_NULLCONE_FEET (its length, 150 when unset): a quarter circle before the object, turning as it
/// turns; the object itself stands outside it. Cones work under the classic rules too, where they are the only fields.
/// </para>
/// </summary>
public sealed class NullField : IWorldSystem
{
    public const string Local = "OW_NULLFIELD", LocalFeet = "OW_NULLFIELD_FEET", LocalSeparate = "OW_NULLFIELD_SEPARATE";
    public const string ConeLocal = "OW_NULLCONE", ConeFeet = "OW_NULLCONE_FEET";
    public const string Event = "OW_ON_NULL_FIELD";
    public const int KindMagic = 1, KindPsionic = 2;
    const float MetresPerFoot = 0.3048f, Every = 0.5f, FindEvery = 10f;

    readonly World _world;
    readonly HashSet<uint> _sources = new();
    readonly Dictionary<uint, int> _inside = new();
    float _wait, _find;

    public NullField(World world) { _world = world; }

    static NullField Of(World w) => w.System<NullField>();

    /// <summary>Makes an object a field (kind 0 ends it). The locals are what is saved; this only spares the wait until the next search.</summary>
    public static void Set(World w, GameObject source, int kind, float feet)
    {
        if (kind <= 0) { source.Locals.Ints.Remove(Local); source.Locals.Floats.Remove(LocalFeet); }
        else { source.Locals.Ints[Local] = kind & 3; source.Locals.Floats[LocalFeet] = feet > 0 ? feet : 10f; }
        source.Locals.Touch(Local);
        Known(w, source);
    }

    /// <summary>Makes an object throw a cone before it (kind 0 ends it): see the class remarks.</summary>
    public static void SetCone(World w, GameObject source, int kind, float feet)
    {
        if (kind <= 0) { source.Locals.Ints.Remove(ConeLocal); source.Locals.Floats.Remove(ConeFeet); }
        else { source.Locals.Ints[ConeLocal] = kind & 3; source.Locals.Floats[ConeFeet] = feet > 0 ? feet : 150f; }
        source.Locals.Touch(ConeLocal);
        Known(w, source);
    }

    static void Known(World w, GameObject source)
    {
        if (source.Locals.Ints.GetValueOrDefault(Local) > 0 || source.Locals.Ints.GetValueOrDefault(ConeLocal) > 0) Of(w)._sources.Add(source.Id);
        else Of(w)._sources.Remove(source.Id);
    }

    /// <summary>Whether the point lies in the quarter circle before the source, within the reach (the source's own place does not).</summary>
    public static bool InCone(GameObject source, Vector3 position, float reach)
    {
        float dx = position.X - source.Position.X, dy = position.Y - source.Position.Y;
        float flat = MathF.Sqrt(dx * dx + dy * dy);
        if (flat < 0.05f || Vector3.Distance(source.Position, position) > reach + 0.01f) return false;
        return MathF.Abs(MathF.IEEERemainder(MathF.Atan2(dy, dx) - source.Facing, MathF.Tau)) <= MathF.PI / 4 + 0.001f;
    }

    /// <summary>The kinds of field the place is inside, as written (1 magic, 2 psionics); under the classic rules only cones count.</summary>
    public static int At(World w, Areas.Area? area, Vector3 position)
    {
        if (area == null) return 0;
        bool pnp = ForkClassRules.Pnp(w);
        int bits = pnp ? area.Locals.Ints.GetValueOrDefault(Local) & 3 : 0;
        var self = Of(w);
        if (self._find <= 0) self.Find();
        foreach (uint id in self._sources)
        {
            if (w.Get(id) is not { } source || source.Area != area) continue;
            if (pnp && source.Locals.Ints.GetValueOrDefault(Local) is > 0 and var kind
                && Vector3.Distance(source.Position, position) <= source.Locals.Floats.GetValueOrDefault(LocalFeet, 10f) * MetresPerFoot + 0.01f)
                bits |= kind & 3;
            if (source.Locals.Ints.GetValueOrDefault(ConeLocal) is > 0 and var cone && source is not Creature { IsDead: true }
                && InCone(source, position, source.Locals.Floats.GetValueOrDefault(ConeFeet, 150f) * MetresPerFoot))
                bits |= cone & 3;
        }
        return bits;
    }

    static bool Joined(World w) => w.Module == null || w.Module.Locals.Ints.GetValueOrDefault(LocalSeparate) == 0;

    static bool In(World w, Areas.Area? area, Vector3 position, int kind) =>
        At(w, area, position) is var bits && bits != 0 && (Joined(w) || (bits & kind) != 0);

    /// <summary>Whether magic fails for the creature where it stands.</summary>
    public static bool Magic(World w, Creature c) => In(w, c.Area, c.Position, KindMagic);
    /// <summary>Whether psionics fail for the creature where it stands.</summary>
    public static bool Psionic(World w, Creature c) => In(w, c.Area, c.Position, KindPsionic);
    public static bool Magic(World w, Location at) => In(w, w.Get(at.Area) as Areas.Area, at.Position, KindMagic);
    public static bool Psionic(World w, Location at) => In(w, w.Get(at.Area) as Areas.Area, at.Position, KindPsionic);

    void Find()
    {
        _find = FindEvery;
        _sources.Clear();
        foreach (var o in _world.AllObjects)
            if (o is not Areas.Area && (o.Locals.Ints.GetValueOrDefault(Local) > 0 || o.Locals.Ints.GetValueOrDefault(ConeLocal) > 0)) _sources.Add(o.Id);
    }

    public void Step(float dt)
    {
        _find -= dt;
        if ((_wait -= dt) > 0) return;
        _wait = Every;
        bool pnp = ForkClassRules.Pnp(_world);
        if (_find <= 0) Find();
        if (!pnp && _sources.Count == 0) { _inside.Clear(); return; }
        var now = new Dictionary<uint, int>();
        foreach (var area in _world.Areas)
        {
            bool whole = pnp && (area.Locals.Ints.GetValueOrDefault(Local) & 3) != 0;
            if (!whole && !_sources.Any(id => _world.Get(id)?.Area == area)) continue;
            foreach (var c in area.Objects.OfType<Creature>())
                if (At(_world, area, c.Position) is int bits and > 0) now[c.Id] = bits;
        }
        foreach (uint id in _inside.Keys.Union(now.Keys).ToList())
        {
            int was = _inside.GetValueOrDefault(id), bits = now.GetValueOrDefault(id);
            if (was == bits) continue;
            if (bits == 0) _inside.Remove(id); else _inside[id] = bits;
            if (_world.Get(id) is Creature c)
                NwnxEvent.Begin(_world, Event, c)?.Add("KIND", bits).Add("WAS", was).Add("ENTERED", (bits & ~was) != 0).Fire();
        }
    }
}
