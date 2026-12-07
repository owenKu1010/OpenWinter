using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 719 item 3, the pure creature's mind link (Planar Handbook; tabletop rules only): creatures with the same string
/// local <see cref="Local"/>, within 300 feet in one area, share their watch. While one of them isn't flat-footed none is,
/// and none counts as flanked unless all of them are. (Telepathy itself is OW_TELEPATHY.)
/// </summary>
public static class ForkSharedWatch
{
    public const string Local = "OW_SHARED_WATCH";
    public const float Range = 91.44f;

    /// <summary>The others linked with <paramref name="c"/> now.</summary>
    public static List<Creature> Others(World w, Creature c) =>
        c.Area != null && c.Locals.Strings.GetValueOrDefault(Local) is { Length: > 0 } link && ForkClassRules.Pnp(w)
            ? c.Area.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead && !o.IsDestroyed
                && o.Locals.Strings.GetValueOrDefault(Local) == link && System.Numerics.Vector3.Distance(o.Position, c.Position) <= Range).ToList()
            : [];

    static bool Unready(World w, Creature c) =>
        w.System<CombatSystem>().TargetOf(c) == GameObject.InvalidId || Rules.ForkRaceFeats.FlatFooted(w, c);

    /// <summary>Whether one linked with <paramref name="c"/> is ready, so <paramref name="c"/> is too.</summary>
    public static bool Warned(World w, Creature c) => Others(w, c).Any(o => !Unready(w, o));
}
