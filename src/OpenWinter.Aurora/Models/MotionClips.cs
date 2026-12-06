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
/// <para>接口 502: fork_motion_app.2da (columns Appearance, Motion, Model1 to Model4) names the models for one
/// appearance's motion and comes before fork_motion's row; a creature whose appearance is listed there borrows even
/// when it is a simple model (not part-based), if the borrowed model's nodes are those of its skeleton
/// (<see cref="Fits"/>). Clips whose names begin with <see cref="OwPrefix"/> that the creature lacks are brought in
/// too (ow_takeoff, ow_land, ow_glide, ow_dive), so a script's PlayCustomAnimation finds them.</para>
/// </summary>
public static class MotionClips
{
    public const string Table = "fork_motion";
    /// <summary>接口 502: models per appearance and motion.</summary>
    public const string AppearanceTable = "fork_motion_app";
    /// <summary>接口 502: clips a model has that the creature doesn't are brought in only with this start.</summary>
    public const string OwPrefix = "ow_";
    public const int Columns = 4;
    static readonly string[][] Stock = [[], ["a_flying", "wg_succubus2"]];

    /// <summary>接口 502: the models fork_motion_app.2da names for this appearance and motion (none: empty).</summary>
    public static IReadOnlyList<string> ForAppearance(ResMan rm, int appearance, int motion)
    {
        var list = new List<string>();
        if (appearance < 0 || motion <= 0) return list;
        var table = rm.TwoDA(AppearanceTable);
        for (int row = 0; row < table.RowCount && list.Count == 0; row++)
        {
            if (table.GetInt(row, "Appearance", -1) != appearance || table.GetInt(row, "Motion", 0) != motion) continue;
            for (int i = 1; i <= Columns; i++)
                if (table.Get(row, "Model" + i) is { Length: > 0 } name) list.Add(name.ToLowerInvariant());
        }
        return list;
    }

    /// <summary>The animation models to look for, in order. With an appearance, its row in fork_motion_app.2da first.</summary>
    public static IReadOnlyList<string> Candidates(ResMan rm, int motion, int appearance = -1)
    {
        if (motion <= 0) return [];
        if (ForAppearance(rm, appearance, motion) is { Count: > 0 } own) return own;
        var table = rm.TwoDA(Table);
        if (table.RowCount == 0) return motion < Stock.Length ? Stock[motion] : [];
        var list = new List<string>();
        for (int i = 1; i <= Columns; i++)
            if (table.Get(motion, "Model" + i) is { Length: > 0 } name) list.Add(name.ToLowerInvariant());
        return list;
    }

    /// <summary>The first candidate that is installed and has clips; null when none is.</summary>
    public static ModelData? Source(ModelCache models, ResMan rm, int motion, int appearance = -1)
    {
        foreach (var name in Candidates(rm, motion, appearance))
            if (rm.Contains(name, ResType.Mdl) && models.Get(name) is { } model && models.AllAnimations(model).Any()) return model;
        return null;
    }

    /// <summary>
    /// 接口 502: whether a borrowed model was made for this skeleton: nearly all the nodes its clips move (80% or more)
    /// are nodes of the model, whose names are what the clips are bound by.
    /// </summary>
    public static bool Fits(ModelCache models, ModelData model, ModelData borrowed)
    {
        var moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, anim, _) in models.AllAnimations(borrowed))
            foreach (var node in anim.Tracks.Keys) moved.Add(node);
        if (moved.Count == 0) return false;
        int found = moved.Count(node => model.FindPart(node) >= 0);
        return found * 5 >= moved.Count * 4;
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
        // 接口 502: the clips of its own kind that the creature has no clip for are brought in as they are named.
        foreach (var (name, other) in theirs)
            if (name.StartsWith(OwPrefix, StringComparison.OrdinalIgnoreCase) && !clips.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                clips.Add(new MotionClip(name, other, true, toRoot * models.AnimationScale(borrowed!, name), true));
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
