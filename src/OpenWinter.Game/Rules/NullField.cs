using System.Globalization;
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
/// <para>
/// A field (or cone, or whole area) that also has the local int OW_NULLFIELD_SUPPRESS 1 (接口 298) holds still what is
/// already there: magical and supernatural effects on the creatures inside (<see cref="EffectSystem.CanSuppress"/>;
/// they work again outside), and summoned creatures, which wink out and come back to their place when the field no
/// longer covers it. Time passes for both. Such a field counts under both rule sets.
/// </para>
/// <para>
/// 接口 305: a creature with an effect tagged OW_NO_SUPERNATURAL has lost its supernatural abilities while it lasts:
/// the supernatural effects it gave itself are held still the same way (those of the tagging effect's own spell stay),
/// the spells fork_supernat.2da lists (column Spell) can't be used, and its beholder rays don't fire.
/// </para>
/// </summary>
public sealed class NullField : IWorldSystem
{
    public const string Local = "OW_NULLFIELD", LocalFeet = "OW_NULLFIELD_FEET", LocalSeparate = "OW_NULLFIELD_SEPARATE";
    public const string ConeLocal = "OW_NULLCONE", ConeFeet = "OW_NULLCONE_FEET";
    public const string Event = "OW_ON_NULL_FIELD";
    public const string SuppressLocal = "OW_NULLFIELD_SUPPRESS";
    /// <summary>Local string of a winked-out summoned creature: the area and place it comes back to.</summary>
    public const string WinkedLocal = "OW_NULLFIELD_WINKED";
    public const int KindMagic = 1, KindPsionic = 2;
    public const string NoSupernaturalTag = "OW_NO_SUPERNATURAL", SupernaturalTable = "fork_supernat", SupernaturalColumn = "ForkSupernatural";
    const float MetresPerFoot = 0.3048f, Every = 0.5f, FindEvery = 10f;

    readonly World _world;
    readonly HashSet<uint> _sources = new();
    readonly Dictionary<uint, int> _inside = new();
    /// <summary>Creatures with effects held still, and summoned creatures winked out (found again after a load).</summary>
    readonly HashSet<uint> _held = new(), _winked = new();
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
    public static int At(World w, Areas.Area? area, Vector3 position) => At(w, area, position, suppressing: false);

    static bool Suppresses(GameObject o) => o.Locals.Ints.GetValueOrDefault(SuppressLocal) != 0;

