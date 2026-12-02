using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// 卷宗学者（Archivist）的原生「抄录卷轴」入口。
///
/// 规则全在 <see cref="ArchvSpellbook"/>（逐条对应 PRC 的 <c>prc_archv_lspell.nss</c>），
/// 这里只负责客户端能拿到的东西：
/// <list type="bullet">
/// <item><c>archv-scrolls</c>：背包里哪些卷轴现在能学／为什么不能学；</item>
/// <item><c>archv-scribe</c> <c>{item}</c>：真抄录（掷 Lore 检定、消耗一张、写进原生法术书）。</item>
/// </list>
/// 已学法术存在角色自己的 <see cref="CreatureClass.KnownSpells"/> 里（和存档一起走），
/// 不再是 PRC 那张「存读档才看得见」的持久数组。
/// </summary>
public static class ArchvRequests
{
    [ClientRequest("archv-scrolls")]
    static void Scrolls(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        int ci = pc.Classes.FindIndex(c => c.Class == ArchvSpellbook.ClassArchivist);
        if (ci < 0) return;
        int classLevel = pc.Classes[ci].Level;
        var ipSpells = w.Resources.TwoDA("iprp_spells");
        var spells = w.Resources.TwoDA("spells");
        var list = new List<object>();
        foreach (var item in w.Inventory.AllItems(pc))
        {
            if (item.IsDestroyed || !ArchvSpellbook.IsScrollLike(item)) continue;
            var check = ArchvSpellbook.Check(w, pc, item);
            int spell = check.Spell >= 0 ? check.Spell : ArchvSpellbook.ScrollSpell(w, item);
            int strref = spell >= 0 ? spells.GetInt(spell, "Name", -1) : -1;
            list.Add(new
            {
                item = item.Id,
                name = item.Name.Resolve(w.Resources.Talk),
                icon = w.Inventory.Icon(item, pc),
                stack = item.StackSize,
                spell,
                spellName = strref >= 0 ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : "",
                icon2 = spell >= 0 ? spells.Get(spell, "IconResRef").ToLowerInvariant() : "",
                level = check.Level,
                ok = check.Ok,
                reason = check.Reason ?? "",
                scroll = item.Identified ? PlayIcon(ipSpells, item) : "",
            });
        }
        string knownList = string.Join(",", Enumerable.Range(0, 10)
            .SelectMany(l => pc.Classes[ci].KnownSpells[l]).Distinct());
        w.Output?.Notify("archv-scrolls", pc, new
        {
            classLevel,
            maxLevel = ArchvSpellbook.MaxSpellLevelFor(w, pc),
            lore = CreatureRules.SkillRank(w, pc, Skills.SkillIds.Lore),
            known = knownList,
            scrolls = list,
        }, pc);
    }

    static string PlayIcon(TwoDA ipSpells, Item item)
    {
        foreach (var p in item.Properties)
            if (p.Valid && p.Type == ItemRules.PropCastSpell)
                return ipSpells.Get(p.SubType, "Icon").ToLowerInvariant();
        return "";
    }

    [ClientRequest("scribe-scroll")]
    static void Scribe(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        var item = r.Obj<Item>("item");
        if (pc.IsDead || !pc.Commandable || item == null) return;
        if (w.Inventory.Owner(item) != pc) return;
        int classId = r.Int("class", ArchvSpellbook.ClassArchivist);
        // 只认轮盘给过的职业；学不了的照原版回提示（已会、等级不够、对立学派……）
        if (ScrollScribing.Offers(w, pc, item).All(c => c.Class != classId)) return;
        var (ok, message) = ScrollScribing.Scribe(w, pc, item, classId);
        if (message.Length > 0) w.Output?.SendMessage(pc, message);
        if (ok) w.System<AbilitiesFeed>().Soon(pc);
    }
}
