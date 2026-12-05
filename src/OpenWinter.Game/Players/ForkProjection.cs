using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Players;

/// <summary>
/// 接口 354 ②: the spirit leaves the body and acts alone (the lich's projection; both rule sets). <see cref="Start"/>
/// (OW_Project) makes a spirit: a copy of the player's character without anything carried, tagged
/// <see cref="SpiritTag"/>, that the player takes control of as of a possessed familiar. The body stays where it was,
/// helpless (an effect tagged <see cref="BodyTag"/>). It ends when the time is up, when a script ends it
/// (<see cref="End"/>, OW_Unproject), when the spirit dies or is gone, or when the player stops driving it (the body hurt,
/// a dismissal as for a familiar); the spirit then fades and <see cref="EndEvent"/> runs on the body. Uses a day and
/// how far it may go are the module's own. Not saved: a spirit never outlives a save (the body comes back to itself).
/// </summary>
public sealed class ForkProjection : IWorldSystem
{
    public const string SpiritTag = "OW_PROJECTION", BodyTag = "OW_PROJECTING", BodyLocal = "OW_PROJECTION_BODY", EndEvent = "OW_ON_PROJECTION_END";
    public const int Done = 1, Refused = 2;
    const float Every = 0.5f;

    sealed class Projection { public uint Spirit; public double Until; }

    readonly World _w;
    readonly Dictionary<uint, Projection> _active = new();        // by body
    float _wait;

    public ForkProjection(World w) => _w = w;

    /// <summary>The spirit a body has out, or null.</summary>
    public Creature? SpiritOf(Creature body) => _active.TryGetValue(body.Id, out var p) ? _w.Get<Creature>(p.Spirit) : null;

    /// <summary>The body a spirit belongs to, or null for any other creature.</summary>
    public Creature? BodyOf(Creature spirit) => spirit.Locals.Objects.TryGetValue(BodyLocal, out uint id) ? _w.Get<Creature>(id) : null;

    /// <summary>
    /// The player's own character sends a spirit out for <paramref name="seconds"/> (0 or less: until ended) on
    /// <paramref name="layer"/> of the plane layers (0 material; see <see cref="ForkPlaneLayer"/>). The spirit, or null: not a
    /// player's character in the scene, dead, already driving something else, or a view or projection already out.
    /// </summary>
    public Creature? Start(Creature body, float seconds, int layer = 0)
    {
        if (body.Player is not { IsDM: false, FamiliarMaster: null } session || session.Creature != body || body.IsDead || body.IsDestroyed
            || body.Area is not { } area || _active.ContainsKey(body.Id) || ForkPossession.IsPossessing(body) || ForkPossession.IsPossessed(body)
            || _w.System<ForkRemoteView>().SensorOf(body) != null || body.FamiliarController != null) return null;
        var at = new Location(area.Id, body.Position, body.FacingDegrees);
        if (_w.Inventory.CopyObject(body, at, null, SpiritTag, copyLocalState: false) is not Creature spirit) return null;
        foreach (var item in spirit.Equipment.Where(kv => EquipSlot.Index(kv.Key) < 14).Select(kv => kv.Value).Concat(spirit.Inventory).ToList())
            _w.Destroy(item);
        foreach (var slot in spirit.Equipment.Keys.Where(s => EquipSlot.Index(s) < 14).ToList()) spirit.Equipment.Remove(slot);
        spirit.Inventory.Clear();
        spirit.Gold = 0;
        spirit.Locals.Objects[BodyLocal] = body.Id;
        if (layer != ForkPlaneLayer.Material) ForkPlaneLayer.Set(_w, spirit, layer);
        if (!_w.System<FamiliarPossession>().PossessCreature(session, spirit)) { _w.Destroy(spirit); return null; }
        var fx = _w.System<EffectSystem>();
        var k = EffectConstants.Of(_w);
        fx.Apply(new Effect { Type = CombatK.EffectCutsceneParalyze, SubType = k.Extraordinary, Creator = body.Id, Tag = BodyTag }, k.Permanent, body, 0);
        _active[body.Id] = new Projection { Spirit = spirit.Id, Until = seconds > 0 ? _w.GameTime + seconds : 0 };
        return spirit;
    }

    /// <summary>Calls the spirit home (OW_Unproject): false when the body has none out.</summary>
    public bool End(Creature body, string reason = "ended")
    {
        if (!_active.Remove(body.Id, out var p)) return false;
        var spirit = _w.Get<Creature>(p.Spirit);
        if (spirit != null)
        {
            _w.System<FamiliarPossession>().ReleaseControl(spirit);
            _w.Destroy(spirit);
        }
        if (!body.IsDestroyed)
        {
            _w.System<EffectSystem>().RemoveWhere(body, e => e.Tag == BodyTag && e.Creator == body.Id, includeHidden: true);
            NwnxEvent.Begin(_w, EndEvent, body)?.Add("REASON", reason).Fire();
        }
        return true;
    }

    public void Step(float dt)
    {
        if (_active.Count == 0 || (_wait -= dt) > 0) return;
        _wait = Every;
        foreach (var (bodyId, p) in _active.ToList())
        {
            var body = _w.Get<Creature>(bodyId);
            if (body == null || body.IsDead) { if (body != null) End(body, "body"); else _active.Remove(bodyId); continue; }
            var spirit = _w.Get<Creature>(p.Spirit);
            string? why = spirit == null || spirit.IsDead ? "spirit"
                : p.Until > 0 && _w.GameTime >= p.Until ? "time"
                : body.Player is not { } s || s.Creature != spirit && s.FamiliarMaster != body ? "released" : null;
            if (why != null) End(body, why);
        }
    }
}
