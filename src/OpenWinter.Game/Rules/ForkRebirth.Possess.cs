using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 731 (3), the dracolich's way (Draconomicon), fork_rebirth column Possess 1 with an Anchor: killed, its spirit is in the
/// phylactery and each round looks for a body within 90 feet of it. The body it was in is taken at once. Else a corpse, Medium or
/// larger, of a true dragon (Charisma check DC 10), another dragon (15) or another reptile (20: a reptilian humanoid, or creature int
/// OW_REPTILE); one it fails against it can never take. With no such corpse it waits; the phylactery destroyed, it is gone.
/// In a body not its own it is a proto-dracolich for 2d4 days (<see cref="ProtoLocal"/>): it casts no spells and has no breath or
/// frightful presence, and has that body's looks, size, Strength, speed and natural armour. Then it is itself again.
/// OW_ON_REBIRTH carries PROTO 1 when it takes another body and 0 when the change is over.
/// </summary>
public sealed partial class ForkRebirth
{
    public const string ProtoLocal = "OW_PROTO_DRACOLICH", ProtoUntilLocal = "OW_PROTO_UNTIL", FailedLocal = "OW_POSSESS_FAILED",
        ReptileLocal = "OW_REPTILE", ProtoAppearanceLocal = "OW_PROTO_APPEARANCE_WAS", ProtoArmourLocal = "OW_PROTO_ARMOUR_WAS",
        ProtoBreathLocal = "OW_PROTO_BREATH_WAS";
    public const float PossessFeet = 90f;
    const int DragonRace = 11, ReptilianRace = 15, MediumSize = 3;
    const long RoundMs = 6000;

    /// <summary>The Charisma DC to take that corpse; 0 when it is no body for a dracolich.</summary>
    public static int PossessDc(World w, Creature corpse)
    {
        if (!corpse.IsDead || corpse.IsPC || corpse.Player != null || corpse.Size < MediumSize || corpse.Locals.Strings.ContainsKey(AtLocal)) return 0;
        if (ForkDragons.IsTrueDragon(w, corpse)) return 10;
        if (corpse.Race == DragonRace) return 15;
        return corpse.Race == ReptilianRace || corpse.Locals.Ints.GetValueOrDefault(ReptileLocal) > 0 ? 20 : 0;
    }

    static bool Within(GameObject a, GameObject b) =>
        a.Area != null && a.Area == b.Area && Vector3.Distance(a.Position, b.Position) <= PossessFeet * CreatureRules.FeetToMeters;

