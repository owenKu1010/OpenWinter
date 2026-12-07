using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 735 item 6: a fire of the scene (an object with the local int OW_FIRE) can be put out. A spell of the Water descriptor
/// (or "Wet" in fork_spelldesc) puts out the ones around where it lands; one lit with <see cref="Light"/> also goes out standing in
/// water or when its fuel is used up, unless a script keeps feeding it. Magical fire (the area of a spell) is left to dispelling.
/// </summary>
public sealed class ForkSceneFire : IWorldSystem
{
    /// <summary>On the fire: 1 burning (the mark the cold and hazard rules already read).</summary>
    public const string FireLocal = "OW_FIRE";
    /// <summary>On a fire lit by a script: 1 it is looked after here; its seconds of fuel (none: it doesn't run out); 1 destroy it when it goes out.</summary>
    public const string ManagedLocal = "OW_FIRE_SCENE", FuelLocal = "OW_FIRE_SECONDS", TemporaryLocal = "OW_FIRE_TEMP";
    public const string Event = "OW_ON_FIRE_OUT";
    /// <summary>How far from where a water spell lands it reaches a fire (metres).</summary>
    public const float WaterReach = 3f;

    readonly World _w;
    HashSet<uint>? _lit;
    float _timer = 1f;

    public ForkSceneFire(World w) => _w = w;
    public int Order => 104;

    // found again after a load
    HashSet<uint> Lit => _lit ??= _w.AllObjects.Where(o => o.Locals.Ints.GetValueOrDefault(ManagedLocal) != 0).Select(o => o.Id).ToHashSet();

    public static bool Burning(GameObject o) => o.Locals.Ints.GetValueOrDefault(FireLocal) != 0;

    /// <summary>The object burns: for this many seconds of fuel (0 or less: until put out). Called again, it is fed anew.</summary>
    public bool Light(GameObject o, float seconds)
    {
        if (o is Creature || o is Area || o.IsDestroyed) return false;
        Set(o, FireLocal, 1);
        Set(o, ManagedLocal, 1);
        if (seconds > 0) o.Locals.Floats[FuelLocal] = seconds; else o.Locals.Floats.Remove(FuelLocal);
        o.Locals.Touch(FuelLocal);
        Lit.Add(o.Id);
        return true;
    }

    /// <summary>Puts the fire out (cause: water, fuel or script). False when it wasn't burning.</summary>
    public bool PutOut(GameObject o, string cause)
    {
        if (o is Creature || o.IsDestroyed || !Burning(o)) return false;
        Set(o, FireLocal, 0);
        Set(o, ManagedLocal, 0);
        o.Locals.Floats.Remove(FuelLocal);
        o.Locals.Touch(FuelLocal);
        _lit?.Remove(o.Id);
        _w.System<EffectSystem>().RemoveWhere(o, e => e.Type == EffectConstantsType());
        NwnxEvent.Begin(_w, Event, o)?.Add("CAUSE", cause).Fire();
        if (!o.IsDestroyed && o.Locals.Ints.GetValueOrDefault(TemporaryLocal) != 0) _w.Destroy(o);
        return true;

        int EffectConstantsType() => Scripting.EffectConstants.Of(_w).VisualEffect;
    }

    static void Set(GameObject o, string name, int value)
    {
        if (value == 0) o.Locals.Ints.Remove(name); else o.Locals.Ints[name] = value;
        o.Locals.Touch(name);
    }

    /// <summary>Water lands there: the fires within reach go out (not the fires of spells).</summary>
    public int Water(Area area, Vector3 at, float reach = WaterReach)
    {
        int out_ = 0;
        foreach (var o in area.Objects.Where(o => o is not Creature && Burning(o) && o is not AreaOfEffect { SpellId: >= 0 }).ToList())
            if (Vector3.Distance(o.Position, at) <= reach && PutOut(o, "water")) out_++;
        return out_;
    }

    internal static void SpellLanded(World w, GameObject caster, SpellCastInfo info)
    {
        if (!ForkSpellDescriptors.Has(w, caster, info.SpellId, "Water,Wet")) return;
        var target = w.Get(info.Target);
        if (target?.Area is { } area) w.System<ForkSceneFire>().Water(area, target.Position);
        else if (w.Get(info.TargetLocation.Area) is Area there) w.System<ForkSceneFire>().Water(there, info.TargetLocation.Position);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        float passed = 1f - _timer;
        _timer = 1f;
        foreach (uint id in Lit.ToArray())
        {
            var o = _w.Get(id);
            if (o == null || o.IsDestroyed || !Burning(o)) { _lit!.Remove(id); continue; }
            if (o.Area is { } a && o is not AreaOfEffect && _w.Resources.TwoDA("surfacemat").Get(a.Walkmesh.SurfaceAt(o.Position), "IsWater") == "1")
            {
                PutOut(o, "water");
                continue;
            }
            if (!o.Locals.Floats.TryGetValue(FuelLocal, out float left)) continue;
            if (left > passed) { o.Locals.Floats[FuelLocal] = left - passed; o.Locals.Touch(FuelLocal); }
            else PutOut(o, "fuel");
        }
    }

    /// <summary>
    /// SceneFire (push the object, what to do: -1 ask, 0 put out, 1 light or feed, the seconds of fuel; pops the seconds left
    /// (0: no limit), then 1 burning or 0 not).
    /// </summary>
    [NwnxFunc("OpenWinter", "SceneFire")]
    static void Call(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int act = n.PopInt();
        var o = n.PopObject<GameObject>();
        if (o == null) { n.Push(0); n.Push(0f); return; }
        var fire = n.World.System<ForkSceneFire>();
        if (act == 0) fire.PutOut(o, "script");
        else if (act == 1) fire.Light(o, seconds);
        n.Push(Burning(o) ? 1 : 0);
        n.Push(o.Locals.Floats.GetValueOrDefault(FuelLocal));
    }
}
