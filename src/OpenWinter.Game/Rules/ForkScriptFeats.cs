using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 681: feats the module's scripts are not to see under tabletop rules, because the engine gives their effect itself and PRC8's compiled
/// scripts would give it a second time. fork_feat_save.2da, optional columns: HideScript 1 = the script function GetHasFeat answers FALSE for the
/// row's Feat; Except = script names (';' between) that still see it. Only that script function: the engine's own checks are unchanged.
/// </summary>
public static class ForkScriptFeats
{
    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, HashSet<string>>> Read = new();

    static Dictionary<int, HashSet<string>> Hidden(TwoDA t)
    {
        var hidden = new Dictionary<int, HashSet<string>>();
        if (t.ColumnIndex("HideScript") < 0) return hidden;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "HideScript", 0) != 1 || t.GetInt(r, "Feat", -1) is not (>= 0 and var feat)) continue;
            if (!hidden.TryGetValue(feat, out var except)) hidden[feat] = except = new(StringComparer.OrdinalIgnoreCase);
            if (t.ColumnIndex("Except") >= 0 && t.Get(r, "Except") is var names && names != "****")
                except.UnionWith(names.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        return hidden;
    }

    /// <summary>Whether GetHasFeat called by the script is to answer FALSE for the feat.</summary>
    public static bool HiddenFrom(World w, int feat, string script) =>
        Read.GetValue(w.Resources.TwoDA("fork_feat_save"), Hidden).TryGetValue(feat, out var except) && !except.Contains(script) && ForkRaceGaps.Tabletop(w);
}
