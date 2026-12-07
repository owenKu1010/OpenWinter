using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 766 item 5 (PHB p.263, magic aura; tabletop rules): an item whose local string OW_FAKE_AURA is "none" or "school,strength"
/// (school 0-8 by SPELL_SCHOOL, strength 0 faint to 3 overwhelming) reads so to detect magic and to identification. One who tries to
/// identify it makes a Will save against the item's local int OW_FAKE_AURA_DC (once per creature): success sees the disguise and
/// identification goes on, failure reads the false aura. Artifacts can't be disguised.
/// </summary>
public static class ForkFakeAura
{
    public const string Local = "OW_FAKE_AURA", DcLocal = "OW_FAKE_AURA_DC", SeenLocal = "OW_FAKE_AURA_SEEN_";
    static readonly string[] Schools = { "通用", "防护", "咒法", "预言", "惑控", "塑能", "幻术", "死灵", "变化" };
    static readonly string[] Strengths = { "微弱", "中等", "强烈", "压倒性" };

    public sealed record Reading(bool Magic, int School, int Strength);

    public static Reading? Of(World w, Item item)
    {
        if (item.Locals.Strings.GetValueOrDefault(Local) is not { Length: > 0 } text || !Combat.ForkClassRules.Pnp(w) || ForkItemMagic.IsArtifact(w, item)) return null;
        if (text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return new Reading(false, 0, 0);
        var p = text.Split(',', StringSplitOptions.TrimEntries);
        if (p.Length < 2 || !int.TryParse(p[0], out int school) || !int.TryParse(p[1], out int strength)) return null;
        return new Reading(true, Math.Clamp(school, 0, 8), Math.Clamp(strength, 0, 3));
    }

    /// <summary>Someone tries to identify the item. True: carry on identifying; false: the false aura is all it learns.</summary>
    public static bool Study(World w, Creature c, Item item)
    {
        if (Of(w, item) is not { } fake) return true;
        string key = SeenLocal + c.Id;
        if (!item.Locals.Ints.TryGetValue(key, out int seen))
        {
            seen = w.System<Combat.CombatSystem>().SavingThrow(c, NwRules.SaveWill, item.Locals.Ints.GetValueOrDefault(DcLocal, 11), NwRules.SaveTypeAll, c) != 0 ? 2 : 1;
            item.Locals.Ints[key] = seen;
            item.Locals.Touch(key);
        }
        if (seen == 2) { w.Output?.SendMessage(c, "这件物品的魔法灵光是伪装的。"); return true; }
        w.Output?.SendMessage(c, fake.Magic ? $"鉴定结果：{Strengths[fake.Strength]}的{Schools[fake.School]}系灵光，看不出别的特性。" : "鉴定结果：看不出任何魔法。");
        return false;
    }
}
