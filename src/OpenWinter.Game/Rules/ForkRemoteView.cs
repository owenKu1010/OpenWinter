using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 196: seeing and hearing somewhere else without moving (XPH Clairvoyant Sense, Remote Viewing, Clairtangent
/// Hand). Both rule sets; a module's own scrying scripts are left alone.
/// <list type="bullet">
/// <item><see cref="Start"/> (OW_ViewFrom) puts a sensor at a spot or on a creature for so many seconds: an unseen,
/// untouchable, unmoving creature named <see cref="SensorTag"/> that the player takes control of, as of a possessed
/// familiar, so the camera and what the player sees and hears go there (into another area too). The body stays where it
/// was and can't act. On a creature the sensor keeps to it, into other areas as well. The view ends when the time is up,
/// when a script ends it (OW_ViewEnd), when the player lets go (unpossess-familiar), when the body is hurt (as for a
/// familiar), dies or leaves, or when the creature viewed is gone; then <see cref="EndEvent"/> runs on the body.</item>
/// <item>Powers that may start at the sensor (fork_powers Remote = 1): the sensor knows those of the body's powers and
/// manifests them itself from where it is, at the body's manifester level, with the body's ability scores and feats, out
/// of the body's power points (<see cref="PoolOf"/>). Their scripts run on the sensor; OW_ViewBody gives the body.</item>
/// </list>
/// <item>接口 313 (XPH Remote Viewing): <see cref="AllowManifest"/> (OW_ViewManifest) lets a view's sensor attempt one of
/// any of the body's powers, at a multiple of the usual points (still within the manifester level) and with a
/// Concentration check of the body's; manifested or not, the view then ends.</item>
/// Views are not saved: a sensor is never written to a save.
/// </summary>
public sealed class ForkRemoteView : IWorldSystem
{
    /// <summary>NWNX event on the body as a view ends: SENSOR, SUBJECT, REASON (time, ended, released, gone, body, replaced, manifested).</summary>
    public const string EndEvent = "OW_ON_VIEW_END";
    public const string SensorTag = "OW_VIEW_SENSOR";

    sealed class View
    {
        public uint Body, Sensor, Subject = GameObject.InvalidId;
        public double Until;
    }

    sealed class Mode
    {
        public int Dc, Factor;
        public bool Spent;
    }

    /// <summary>How long a sensor stays behind, out of the player's hands, after the power manifested through it: what its script delays still has a caster.</summary>
    public const int LingerSeconds = 60;
    const string ReasonManifested = "manifested";
    public const string ManifestFailed = "专注检定失败，异能没有从视点显现。";
    static readonly ConditionalWeakTable<Creature, Mode> _modes = new();    // by sensor

    readonly World _w;
    readonly Dictionary<uint, View> _views = new();                          // by body
    static readonly ConditionalWeakTable<Creature, Creature> _bodies = new(); // sensor -> body

    public ForkRemoteView(World w) => _w = w;

    public static ForkRemoteView Of(World w) => w.System<ForkRemoteView>();

    /// <summary>The body a sensor belongs to, or null for any other creature.</summary>
    public static Creature? BodyOf(GameObject o) => o is Creature c && _bodies.TryGetValue(c, out var body) ? body : null;

    public static bool IsSensor(GameObject o) => BodyOf(o) != null;

    /// <summary>Whose power points a creature manifests with: a sensor's body's, anyone else's own.</summary>
    public static Creature PoolOf(Creature c) => BodyOf(c) ?? c;

    /// <summary>The sensor a body is viewing through, or null.</summary>
    public Creature? SensorOf(Creature body) =>
        _views.TryGetValue(body.Id, out var v) ? _w.Get(v.Sensor) as Creature : null;

    /// <summary>
    /// Starts a view from <paramref name="subject"/> (a creature; it follows it) or, when that is null, from
    /// <paramref name="at"/>. Only a player's own character that isn't controlling anything else can; a view it had
    /// ends first. seconds 0 or less: until ended. The sensor, or null when it can't.
    /// </summary>
    public Creature? Start(Creature body, GameObject? subject, Location at, float seconds)
    {
        if (body.Player is not { IsDM: false, FamiliarMaster: null } session || session.Creature != body
            || body.IsDead || body.IsDestroyed || body.Area is not { } here) return null;
        if (subject != null && (subject.IsDestroyed || subject.Area == null || subject is Creature { IsDead: true } || subject == body)) return null;
        var where = subject?.Location ?? at;
        if (_w.Get(where.Area) is not Areas.Area) return null;
        End(body, "replaced");

        var sensor = MakeSensor(body);
        _w.AddToArea(sensor, here, body.Position, body.FacingDegrees, exact: true, enterEvent: false);
        _bodies.AddOrUpdate(sensor, body);
        if (!_w.System<FamiliarPossession>().PossessCreature(session, sensor))
        {
            _bodies.Remove(sensor);
            _w.Destroy(sensor);
            return null;
        }
        _w.Jump(sensor, where, teleport: false);
        _views[body.Id] = new View
        {
            Body = body.Id, Sensor = sensor.Id, Subject = subject?.Id ?? GameObject.InvalidId,
            Until = seconds > 0 ? _w.GameTime + seconds : 0,
        };
        return sensor;
    }

    Creature MakeSensor(Creature body)
    {
        var s = new Creature
        {
            Tag = SensorTag, Name = body.Name, RulesInitialised = true, CurrentHitPoints = 1, MaxHitPoints = 1, BaseHitPoints = 1,
            Race = body.Race, AppearanceType = body.AppearanceType, Plot = true,
        };
        for (int i = 0; i < 6; i++) s.Abilities[i] = body.Abilities[i];
        s.Feats.AddRange(body.Feats);
        // The body's classes (for its manifester level), knowing only the powers that may start at the sensor.
        foreach (var k in body.Classes)
        {
            var copy = new CreatureClass { Class = k.Class, Level = k.Level };
            for (int level = 0; level < k.KnownSpells.Length; level++)
                copy.KnownSpells[level].AddRange(k.KnownSpells[level].Where(spell => Remote(_w, spell)));
            s.Classes.Add(copy);
        }
        foreach (var (name, value) in body.Locals.Ints)
            if (name.StartsWith("OW_PSI_", StringComparison.Ordinal)) s.Locals.Ints[name] = value;
        _w.Register(s);
        var k2 = EffectConstants.Of(_w);
        foreach (int type in new[] { Combat.CombatK.EffectEthereal, PersonalSpace.EffectCutsceneGhost, NwRules.EffectCutsceneImmobilize })
            _w.System<EffectSystem>().Apply(new Effect { Type = type, SubType = k2.Supernatural, Tag = SensorTag }, k2.Permanent, s, 0);
        return s;
    }

    /// <summary>Whether a power may start at a sensor (fork_powers Remote = 1).</summary>
    public static bool Remote(World w, int spell)
    {
        var t = w.Resources.TwoDA("fork_powers");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return t.GetInt(r, "Remote", 0) == 1;
        return false;
    }

    // ------------------------------------------------------------------ 接口 313: one power through the viewpoint

    /// <summary>What a sensor's powers cost, as a multiple of the usual points; 1 for anything else.</summary>
    public static int CostFactor(Creature c) => _modes.TryGetValue(c, out var m) ? m.Factor : 1;

    /// <summary>Whether a sensor has had the one power its view allows.</summary>
    public static bool Spent(Creature c) => _modes.TryGetValue(c, out var m) && m.Spent;

    /// <summary>
    /// Lets the body's view attempt one power: the sensor learns all the powers the body knows; each costs
    /// <paramref name="costFactor"/> times the points, within the manifester level; the body's Concentration check
    /// against <paramref name="dc"/> + the power's level decides whether it manifests, and either way the view ends.
    /// False when the body has no view or its power is spent.
    /// </summary>
    public bool AllowManifest(Creature body, int dc = 20, int costFactor = 2)
    {
        if (SensorOf(body) is not { } sensor || Spent(sensor)) return false;
        _modes.AddOrUpdate(sensor, new Mode { Dc = dc, Factor = Math.Max(1, costFactor) });
        var powers = _w.Resources.TwoDA("fork_powers");
        var all = Enumerable.Range(0, powers.RowCount).Select(r => powers.GetInt(r, "Spell", -1)).ToHashSet();
        for (int i = 0; i < body.Classes.Count && i < sensor.Classes.Count; i++)
            for (int level = 0; level < body.Classes[i].KnownSpells.Length; level++)
            {
                var known = sensor.Classes[i].KnownSpells[level];
                known.AddRange(body.Classes[i].KnownSpells[level].Where(spell => all.Contains(spell) && !known.Contains(spell)));
            }
        // A focused body can put its focus into the power (metapsionic feats).
        if (body.Locals.Ints.TryGetValue(Combat.ForkClassRules.PsionicFocusLocal, out int focus)) sensor.Locals.Ints[Combat.ForkClassRules.PsionicFocusLocal] = focus;
        _w.MarkChanged(sensor);
        return true;
    }

    /// <summary>
    /// A power is going off from <paramref name="caster"/>. Anything but the sensor of a view that attempts one power:
    /// true. Such a sensor: the Concentration check (false: the power is lost, the points with it), and the view ends
    /// once the power's script has run.
    /// </summary>
    public static bool Manifests(World w, GameObject caster, Spells.SpellSlot power)
    {
        if (caster is not Creature sensor || !_modes.TryGetValue(sensor, out var m) || BodyOf(sensor) is not { } body) return true;
        if (m.Spent) return false;
        m.Spent = true;
        bool made = CreatureRules.SkillCheck(w, body, ForkConcentration.SkillConcentration, m.Dc + power.SpellLevel);
        if (!made) w.Output?.SendMessage(body, ManifestFailed);
        w.After(0.1, () => Of(w).Manifested(body, sensor, power, made), persist: false);
        return made;
    }

    void Manifested(Creature body, Creature sensor, Spells.SpellSlot power, bool made)
    {
        // What the sensor kept up or used up is the body's.
        if (made && ForkConcentration.Current(sensor) != null) ForkConcentration.TakeOver(_w, body, sensor);
        if (power.Options != 0 && !sensor.Locals.Ints.ContainsKey(Combat.ForkClassRules.PsionicFocusLocal)
            && body.Locals.Ints.Remove(Combat.ForkClassRules.PsionicFocusLocal)) body.Locals.Touch(Combat.ForkClassRules.PsionicFocusLocal);
        if (_views.TryGetValue(body.Id, out var v) && v.Sensor == sensor.Id) End(body, ReasonManifested);
        // Overchannel's damage can't hurt a sensor: the body takes it.
        if (power.Overchannel > 0 && (power.Options & (int)ForkPsionics.Option.Talented) == 0)
        {
            int damage = 0;
            for (int die = 0; die < 2 * power.Overchannel - 1; die++) damage += Random.Shared.Next(8) + 1;
            HitPoints.Damage(_w, body, body.Id, damage, Combat.CombatK.DamageMagical);
        }
    }

    /// <summary>Ends the body's view. True when there was one.</summary>
    public bool End(Creature body, string reason = "ended")
    {
        if (!_views.Remove(body.Id, out var v)) return false;
        var sensor = _w.Get(v.Sensor) as Creature;
        if (sensor != null)
        {
            if (sensor.Player is { FamiliarMaster: not null } session) _w.System<FamiliarPossession>().Release(session);
            if (reason != ReasonManifested) Remove(sensor);
            else _w.After(LingerSeconds, () => Remove(sensor), persist: false);
        }
        Nwnx.NwnxEvent.Begin(_w, EndEvent, body)?.Add("SENSOR", sensor).Add("SUBJECT", _w.Get(v.Subject)).Add("REASON", reason).Fire();
        return true;
    }

    void Remove(Creature sensor)
    {
        _bodies.Remove(sensor);
        if (!sensor.IsDestroyed) _w.Destroy(sensor);
    }

    public void Step(float dt)
    {
        if (_views.Count == 0) return;
        foreach (var v in _views.Values.ToList())
        {
            var body = _w.Get(v.Body) as Creature;
            var sensor = _w.Get(v.Sensor) as Creature;
            if (body == null || body.IsDestroyed || body.IsDead) { if (body != null) End(body, "body"); else _views.Remove(v.Body); continue; }
            if (sensor == null || sensor.IsDestroyed || sensor.Player == null) { End(body, "released"); continue; }
            if (v.Until > 0 && _w.GameTime >= v.Until) { End(body, "time"); continue; }
            if (v.Subject == GameObject.InvalidId) continue;
            if (_w.Get(v.Subject) is not { IsDestroyed: false, Area: not null } subject || subject is Creature { IsDead: true }) { End(body, "gone"); continue; }
            if (subject.Area != sensor.Area || System.Numerics.Vector3.Distance(subject.Position, sensor.Position) > 1.5f) _w.Jump(sensor, subject.Location, teleport: false);
        }
    }

    // ------------------------------------------------------------------ scripts

    /// <summary>ViewFrom (push the creature, the creature viewed or OBJECT_INVALID, the spot, the seconds; pops the sensor or OBJECT_INVALID).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ViewFrom")]
    static void ViewFromCall(Nwnx.NwnxCall n)
    {
        float seconds = n.PopFloat();
        var at = n.PopLocation();
        var subject = n.PopObject();
        var body = n.PopObject<Creature>();
        n.Push(Nwnx.NwnxValue.Object(body != null ? Of(n.World).Start(body, subject, at, seconds)?.Id ?? GameObject.InvalidId : GameObject.InvalidId));
    }

    /// <summary>ViewEnd (push the body or its sensor; pops 1 when a view ended, 2 when there was none).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ViewEnd")]
    static void ViewEndCall(Nwnx.NwnxCall n)
    {
        var o = n.PopObject();
        var body = BodyOf(o!) ?? o as Creature;
        n.Push(body != null && Of(n.World).End(body) ? 1 : 2);
    }

    /// <summary>接口 313: ViewManifest (push the body or its sensor, the Concentration DC before the power's level, the cost factor; pops 1, or 2 when there is no view to manifest through).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ViewManifest")]
    static void ViewManifestCall(Nwnx.NwnxCall n)
    {
        int factor = n.PopInt(), dc = n.PopInt();
        var o = n.PopObject();
        var body = BodyOf(o!) ?? o as Creature;
        n.Push(body != null && Of(n.World).AllowManifest(body, dc, factor) ? 1 : 2);
    }

    /// <summary>ViewBody (push a sensor; pops its body, or OBJECT_INVALID for anything else).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ViewBody")]
    static void ViewBodyCall(Nwnx.NwnxCall n) =>
        n.Push(Nwnx.NwnxValue.Object(n.PopObject() is { } o && BodyOf(o) is { } body ? body.Id : GameObject.InvalidId));

    /// <summary>ViewSensor (push a body; pops the sensor it views through, or OBJECT_INVALID).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "ViewSensor")]
    static void ViewSensorCall(Nwnx.NwnxCall n) =>
        n.Push(Nwnx.NwnxValue.Object(n.PopObject<Creature>() is { } c && Of(n.World).SensorOf(c) is { } s ? s.Id : GameObject.InvalidId));
}
