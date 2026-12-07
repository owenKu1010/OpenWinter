using System.Numerics;
using OpenWinter.Content;

namespace OpenWinter.Client.Views.WorldFx.Logic;

/// <summary>
/// What moves on a tile: the animations the area turns on for it ("tiledefault" always, "animloop01" to "animloop03"
/// by the tile's three AnimLoop flags) and the model nodes they move, turn or resize.
/// </summary>
public static class TileLoops
{
    public static (List<ModelAnimation> Play, HashSet<int> Moving) Of(ModelData model, int loops)
    {
        var play = new List<ModelAnimation>();
        var moving = new HashSet<int>();
        if (model.Animations.TryGetValue("tiledefault", out var idle)) play.Add(idle);
        for (int n = 1; n <= 3; n++)
            if ((loops & (1 << (n - 1))) != 0 && model.Animations.TryGetValue($"animloop0{n}", out var loop)) play.Add(loop);
        play.RemoveAll(a => !a.Tracks.Values.Any(Moves));
        if (play.Count == 0) return (play, moving);
        // Parents come before children, so what hangs from a moving node is found in one pass.
        for (int i = 0; i < model.Parts.Count; i++)
        {
            var part = model.Parts[i];
            // A part the camera fades stays with the tile's fading geometry.
            if (part.TileFade) continue;
            if (part.Parent >= 0 && moving.Contains(part.Parent)
                || play.Any(a => a.Tracks.TryGetValue(part.Name, out var t) && Moves(t)))
                moving.Add(i);
        }
        return (play, moving);
    }

    /// <summary>Keys that differ: a single key, or the same one repeated, is a pose and not a motion.</summary>
    static bool Moves(AnimationTrack t) =>
        t.Positions.Distinct().Skip(1).Any() || t.Rotations.Distinct().Skip(1).Any() || t.Scales.Distinct().Skip(1).Any();
}
