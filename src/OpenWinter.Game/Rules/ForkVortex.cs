using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The water elemental's whirlpool (MM 3.5 "Elemental, Water": request 424 item 6; tabletop rules only, classic rules ignore every local below).
/// A creature with the int local OW_VORTEX = 1 (the water elemental, an elemental companion that has it) may, under water and once every
/// 10 minutes, turn into a vortex (<see cref="Become"/>, the function OpenWinter.Vortex) for 1 round per 2 Hit Dice (at least one).
/// While in it (the engine writes OW_VORTEX_FORM = 1) it can't make slam attacks and threatens nothing, and moves at its swim speed.
/// Every 0.25 seconds it looks for creatures in its space (<see cref="Contact"/> metres) that are at least one size smaller: each makes a
/// Reflex save (the DC of the size table: Small 13, Medium 15, Large 19, Huge 25, Greater 28, Elder 31) or takes the damage of that size
/// (1d4, 1d6, 2d6, 2d8) and makes a second Reflex save; failing that too, it is caught (<see cref="Held"/>, the creature int OW_VORTEX_HELD
/// = 1): it moves with the whirlpool and no longer by itself, has -4 Dexterity and -2 on attack rolls, needs a Concentration check
/// (DC 10 + spell level) to cast, takes the damage again every round and may make a Reflex save each round to get out (hurt that
/// round all the same). A creature that was not caught, or got out, is not tried again until it has left the whirlpool.
/// The elemental lets them go whenever it wants (<see cref="Release"/>, OpenWinter.VortexRelease), when its time is up, when it
/// leaves the water, dies or is dismissed. Optional overrides on the elemental: OW_VORTEX_DC (int: every save), OW_VORTEX_DAMAGE
/// (string like "2d8"). Damage is bludgeoning. With OW_VORTEX_SAND = 1 the whirlpool touches the bottom and raises a cloud of sand (<see cref="Sand"/>: concealment, and Concentration DC 15 + spell level inside it).
/// It provokes no attack of opportunity because movement alone provokes none in this engine.
/// </summary>
public sealed class ForkVortex : IWorldSystem
{
    public const string Local = "OW_VORTEX", FormLocal = "OW_VORTEX_FORM", HeldLocal = "OW_VORTEX_HELD", ReadyLocal = "OW_VORTEX_READY",
        DcLocal = "OW_VORTEX_DC", DamageLocal = "OW_VORTEX_DAMAGE", Tag = "OW_VORTEX";
    public const int Done = 1, NotApplicable = 0, Already = 2, NotUnderwater = -1, NotReady = -2, Classic = -5;
    public const float Round = 6f, Contact = 1.5f, Cooldown = 600f;

    /// <summary>Whether the creature is under water (tests replace it).</summary>
    public static Func<World, Creature, bool> Underwater = CreatureRules.IsSwimming;

    sealed class Form { public double Ends; public readonly Dictionary<uint, double> Caught = new(); public readonly HashSet<uint> Spared = new(); }

    readonly World _w;
    readonly Dictionary<uint, Form> _forms = new();
    float _timer;

    public ForkVortex(World w) => _w = w;
    public int Order => 103;

    public bool IsVortex(Creature c) => _forms.ContainsKey(c.Id);

    /// <summary>OW_VORTEX_SAND = 1 on the elemental: its whirlpool touches the bottom and raises a cloud of sand and silt (the engine cannot tell where the floor is under deep water).</summary>
    public const string SandLocal = "OW_VORTEX_SAND";

