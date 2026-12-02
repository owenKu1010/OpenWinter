using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// 一键 buff（选装 mod，选项 → 游戏玩法 → 便利性调整，默认关）：
/// 把角色**已经准备 / 学会**的自身增益法术依次放出去。
///
/// 走正常施法链路，不是凭空加效果：
/// <list type="bullet">
/// <item>每个法术先用 <see cref="SpellSlots.Find"/> 挑一个真实法术位，挑不到就跳过；</item>
/// <item>法术位在该次施法结束时按原规则消耗（<see cref="CastSpellAction"/> 不带 Cheat）；</item>
/// <item>施法者等级来自该法术位所属职业，超魔也由该位决定——准备的是强效石肤就按强效结算。</item>
/// </list>
///
/// 筛选口径：非敌对（spells.2da HostileSetting）、是普通法术（UserType 1）、能指向自己
/// （Range 为 P，或 TargetType 含自身/单生物位）、当前确实有可用法术位；
/// 已经在身上生效的同名法术不再施放，免得白扣法术位。
/// </summary>
public static class QuickBuff
{
    /// <summary>能施放的自身增益法术，环位从高到低（先放贵的，免得低环先占位）。</summary>
    public static List<int> Candidates(World w, Creature pc)
    {
        var seen = new HashSet<int>();
        var found = new List<(int Spell, int Level)>();
        foreach (var cc in pc.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool memorises = CreatureRules.MemorizesSpells(w, cc.Class);
            for (int level = 0; level <= 9; level++)
            {
                IEnumerable<int> spells = memorises
                    ? cc.Memorized[level].Where(m => m.Ready).Select(m => m.Spell)
                    : cc.KnownSpells[level];
                foreach (int spell in spells)
                {
                    if (spell < 0 || !seen.Add(spell)) continue;
                    if (IsSelfBuff(w, pc, spell)) found.Add((spell, level));
                }
            }
        }
        return found.OrderByDescending(x => x.Level).Select(x => x.Spell).ToList();
    }

    /// <summary>把候选法术逐个排进行动队列，返回排入的个数。</summary>
    public static int Cast(World w, Creature pc)
    {
        var list = Candidates(w, pc);
        foreach (int spell in list)
        {
            ActionQueues.EnqueuePlayerTask(w, pc, new CastSpellAction
            {
                Spell = spell,
                Target = pc.Id,
                FromPlayer = true,
                // 由法术位决定用哪套超魔：准备的若是强效/延时版本，这里会挑到位并按它结算
                MetaMagic = SpellSlots.MetaAny,
            });
        }
        return list.Count;
    }

    static bool IsSelfBuff(World w, Creature pc, int spell)
    {
        if (!SpellTable.Exists(w, spell)) return false;
        // 只认普通法术：特殊能力、专长、物品自带的不算「buff」
        if (SpellTable.UserType(w, spell) != 1) return false;
        if (SpellTable.Hostile(w, spell)) return false;
        if (!CanTargetSelf(w, spell)) return false;
        // 已经在生效就不重复放，省一个法术位
        if (pc.Effects.Any(e => e.SpellId == spell)) return false;
        // 关键一条：现在真有一个能放它的法术位
        return SpellSlots.Find(w, pc, spell, SpellSlots.MetaAny, -1, 0, spontaneous: false, anyMetaInClass: true) != null;
    }

    /// <summary>能否对自己施放：Range 为 P（personal），或 TargetType 含自身(1)/单生物(2) 位。</summary>
    static bool CanTargetSelf(World w, int spell)
    {
        if (SpellTable.IsPersonal(w, spell)) return true;
        string raw = SpellTable.Table(w).Get(spell, "TargetType").Trim();
        if (raw.Length == 0) return false;
        bool hex = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        if (!int.TryParse(hex ? raw[2..] : raw, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out int bits)) return false;
        return (bits & 3) != 0;
    }
}
