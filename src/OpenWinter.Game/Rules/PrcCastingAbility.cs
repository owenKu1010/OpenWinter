using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC 职业在 classes.2da 里大多没填 <c>SpellcastingAbil</c>（原版只给 11 个基础职业填了），
/// 于是 OW 算「高属性奖励法术位」时会查不到施法属性、直接不给奖励位。
///
/// 这里按 PRC 自己的 <c>inc_newspellbook.nss: GetAbilityScoreForClass()</c> 的分组补上映射，
/// 奖励法术位与豁免 DC 的属性不一定相同：卷宗学者奖励位按感知、DC 按智力；天眷之魂（Favoured Soul）奖励位按魅力、DC 按感知。
/// </summary>
public static class PrcCastingAbility
{
    static readonly int[] Wis = [2, 3, 6, 7, 31, 42, 64, 118, 157, 167, 218, 221, 233, 246, 247];
    static readonly int[] Int = [10, 30, 62, 74, 79, 102, 136, 145, 190];
    static readonly int[] Cha = [1, 9, 15, 17, 25, 28, 61, 73, 93, 104, 148, 187, 224, 225, 237];

    /// <summary>这个职业的施法属性（ABILITY_*），查不到返回 -1。</summary>
    public static int Of(int cls) =>
        Wis.Contains(cls) ? NwRules.AbilityWis
        : Int.Contains(cls) ? NwRules.AbilityInt
        : Cha.Contains(cls) ? NwRules.AbilityCha
        : -1;

    /// <summary>算「每日奖励法术位」用的属性：卷宗按感知（PRC 的 GetSlotCount 特判），其余同施法属性。</summary>
    public static int ForBonusSlots(int cls) =>
        cls == ArchvSpellbook.ClassArchivist ? NwRules.AbilityWis : Of(cls);

    /// <summary>这个世界里「要 10 + 环级才能施放」看的属性，-1 没有。卷宗学者看智力（它的奖励位才看感知），其余同奖励位。</summary>
    public static int Required(World w, int cls) =>
        cls == ArchvSpellbook.ClassArchivist ? DC(w, cls) : Slots(w, cls);

    /// <summary>法术豁免 DC 用的属性：天眷之魂按感知，其余同施法属性（卷宗按智力）。</summary>
    public static int ForDC(int cls) => cls == ClassFavouredSoul ? NwRules.AbilityWis : Of(cls);

    const int ClassFavouredSoul = 225, ClassHealer = 64;

    /// <summary>奖励法术位的属性：classes.2da 有填就照填的，空白才查上面的表。</summary>
    public static int SlotsOf(string column, int cls) =>
        NwRules.AbilityFromLabel(column) is >= 0 and var filled ? filled : ForBonusSlots(cls);

    /// <summary>豁免 DC 的属性：classes.2da 有填就照填的，空白才查上面的表。</summary>
    public static int DCOf(string column, int cls) =>
        NwRules.AbilityFromLabel(column) is >= 0 and var filled ? filled : ForDC(cls);

    /// <summary>The creature's own casting ability for the bonus slots: a taken variant's CastAbility, else the class's (E12).</summary>
    public static int Slots(World w, Creature c, int cls) =>
        Progression.ForkVariantEffects.CastAbility(w, c, cls) is >= 0 and var v ? v : Slots(w, cls);

    /// <summary>The creature's own ability for the spells' DC: a taken variant's CastAbility, else the class's (E12).</summary>
    public static int DC(World w, Creature c, int cls) =>
        Progression.ForkVariantEffects.CastAbility(w, c, cls) is >= 0 and var v ? v : DC(w, cls);

    /// <summary>The creature's own ability that must be 10 + the spell level: a taken variant's CastAbility, else the class's (E12).</summary>
    public static int Required(World w, Creature c, int cls) =>
        Progression.ForkVariantEffects.CastAbility(w, c, cls) is >= 0 and var v ? v : Required(w, cls);

    /// <summary>这个世界里职业的奖励法术位属性，-1 没有。</summary>
    public static int Slots(World w, int cls) => SlotsOf(w.Resources.TwoDA("classes").Get(cls, "SpellcastingAbil"), cls);

    /// <summary>这个世界里职业的豁免 DC 属性，-1 没有。治疗者填的是感知，PnP 的 DC 用魅力（奖励位仍是感知），经典照填的。</summary>
    public static int DC(World w, int cls)
    {
        var classes = w.Resources.TwoDA("classes");
        if (cls == ClassHealer && classes.Get(cls, "Label").Equals("Healer", StringComparison.OrdinalIgnoreCase) && Combat.ForkClassRules.Pnp(w))
            return NwRules.AbilityCha;
        return DCOf(classes.Get(cls, "SpellcastingAbil"), cls);
    }

    /// <summary>法术书上显示的属性：奖励位与 DC 不同的职业两个都写（CHA / WIS），没有是空字串。</summary>
    public static string Shown(int slots, int dc)
    {
        string a = Name(slots), b = Name(dc);
        return a == b || b.Length == 0 ? a : a.Length == 0 ? b : $"{a} / {b}";
    }

    static string Name(int ability) => ability is >= 0 and < 6 ? Names[ability] : "";
    static readonly string[] Names = ["STR", "DEX", "CON", "INT", "WIS", "CHA"];
}