    /// <summary>One round's attempt of the spirit whose body is <paramref name="spirit"/>.</summary>
    void Seek(Creature spirit, Plan plan)
    {
        if (Anchor(_w, plan.Anchor) is not { } anchor || Where(_w, anchor) is not { Area: not null } place) { Unbind(spirit); return; }   // destroyed
        if (Within(spirit, place)) { Reclaim(spirit, anchor); return; }
        var failed = (spirit.Locals.Strings.GetValueOrDefault(FailedLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var best = place.Area!.Objects.OfType<Creature>()
            .Where(c => c != spirit && !c.IsDestroyed && Within(c, place) && !failed.Contains(c.Id.ToString()))
            .Select(c => (Corpse: c, Dc: PossessDc(_w, c))).Where(x => x.Dc > 0)
            .OrderBy(x => x.Dc).ThenByDescending(x => x.Corpse.Size).FirstOrDefault();
        if (best.Corpse is { } host)
        {
            if (ForkGraft.Roll("1d20") + CreatureRules.AbilityModifier(_w, spirit, NwRules.AbilityCha) >= best.Dc) { Possess(spirit, host, anchor); return; }
            spirit.Locals.Strings[FailedLocal] = string.Join(';', failed.Append(host.Id.ToString()));
            spirit.Locals.Touch(FailedLocal);
        }
        spirit.Locals.Strings[AtLocal] = (_w.Clock.TotalMs + RoundMs).ToString();   // next round
        _pending.Add(spirit.Id);
    }

    /// <summary>Its own body, with what it carries.</summary>
    void Reclaim(Creature spirit, GameObject anchor)
    {
        HitPoints.Resurrect(_w, spirit);
        if (spirit.IsDead) return;
        if (spirit.Player == null && !spirit.IsPC) spirit.IsDestroyable = true;
        spirit.CurrentHitPoints = spirit.MaxHitPoints;
        _w.MarkChanged(spirit);
        var ev = NwnxEvent.Begin(_w, Event, spirit)?.Add("CORPSE", spirit).Add("PROTO", 0);
        ev?.Add("ANCHOR", anchor);
        ev?.Fire();
    }

    void Possess(Creature spirit, Creature host, GameObject anchor)
    {
        var spot = host.Location;
        int size = host.Size, strength = host.Abilities[NwRules.AbilityStr], speed = CreatureRules.LandSpeedFeet(_w, host), armour = host.NaturalAC, looks = host.AppearanceType;
        if (Stand(spirit, spot, anchor, proto: true) is not { } body) return;
        _w.Destroy(host);
        CreatureRules.EnsureInit(_w, body);
        var l = body.Locals;
        l.Ints[ProtoLocal] = 1;
        l.Strings[ProtoUntilLocal] = (_w.Clock.TotalMs + ForkGraft.Roll("2d4") * 24L * _w.Clock.HourMs).ToString();
        l.Ints[ProtoAppearanceLocal] = body.AppearanceType;
        l.Ints[ProtoArmourLocal] = body.NaturalAC;
        l.Ints[ProtoBreathLocal] = l.Ints.GetValueOrDefault(ForkForms.NoBreathLocal);
        body.AppearanceType = looks;
        body.NaturalAC = armour;
        l.Ints[ForkForms.NoBreathLocal] = 1;
        l.Ints[ForkBodyScores.Locals[NwRules.AbilityStr]] = strength;
        l.Ints[ForkForms.SpeedLocal] = speed;
        ForkSizeChange.SetFormStep(_w, body, size - body.Size);
        foreach (var name in new[] { ProtoLocal, ProtoUntilLocal, ProtoAppearanceLocal, ProtoArmourLocal, ForkForms.NoBreathLocal, ForkBodyScores.Locals[NwRules.AbilityStr], ForkForms.SpeedLocal }) l.Touch(name);
        _w.MarkChanged(body);
        _proto.Add(body.Id);
        var ev = NwnxEvent.Begin(_w, Event, body)?.Add("CORPSE", spirit).Add("PROTO", 1);
        ev?.Add("ANCHOR", anchor);
        ev?.Fire();
    }

    /// <summary>The proto-dracolich's change is over (or it died in that shape): its own looks and body again.</summary>
    public static void EndProto(World w, Creature c)
    {
        var l = c.Locals;
        if (!l.Ints.Remove(ProtoLocal)) return;
        l.Strings.Remove(ProtoUntilLocal);
        ForkSizeChange.SetFormStep(w, c, 0);
        if (l.Ints.Remove(ProtoAppearanceLocal, out int looks)) c.AppearanceType = looks;
        if (l.Ints.Remove(ProtoArmourLocal, out int armour)) c.NaturalAC = armour;
        if (l.Ints.Remove(ProtoBreathLocal, out int breath) && breath != 0) l.Ints[ForkForms.NoBreathLocal] = breath; else l.Ints.Remove(ForkForms.NoBreathLocal);
        l.Ints.Remove(ForkBodyScores.Locals[NwRules.AbilityStr]);
        l.Ints.Remove(ForkForms.SpeedLocal);
        foreach (var name in new[] { ProtoLocal, ProtoUntilLocal, ProtoAppearanceLocal, ProtoArmourLocal, ProtoBreathLocal, ForkForms.NoBreathLocal, ForkBodyScores.Locals[NwRules.AbilityStr], ForkForms.SpeedLocal }) l.Touch(name);
        w.MarkChanged(c);
    }

    readonly HashSet<uint> _proto = [];

    void StepProto()
    {
        foreach (uint id in _proto.ToList())
        {
            if (_w.Get<Creature>(id) is not { } c || !c.Locals.Ints.ContainsKey(ProtoLocal)) { _proto.Remove(id); continue; }
            if (c.IsDead || !long.TryParse(c.Locals.Strings.GetValueOrDefault(ProtoUntilLocal), out long until) || _w.Clock.TotalMs < until) continue;
            _proto.Remove(id);
            EndProto(_w, c);
            NwnxEvent.Begin(_w, Event, c)?.Add("CORPSE", c).Add("PROTO", 0).Fire();
        }
    }
}
