using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Society;

/// <summary>
/// Whether a creature hears another's voice (the war chanter's songs; a fork addition for the tabletop rules). Unlike
/// perception it has no range of its own, ignores whether the source can be seen, and is worked out on the spot.
/// No sound gets into, out of or through a zone of silence. Around a corner or through an open door a voice carries as
/// the game's own hearing has it (rooms of interior and underground areas; open air outdoors). Through a wall or a
/// closed door it takes a Listen check against the tabletop's DC (Player's Handbook, Listen): 0 for a voice, +1 per
/// 10 feet, +5 through a door, +15 through a stone wall. The listener takes 10, so a song doesn't flicker each round.
/// </summary>
public static class ForkSound
{
    const float FeetPerMetre = 1 / 0.3048f;
    const int DoorDC = 5, WallDC = 15;

    public static bool Hears(World w, Creature listener, Creature source)
    {
        if (listener == source) return !Silenced(w, source);
        if (listener.Area is not { } area || area != source.Area) return false;
        if (PerceptionSystem.Has(listener, PerceptionSystem.EffectDeaf) || Silenced(w, listener) || Silenced(w, source)) return false;
        if (ZoneBetween(w, listener, source)) return false;
        if (LineOfSight.Between(w, listener, source)) return true;
        var rooms = RoomVisibility.ForSound(w, area);
        if (rooms == null || rooms.AllowsPerception(area, listener.Position, source.Position)) return true;
        int dc = (DoorBetween(area, listener.Position, source.Position) ? DoorDC : WallDC)
            + (int)(Vector3.Distance(listener.Position, source.Position) * FeetPerMetre / 10);
        return 10 + w.System<SkillSystem>().Rank(listener, SkillIds.Listen) >= dc;
    }

    /// <summary>Silenced itself, or standing in a zone of silence whatever it did to resist the spell.</summary>
    internal static bool Silenced(World w, Creature c) =>
        PerceptionSystem.Has(c, PerceptionSystem.EffectSilence) || Zones(w, c.Area).Any(z => z.Contains(c.Position));

    static IEnumerable<AreaOfEffect> Zones(World w, Area? area) => w.System<EffectSystem>().AreasOfEffect.Where(z =>
        z.Area == area && area != null && w.Resources.TwoDA("vfx_persistent").Get(z.AoeId, "LABEL") == "VFX_MOB_SILENCE");

    /// <summary>The straight way between the two crosses a zone of silence.</summary>
    static bool ZoneBetween(World w, Creature a, Creature b) => Zones(w, a.Area).Any(z => z.Contains(Nearest(a.Position, b.Position, z.Position)));

    /// <summary>A closed door stands on the straight line between two points (its centre within 1.5 m of it).</summary>
    static bool DoorBetween(Area area, Vector3 a, Vector3 b) => area.Doors.Any(d =>
        !d.IsOpen && !d.Broken && Vector3.Distance(Nearest(a, b, d.Position), d.Position) <= 1.5f);

    static Vector3 Nearest(Vector3 a, Vector3 b, Vector3 p)
    {
        var d = b - a;
        float len = d.LengthSquared();
        return len < 1e-6f ? a : a + d * Math.Clamp(Vector3.Dot(p - a, d) / len, 0, 1);
    }

    /// <summary>HearsVoice (push the source, then the listener; pops 1 it hears it, 2 it doesn't).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "HearsVoice")]
    static void HearsVoice(Nwnx.NwnxCall n)
    {
        var listener = n.PopObject() as Creature;
        var source = n.PopObject() as Creature;
        n.Push(listener != null && source != null && Hears(n.World, listener, source) ? 1 : 2);
    }
}