    static int At(World w, Areas.Area? area, Vector3 position, bool suppressing)
    {
        if (area == null) return 0;
        bool pnp = ForkClassRules.Pnp(w);
        int bits = (suppressing ? Suppresses(area) : pnp || Suppresses(area)) ? area.Locals.Ints.GetValueOrDefault(Local) & 3 : 0;
        var self = Of(w);
        if (self._find <= 0) self.Find();
        foreach (uint id in self._sources)
        {
            if (w.Get(id) is not { } source || source.Area != area || (suppressing && !Suppresses(source))) continue;
            if ((pnp || Suppresses(source)) && source.Locals.Ints.GetValueOrDefault(Local) is > 0 and var kind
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
    public static bool Magic(World w, Areas.Area? area, Vector3 position) => In(w, area, position, KindMagic);
    public static bool Magic(World w, Location at) => In(w, w.Get(at.Area) as Areas.Area, at.Position, KindMagic);
    public static bool Psionic(World w, Location at) => In(w, w.Get(at.Area) as Areas.Area, at.Position, KindPsionic);

    /// <summary>Whether the creature has lost its supernatural abilities (接口 305).</summary>
    public static bool NoSupernatural(Creature c) => c.Effects.Any(e => e.Tag == NoSupernaturalTag);

    /// <summary>Whether the spell is a supernatural ability the creature can't use now: it lost them (接口 305), or it
    /// stands in a field that holds things still (接口 321).</summary>
    public static bool Barred(World w, Creature c, int spell)
    {
        if (!NoSupernatural(c) && At(w, c.Area, c.Position, suppressing: true) == 0) return false;
        return IsSupernatural(w, spell);
    }

    /// <summary>Whether the data calls the spells.2da row a supernatural ability (fork_supernat, or the ForkSupernatural column).</summary>
    public static bool IsSupernatural(World w, int spell)
    {
        var t = w.Resources.TwoDA(SupernaturalTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return true;
        return Spells.SpellTable.Table(w).GetInt(spell, SupernaturalColumn, 0) == 1;   // 564-11: any spells.2da row may say it is supernatural
    }

    /// <summary>
    /// 接口 321: whether an area of effect leaves the object alone for now because the object stands in a field that
    /// holds things still (the part of the area inside the field does nothing; the rest works). The object is out of
    /// the area while so (its exit event, no heartbeat for it) and comes in again once the field is gone or it steps out.
    /// Not held: a field's own area, one made by no spell (an always-on aura excepted), an extraordinary one, and one
    /// whose effect is tagged OW_NO_SUPPRESS.
    /// </summary>
    public static bool HoldsArea(World w, AreaOfEffect aoe, GameObject o)
    {
        if (aoe.Area is not { } area || aoe.Locals.Ints.GetValueOrDefault(Local) > 0) return false;
        var made = aoe.PlacedBy ?? w.Get(aoe.AttachedTo)?.Effects.FirstOrDefault(e => e.UniqueId == aoe.EffectId);
        if (made != null)
        {
            if (made.Tag == EffectSystem.NoSuppressTag) return false;
            if ((made.SubType & ~7) == Scripting.EffectConstants.Of(w)["SUBTYPE_EXTRAORDINARY"]) return false;
        }
        bool aura = made?.Tag.StartsWith(ForkAuras.TagPrefix, StringComparison.Ordinal) == true;
        if (aoe.SpellId < 0 && !aura) return false;
        return Of(w).Stops(At(w, area, o.Position, suppressing: true), aoe.SpellId);
    }

    void Find()
    {
        _find = FindEvery;
        _sources.Clear();
        foreach (var o in _world.AllObjects)
        {
            if (o is Areas.Area) continue;
            if (o.Locals.Ints.GetValueOrDefault(Local) > 0 || o.Locals.Ints.GetValueOrDefault(ConeLocal) > 0) _sources.Add(o.Id);
            if (o is not Creature c) continue;
            if (c.Effects.Any(e => e.SuppressedType != 0)) _held.Add(c.Id);
            if (c.Locals.Strings.ContainsKey(WinkedLocal)) _winked.Add(c.Id);
        }
    }

    // ---- holding still (接口 298) ----

    /// <summary>Whether a field of the given bits stops what the spell (or power) made.</summary>
    bool Stops(int bits, int spell) =>
        bits != 0 && (Joined(_world) || (bits & (SoulbowRules.IsPower(_world, spell) ? KindPsionic : KindMagic)) != 0);

    int SummonSpell(Creature c) => _world.Get(c.Master)?.Effects.FirstOrDefault(e => e.SummonedObject == c.Id)?.SpellId ?? -1;

    void Suppression()
    {
        var effects = _world.System<EffectSystem>();
        var looked = new HashSet<uint>(_held);
        var summoned = new List<Creature>();
        int kind = Scripting.EffectConstants.Of(_world)["ASSOCIATE_TYPE_SUMMONED"];
        foreach (var area in _world.Areas)
        {
            bool field = Suppresses(area) || _sources.Any(id => _world.Get(id) is { } s && s.Area == area && Suppresses(s));
            foreach (var c in area.Objects.OfType<Creature>())
            {
                if (!field) { if (NoSupernatural(c)) looked.Add(c.Id); continue; }
                looked.Add(c.Id);
                if (c.AssociateType == kind && !c.IsPC && !c.IsDestroyed) summoned.Add(c);
            }
        }
        foreach (uint id in looked)
        {
            if (_world.Get(id) is not Creature { IsDestroyed: false } c) { _held.Remove(id); continue; }
            // Out of every area for a moment (loading, limbo): left as it is.
            if (c.Area == null) continue;
            int bits = At(_world, c.Area, c.Position, suppressing: true);
            var lost = c.Effects.Where(e => e.Tag == NoSupernaturalTag).Select(e => e.SpellId).ToList();
            int su = Scripting.EffectConstants.Of(_world)["SUBTYPE_SUPERNATURAL"];
            bool Holds(Scripting.Effect e) => Stops(bits, e.SpellId)
                || lost.Count > 0 && (e.SubType & ~7) == su && e.Creator == c.Id && !(e.SpellId >= 0 && lost.Contains(e.SpellId));
            foreach (var e in c.Effects.ToList())
            {
                if (e.SuppressedType != 0) { if (!Holds(e) && !_world.System<ForkRodFlame>().Holds(e)) effects.SetSuppressed(c, e, false); }
                // A shape is held only by the field (接口 321), not by a creature's own loss of its supernatural abilities.
                else if (Holds(e) && effects.CanSuppress(e, shapes: Stops(bits, e.SpellId))) effects.SetSuppressed(c, e, true);
            }
            if (c.Effects.Any(e => e.SuppressedType != 0)) _held.Add(id); else _held.Remove(id);
        }
        foreach (uint id in _winked.ToList()) Return(id);
        foreach (var c in summoned) Wink(c);
    }

    void Wink(Creature c)
    {
        if (c.Area is not { } area || _sources.Contains(c.Id)) return;
        if (!Stops(At(_world, area, c.Position, suppressing: true), SummonSpell(c))) return;
        var ci = CultureInfo.InvariantCulture;
        c.Locals.Strings[WinkedLocal] = string.Join(' ', area.Id.ToString(ci), c.Position.X.ToString("R", ci),
            c.Position.Y.ToString("R", ci), c.Position.Z.ToString("R", ci), c.Facing.ToString("R", ci));
        c.Locals.Touch(WinkedLocal);
        ActionQueues.Clear(_world, c);
        c.MoveDirection = Vector3.Zero;
        _world.LiftFromArea(c);
        _winked.Add(c.Id);
    }

    void Return(uint id)
    {
        if (_world.Get(id) is not Creature { IsDestroyed: false } c || !c.Locals.Strings.TryGetValue(WinkedLocal, out var text)) { _winked.Remove(id); return; }
        // In an area again, brought back by something else (its master moved on): the record is done with.
        if (c.Area == null)
        {
            var ci = CultureInfo.InvariantCulture;
            var f = text.Split(' ');
            if (f.Length < 5 || !uint.TryParse(f[0], NumberStyles.Integer, ci, out uint where) || _world.Get(where) is not Areas.Area area) return;
            float F(int i) => float.TryParse(f[i], NumberStyles.Float, ci, out float v) ? v : 0;
            var at = new Vector3(F(1), F(2), F(3));
            if (Stops(At(_world, area, at, suppressing: true), SummonSpell(c))) return;
            _world.AddToArea(c, area, at, F(4));
        }
        c.Locals.Strings.Remove(WinkedLocal);
        c.Locals.Touch(WinkedLocal);
        _winked.Remove(id);
    }

    public void Step(float dt)
    {
        _find -= dt;
        if ((_wait -= dt) > 0) return;
        _wait = Every;
        bool pnp = ForkClassRules.Pnp(_world);
        if (_find <= 0) Find();
        Suppression();
        if (!pnp && _sources.Count == 0) { _inside.Clear(); return; }
        var now = new Dictionary<uint, int>();
        foreach (var area in _world.Areas)
        {
            bool whole = (pnp || Suppresses(area)) && (area.Locals.Ints.GetValueOrDefault(Local) & 3) != 0;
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
