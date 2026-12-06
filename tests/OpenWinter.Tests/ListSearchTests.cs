using OpenWinter.Client.Gameplay;
using Xunit;

public class ListSearchTests
{
    // The class reasons read their wording from cn.tsv, whichever test class runs first.
    static ListSearchTests() => OpenWinter.Tests.ClassReasonTable.Install();

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("死灵", true)]
    [InlineData("真死灵师", true)]
    [InlineData("true necro", true)]
    [InlineData("TrueNecro", true)]
    [InlineData("true_necromancer", true)]
    [InlineData("necro true", true)]
    [InlineData("necro wizard", false)]
    [InlineData("法师", false)]
    public void FindsByShownNameOrLabel(string query, bool found) =>
        Assert.Equal(found, ListSearch.Matches(query, "真死灵师", "True_Necro", "True Necromancer"));

    [Theory]
    [InlineData("zsls", "真死灵师", true)]
    [InlineData("sls", "真死灵师", true)]
    [InlineData("fz", "飞贼", true)]
    [InlineData("dfz", "盗法者", true)]
    [InlineData("jtbw", "街头霸王", true)]
    [InlineData("wzdr", "无踪短刃", true)]
    [InlineData("dctxj", "地城探险家", true)]
    [InlineData("bxs", "博学士", true)]
    // 每个声母都要分得对（分界字选错会让整段字母偏掉）
    [InlineData("abcdefgh", "暗暴刺盗恶法歌海", true)]
    [InlineData("jklmnopq", "剑狂灵魔牛欧破骑", true)]
    [InlineData("rstwxyz", "人圣天亡血影战", true)]
    [InlineData("lllm", "林龙领猛", true)]
    [InlineData("zzzcs", "真宗尊纯死", true)]
    [InlineData("xls", "血鞭", false)]
    [InlineData("fs", "飞贼", false)]
    public void FindsByPinyinInitials(string query, string name, bool found) =>
        Assert.Equal(found, ListSearch.Matches(query, name));

    [Theory]
    [InlineData("Requires 8 ranks in 躲藏.", "需要技能躲藏 8 级")]
    [InlineData("Requires a base attack bonus of +5.", "需要基本攻击加值 +5")]
    [InlineData("Requires the race: 精灵 or 半精灵.", "需要种族：精灵 或 半精灵")]
    [InlineData("Requires a base Will save of 4.", "需要基础意志豁免 4")]
    [InlineData("A character can have at most 8 classes.", "一个角色最多只能兼 8 个职业。")]
    [InlineData("Requires the feat 武器专攻（徒手击打）.", "需要专长：武器专攻（徒手击打）")]
    [InlineData("Requires the ability to cast 次级异界盟友 or 异界盟友.", "需要能施放：次级异界盟友 或 异界盟友")]
    [InlineData("Requires the ability to cast level 3 arcane spells.", "需要能施放 3 级奥术")]
    [InlineData("Requires the language 龙语.", "需要语言：龙语")]
    [InlineData("Requires 2 of these languages: 龙语, 精灵语.", "需要会以下语言中的 2 种：龙语, 精灵语")]
    [InlineData("Cannot have given up that school of magic.", "不能放弃该学派")]
    [InlineData("Requires 10 ranks in 2 of these skills: 奥秘, 历史.", "需要以下技能中的 2 种达到 10 级：奥秘, 历史")]
    [InlineData("Requires 3 of these feats: 法术强效, 抄写卷轴.", "需要以下专长中的 3 个：法术强效, 抄写卷轴")]
    [InlineData("Requires 7 different spells of the school 预言系, one of them of level 3 or higher.", "需要能施放 7 种不同的预言系法术，其中至少一种为 3 级或更高")]
    [InlineData("Something new.", "Something new.")]
    public void SaysWhyAClassCannotBeTaken(string english, string chinese) =>
        Assert.Equal(chinese, ClassReasonText.Chinese(english));

    [Fact]
    public void IgnoresTheMiddleDotOfTransliteratedNames() =>
        Assert.True(ListSearch.Matches("柯瑞隆拉瑞斯安", "柯瑞隆·拉瑞斯安的斗士"));

    [Fact]
    public void EmptyKeysNeverMatchAWord() => Assert.False(ListSearch.Matches("x", null, ""));
}
