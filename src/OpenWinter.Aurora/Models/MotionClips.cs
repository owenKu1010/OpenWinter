using OpenWinter.Aurora.Resources;
using OpenWinter.Content;

namespace OpenWinter.Aurora.Models;

/// <summary>A creature clip to build: whose it is and what its positions are scaled by.</summary>
public readonly record struct MotionClip(string Name, ModelAnimation Animation, bool Inherited, float Scale, bool Borrowed);

/// <summary>
/// Clips borrowed for a motion (a fork addition): a flying, swimming, climbing or grappled creature keeps its own
/// skeleton and plays another animation model's clips of the same names. Which model is the first installed one of
/// fork_motion.2da's row for the motion (row = the motion number; columns Model1 to Model4). Without the table, flying
/// looks for Project Q's a_flying and then CEP's wg_succubus2; the other motions have none. With no model installed
/// nothing changes. The packs are only named, never shipped.
/// </summary>
public static class MotionClips
{
    public const string Table = "fork_motion";
    public const int Columns = 4;
    static readonly string[][] Stock = [[], ["a_flying", "wg_succubus2"]];

    /// <summary>The animation models to look for, in order.</summary>
    public static IReadOnlyList<string> Candidates(ResMan rm, int motion)
    {
        if (motion <= 0) return [];
        var table = rm.TwoDA(Table);
        if (table.RowCount == 0) return motion < Stock.Length ? Stock[motion] : [];
        var list = new List<string>();
        for (int i = 1; i <= Columns; i++)
            if (table.Get(motion, "Model" + i) is { Length: > 0 } name) list.Add(name.ToLowerInvariant());
        return list;
    }

    /// <summary>The first candidate that is installed and has clips; null when none is.</summary>
    public static ModelData? Source(ModelCache models, ResMan rm, int motion)
    {
        foreach (var name in Candidates(rm, motion))
            if (rm.Contains(name, ResType.Mdl) && models.Get(name) is { } model && models.AllAnimations(model).Any()) return model;
        return null;
    }

    /// <summary>
    /// The clips of <paramref name="model"/> with those <paramref name="borrowed"/> also has (through its own
    /// supermodels) taken from it; a clip it lacks stays the model's own. A borrowed clip is written for the skeleton
    /// at the root of the chain (a_ba), so its positions take the whole of the model's scale down to that root: the
    /// model's chain cannot be asked, the clip is not on it.
    /// </summary>
    public static List<MotionClip> Clips(ModelCache models, ModelData model, ModelData? borrowed)
    {
        var theirs = new Dictionary<string, ModelAnimation>(StringComparer.OrdinalIgnoreCase);
        if (borrowed != null)
            foreach (var (name, anim, _) in models.AllAnimations(borrowed)) theirs[name] = anim;
        float toRoot = theirs.Count == 0 ? 1f : ScaleToRoot(models, model);
        var clips = new List<MotionClip>();
        foreach (var (name, anim, inherited) in models.AllAnimations(model))
            clips.Add(theirs.TryGetValue(name, out var other)
                ? new MotionClip(name, other, true, toRoot * models.AnimationScale(borrowed!, name), true)
                : new MotionClip(name, anim, inherited, models.AnimationScale(model, name), false));
        return clips;
    }

    /// <summary>What a clip of the last model of the chain is scaled by on this model.</summary>
    public static float ScaleToRoot(ModelCache models, ModelData model)
    {
        float scale = 1f;
        var current = model;
        for (int depth = 0; depth < 8; depth++)
        {
            var next = string.IsNullOrEmpty(current.Supermodel) ? null : models.Get(current.Supermodel);
            if (next == null) break;
            scale *= current.AnimationScale;
            current = next;
        }
        return scale;
    }
}
