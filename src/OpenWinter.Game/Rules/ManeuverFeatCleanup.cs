using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 把旧引擎留在角色专长表里的武术招式迁进原生法术书，并删掉专长条目。
///
/// 以前 OW 把「学会招式」同步成 <c>cls_move.FeatID</c> 专长，施放也靠 use-feat；现在招式的唯一已知状态
/// 是 <c>CreatureClass.KnownSpells</c>。老存档里可能只有专长、没有书里的条目，所以这里先按专长把
/// 对应招式法术补进书里，再把所有招式专长（含 PRC 的 marker）从角色身上移除。
///
/// 只跑一次（<see cref="DoneKey"/>）；新角色没有招式专长，调用是空操作。
/// </summary>
public static class ManeuverFeatCleanup
{
    const string DoneKey = "ManeuverFeatCleanupDone3";

    public static int Run(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(DoneKey) != 0) return 0;
        bool martial = false;
        foreach (var cc in c.Classes)
            if (PrcManeuvers.Exists(w, cc.Class)) { martial = true; break; }
        if (!martial) return 0;
        c.Locals.Ints[DoneKey] = 1;

        int moved = 0, removed = 0;
        var stale = new HashSet<int>();
        foreach (var cc in c.Classes)
        {
            if (!PrcManeuvers.Exists(w, cc.Class)) continue;
            var catalog = PrcManeuvers.Catalog(w, cc.Class);
            foreach (var m in catalog)
            {
                stale.Add(m.Feat);
                if (m.Marker >= 0) stale.Add(m.Marker);
                bool hadFeat = c.Feats.Contains(m.Feat) || (m.Marker >= 0 && c.Feats.Contains(m.Marker));
                if (!hadFeat) continue;
                bool inBook = false;
                for (int l = 0; l < 10 && !inBook; l++) inBook = cc.KnownSpells[l].Contains(m.Spell);
                if (!inBook && m.Spell >= 0)
                {
                    cc.KnownSpells[Math.Clamp(m.Level, 0, 9)].Add(m.Spell);
                    moved++;
                }
            }
        }

        for (int i = c.Feats.Count - 1; i >= 0; i--)
        {
            if (!stale.Contains(c.Feats[i])) continue;
            c.Feats.RemoveAt(i);
            removed++;
        }

        if (moved > 0 || removed > 0)
            Diagnostics.PerfLog.Append($"[maneuver] moved {moved} maneuver(s) into the spellbook, removed {removed} old feat entries ({c.Name})");
        return moved + removed;
    }
}