    /// <summary>
    /// The cloud around a whirlpool that touches the bottom: its diameter is half the whirlpool's height (the tallest the size allows: 20, 30,
    /// 40, 50 ft, 60 ft for a greater or elder). Within 5 feet of the elemental a creature has concealment (20% miss chance), farther in
    /// total concealment (50%); darkvision does not see through. 0 when not in one. The elemental itself is not hidden by it.
    /// </summary>
    public int Sand(Creature c)
    {
        if (_forms.Count == 0) return 0;
        int best = 0;
        foreach (var id in _forms.Keys)
        {
            if (id == c.Id || _w.Get(id) is not Creature e || e.Area != c.Area || e.Locals.Ints.GetValueOrDefault(SandLocal) == 0) continue;
            int size = CreatureRules.CreatureSize(_w, e), hd = Math.Max(ForkMonsterClass.HitDice(_w, e), e.TotalLevel);
            float feet = size <= 2 ? 20 : size == 3 ? 30 : size == 4 ? 40 : hd >= 21 ? 60 : 50;
            float d = Vector2.Distance(new(c.Position.X, c.Position.Y), new(e.Position.X, e.Position.Y));
            if (d > feet / 4f * 0.3048f) continue;
            best = Math.Max(best, d <= 5f * 0.3048f ? 20 : 50);
        }
        return best;
    }

    /// <summary>The elemental that holds this creature, or null.</summary>
    public Creature? HolderOf(Creature held) =>
        held.Locals.Ints.GetValueOrDefault(HeldLocal) == 0 ? null
        : _forms.FirstOrDefault(f => f.Value.Caught.ContainsKey(held.Id)).Key is var id && id != 0 ? _w.Get(id) as Creature : null;

    /// <summary>Held by a whirlpool: it can't walk (<see cref="Movement"/> asks).</summary>
    public static bool Held(Creature c) => c.Locals.Ints.GetValueOrDefault(HeldLocal) != 0;

    /// <summary>In vortex form: no attacks (<see cref="CombatSystem.CanAttack"/> asks).</summary>
    public static bool InForm(Creature c) => c.Locals.Ints.GetValueOrDefault(FormLocal) != 0;

    static int Dc(World w, Creature e)
    {
        if (e.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var own) return own;
        int size = CreatureRules.CreatureSize(w, e), hd = Math.Max(ForkMonsterClass.HitDice(w, e), e.TotalLevel);
        return size <= 2 ? 13 : size == 3 ? 15 : size == 4 ? 19 : hd >= 24 ? 31 : hd >= 21 ? 28 : 25;
    }

    static string Dice(World w, Creature e)
    {
        if (e.Locals.Strings.GetValueOrDefault(DamageLocal) is { Length: > 0 } own) return own;
        int size = CreatureRules.CreatureSize(w, e);
        return size <= 2 ? "1d4" : size == 3 ? "1d6" : size == 4 ? "2d6" : "2d8";
    }

    /// <summary>Turns the creature into a vortex: <see cref="Done"/>, <see cref="Already"/>, <see cref="NotApplicable"/>, <see cref="NotUnderwater"/>, <see cref="NotReady"/> or <see cref="Classic"/>.</summary>
    public int Become(Creature c)
    {
        if (!ForkRaceGaps.Tabletop(_w)) return Classic;
        if (c.IsDead || c.Locals.Ints.GetValueOrDefault(Local) == 0) return NotApplicable;
        if (_forms.ContainsKey(c.Id)) return Already;
        if (!Underwater(_w, c)) return NotUnderwater;
        if (_w.Time < c.Locals.Ints.GetValueOrDefault(ReadyLocal)) return NotReady;
        int hd = Math.Max(1, Math.Max(ForkMonsterClass.HitDice(_w, c), c.TotalLevel));
        _forms[c.Id] = new Form { Ends = _w.Time + Math.Max(1, hd / 2) * Round };
        Put(c, FormLocal, 1);
        Put(c, ReadyLocal, (int)(_w.Time + Cooldown));
        return Done;
    }

    /// <summary>The elemental takes its own shape again and lets everyone go. False when it was not a vortex.</summary>
    public bool Leave(Creature c)
    {
        if (!_forms.Remove(c.Id, out var form)) return false;
        foreach (uint id in form.Caught.Keys.ToArray()) if (_w.Get(id) is Creature v) Free(v);
        Put(c, FormLocal, 0);
        return true;
    }

    /// <summary>Lets one creature (or, with null, every one) the whirlpool holds go: how many went free.</summary>
    public int Release(Creature elemental, Creature? victim)
    {
        if (!_forms.TryGetValue(elemental.Id, out var form)) return 0;
        int n = 0;
        foreach (uint id in form.Caught.Keys.ToArray())
        {
            if (victim != null && victim.Id != id) continue;
            if (_w.Get(id) is Creature v) Free(v);
            form.Caught.Remove(id);
            n++;
        }
        return n;
    }

