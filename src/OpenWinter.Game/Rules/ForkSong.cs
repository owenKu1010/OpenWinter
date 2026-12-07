using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The by-label face of <see cref="ForkSongs"/> (requests 610 and 740: fork_song.2da is read by that one system).
/// OW_SongBegin starts the row of that Label, OW_SongEnd stops what the creature performs, and fork_auraeffect rows with a
/// label in their Song column are the aura the creature spreads while it performs it (the creature string
/// <see cref="Local"/>). Tabletop rules.
/// </summary>
public sealed class ForkSong(World world) : IWorldSystem
{
    public const string Table = ForkSongs.SongTable, Local = "OW_SONG";
    const float Scan = 3f;
    float _wait;

    public static bool Singing(Creature c, string label) =>
        c.Locals.Strings.GetValueOrDefault(Local) is { Length: > 0 } now && now.Split('|').Contains(label.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the creature can perform the song now: the feat, the ranks, the song level.</summary>
    public static bool Can(World w, Creature c, string label) =>
        ForkRaceGaps.Tabletop(w) && !c.IsDead && ForkSongs.RowOf(w, label) is >= 0 and var row && ForkSongs.Knows(w, c, row);

    /// <summary>Starts the song. False when it can't be performed or is no song.</summary>
    public bool Begin(Creature c, string label) => Can(world, c, label) && ForkSongs.Start(world, c, ForkSongs.RowOf(world, label)) == ForkSongs.Started;

    public bool End(Creature c) => ForkSongs.Stop(world, c);

    /// <summary>Songs aren't saved: what a loaded creature still says it performs is dropped.</summary>
    public void Step(float dt)
    {
        if ((_wait += dt) < Scan) return;
        _wait = 0;
        if (world.Resources.TwoDA(Table).RowCount == 0) return;
        foreach (var c in world.AllObjects.OfType<Creature>().ToList())
            if (c.Locals.Strings.ContainsKey(Local) && !ForkSongs.Playing(world, c)) ForkSongs.Note(world, c);
    }
}
