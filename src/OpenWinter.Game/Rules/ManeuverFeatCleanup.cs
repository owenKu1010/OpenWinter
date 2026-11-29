using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 清理旧引擎留下的武术数据：
/// <list type="number">
/// <item>专长表里同一个招式专长重复出现（PRC 旧存档 + 我们同步都加过）→ 去重；</item>
/// <item>对应招式已经不在原生法术书里的专长（降级/换招式后的废数据）→ 删掉。</item>
/// </list>
/// 注意：武术的招式专长是施放入口（use-feat），所以「已知且还在用的」一定保留。
/// </summary>
public static class ManeuverFeatCleanup
{
    const string DoneKey = "ManeuverFeatCleanupDone2";

    static int CountManeuverFeats(World w, Creature c)
    {
        var stale = new HashSet<int>();
        foreach (var cc in c.Classes)
        {
            if (!PrcManeuvers.Exists(w, cc.Class)) continue;
            foreach (var m in PrcManeuvers.Catalog(w, cc.Class)) stale.Add(m.Feat);
        }
        int n = 0;
        foreach (int f in c.Feats) if (stale.Contains(f)) n++;
        return n;
    }

    public static int Run(World w, Creature c)
    {
        if (!Combat.RulesToggles.ManeuverFeatCleanup) return 0;
        if (c.Locals.Ints.GetValueOrDefault(DoneKey) != 0) return 0;
        bool martial = false;
        foreach (var cc in c.Classes) if (PrcManeuvers.Exists(w, cc.Class)) { martial = true; break; }
        if (!martial) return 0;
        c.Locals.Ints[DoneKey] = 1;

        // 已知招式（三个职业合并）→ 它们的专长必须保留一份
        var keep = new HashSet<int>();
        var stale = new HashSet<int>();
        foreach (var cc in c.Classes)
        {
            if (!PrcManeuvers.Exists(w, cc.Class)) continue;
            foreach (var m in PrcManeuvers.Catalog(w, cc.Class)) stale.Add(m.Feat);
            foreach (int feat in PrcManeuvers.Known(w, c, cc.Class)) keep.Add(feat);
        }
        if (stale.Count == 0) return 0;

        int removed = 0;
        var seen = new HashSet<int>();
        for (int i = c.Feats.Count - 1; i >= 0; i--)
        {
            int feat = c.Feats[i];
            if (!stale.Contains(feat)) continue;
            // 从后往前扫：第一次遇到的保留，之后的重复项删；不在已知列表里的也删
            bool keepThis = keep.Contains(feat) && seen.Add(feat);
            if (keepThis) continue;
            c.Feats.RemoveAt(i);
            removed++;
        }
        if (removed >= 0 && keep.Count >= 0)
            Diagnostics.PerfLog.Append($"[maneuver] cleaned up {removed} old maneuver feat entries ({c.Name}); maneuver feats left {CountManeuverFeats(w, c)}");
        return removed;
    }
}