    void Free(Creature v)
    {
        _w.System<EffectSystem>().RemoveWhere(v, e => e.Tag == Tag);
        Put(v, HeldLocal, 0);
    }

    static void Put(Creature c, string name, int value)
    {
        if (value != 0) c.Locals.Ints[name] = value;
        else c.Locals.Ints.Remove(name);
        c.Locals.Touch(name);
    }

    void Catch(Form form, Creature victim)
    {
        form.Caught[victim.Id] = 0;
        Put(victim, HeldLocal, 1);
        var fx = _w.System<EffectSystem>();
        var k = EffectConstants.Of(_w);
        void Add(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = victim.Id, Tag = Tag, IgnoreImmunity = true };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            fx.Apply(e, k.Permanent, victim, 0);
        }
        Add("ABILITY_DECREASE", NwRules.AbilityDex, 4);
        Add("ATTACK_DECREASE", 2);
        if (victim.HasPlayer) _w.Output?.SendMessage(victim, "You are caught in a whirlpool.");
    }

    void Carry(Creature e, Creature v)
    {
        v.Position = e.Position;
        e.Area!.CreatureGrid.Update(v);
        _w.MarkChanged(v);
    }

    int Hurt(Creature e, Creature victim) =>
        HitPoints.Damage(_w, victim, e.Id, Math.Max(1, ForkGraft.Roll(Dice(_w, e))), CombatK.DamageBludgeoning);

    public void Step(float dt)
    {
        if (_forms.Count == 0) return;
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 0.25f;
        var combat = _w.System<CombatSystem>();
        foreach (var (id, form) in _forms.ToArray())
        {
            if (_w.Get(id) is not Creature e || e.IsDead || e.IsDestroyed || e.Area == null || !ForkRaceGaps.Tabletop(_w) || _w.Time >= form.Ends || !Underwater(_w, e))
            {
                if (_w.Get(id) is Creature gone) Leave(gone);
                else { foreach (uint v in form.Caught.Keys) if (_w.Get(v) is Creature held) Free(held); _forms.Remove(id); }
                continue;
            }
            int dc = Dc(_w, e), size = CreatureRules.CreatureSize(_w, e);
            // the ones it holds: follow it, and once a round take the damage and try to get out
            foreach (uint vid in form.Caught.Keys.ToArray())
            {
                if (_w.Get(vid) is not Creature v || v.IsDead || v.Area != e.Area) { form.Caught.Remove(vid); if (_w.Get(vid) is Creature lost) Free(lost); continue; }
                Carry(e, v);
                if (_w.Time < form.Caught[vid]) continue;
                form.Caught[vid] = _w.Time + Round;
                Hurt(e, v);
                if (v.IsDead) { form.Caught.Remove(vid); Free(v); continue; }
                if (combat.SavingThrow(v, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, e) != 0) { form.Caught.Remove(vid); Free(v); form.Spared.Add(vid); }
            }
            // the ones that touch it
            foreach (var o in e.Area.Objects.ToArray())
            {
                if (o is not Creature c || c == e || c.IsDead || form.Caught.ContainsKey(c.Id)) continue;
                bool near = Vector2.Distance(new(c.Position.X, c.Position.Y), new(e.Position.X, e.Position.Y)) <= Contact && MathF.Abs(c.Position.Z - e.Position.Z) <= 3f;
                if (!near) { form.Spared.Remove(c.Id); continue; }
                if (form.Spared.Contains(c.Id) || CreatureRules.CreatureSize(_w, c) > size - 1 || IsVortex(c)) continue;
                form.Spared.Add(c.Id);                                                  // one try for every time it comes into contact
                if (combat.SavingThrow(c, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, e) != 0) continue;
                Hurt(e, c);
                if (c.IsDead) continue;
                if (combat.SavingThrow(c, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, e) != 0) continue;
                Catch(form, c);
                Carry(e, c);
                form.Caught[c.Id] = _w.Time + Round;
            }
        }
    }
}
