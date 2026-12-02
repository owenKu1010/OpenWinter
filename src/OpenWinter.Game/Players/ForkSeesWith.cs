using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Players;

/// <summary>
/// Seeing through another creature's eyes (a fork addition: Draconomicon p.123 dragon's neighbour "mind link", PHB
/// familiar empathic link, arcane eye and the like). A player character's local object OW_SEES_WITH names a creature:
/// while it is set, every creature that one perceives (sees or hears) is shown to this player as if the player's own
/// character perceived it. Only what the player is shown: sneak attack, stealth, attacks of opportunity and the
/// character's own perception don't change. The creature must be in the same area as the character (the client shows
/// one area); elsewhere, dead or gone it shows nothing. Not saved: the script that sets it sets it again after a load,
/// and removing the local ends it. Both rule sets.
/// </summary>
public static class ForkSeesWith
{
    public const string Local = "OW_SEES_WITH";

    /// <summary>The creature whose perception the viewer shares now, if any.</summary>
    public static Creature? Eyes(World w, Creature viewer) =>
        viewer.Locals.Objects.GetValueOrDefault(Local) is var id and not 0 && id != viewer.Id
        && w.Get<Creature>(id) is { IsDestroyed: false, IsDead: false } eyes && eyes.Area != null && eyes.Area == viewer.Area
            ? eyes : null;

    /// <summary>Whether the shared eyes see (and, with <paramref name="heard"/>, hear) the target now.</summary>
    public static (bool Seen, bool Heard) Perceives(World w, Creature viewer, Creature target)
    {
        if (Eyes(w, viewer) is not { } eyes || eyes == target || eyes.Society.PerceptionArea != eyes.Area!.Id
            || Rules.ForkUnaware.Of(viewer, target)) return (false, false);   // 接口 287
        return (eyes.Society.Seen.Contains(target.Id), eyes.Society.Heard.Contains(target.Id));
    }
}
