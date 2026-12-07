using OpenWinter.Client.Gameplay;
using Xunit;

public class FeatPickingTests
{
    // 1, 2 are general only; 11, 12 bonus only; 21, 22 both.
    static readonly int[] General = [1, 2, 21, 22], Bonus = [11, 12, 21, 22];

    [Theory]
    // feat, chosen, general slots, bonus slots -> offered
    [InlineData(1, new int[0], 1, 1, true)]
    [InlineData(11, new int[0], 1, 1, true)]
    [InlineData(12, new[] { 11 }, 1, 1, false)]      // the bonus slot is used
    [InlineData(1, new[] { 11 }, 1, 1, true)]
    [InlineData(21, new[] { 11 }, 1, 1, true)]       // takes the general slot
    [InlineData(2, new[] { 1 }, 1, 1, false)]        // the general slot is used
    [InlineData(11, new[] { 1 }, 1, 1, true)]
    [InlineData(21, new[] { 1 }, 1, 1, true)]        // takes the bonus slot
    [InlineData(1, new[] { 21 }, 1, 1, true)]        // the feat taken moves to the other slot
    [InlineData(11, new[] { 21 }, 1, 1, true)]
    [InlineData(22, new[] { 21 }, 1, 1, true)]
    [InlineData(1, new[] { 21, 22 }, 1, 1, false)]   // both slots used
    [InlineData(1, new[] { 11, 21 }, 1, 1, false)]
    [InlineData(11, new int[0], 1, 0, false)]
    [InlineData(12, new[] { 11 }, 1, 2, true)]
    [InlineData(11, new[] { 11 }, 1, 2, false)]      // already chosen
    [InlineData(1, new[] { 99 }, 1, 0, false)]       // one that lost its prerequisites still uses a slot
    [InlineData(1, new int[0], 0, 0, false)]
    public void Fits(int feat, int[] chosen, int general, int bonus, bool expected) =>
        Assert.Equal(expected, FeatPicking.Fits(feat, chosen, General, Bonus, general, bonus));

    // A group of one pick (fork_pick): 31 and 32 only through it, 2 also a general feat.
    [Theory]
    [InlineData(31, new int[0], 0, 0, true)]
    [InlineData(32, new[] { 31 }, 1, 1, false)]      // the group's pick is used
    [InlineData(2, new[] { 31 }, 1, 0, true)]        // takes the general slot
    [InlineData(31, new[] { 2 }, 1, 0, true)]        // the general feat moves out of the group
    [InlineData(11, new[] { 31 }, 0, 1, true)]
    [InlineData(1, new[] { 31 }, 0, 1, false)]
    public void FitsWithAGroup(int feat, int[] chosen, int general, int bonus, bool expected) =>
        Assert.Equal(expected, FeatPicking.Fits(feat, chosen, General, Bonus, general, bonus, [(1, new[] { 2, 31, 32 })]));

    [Theory]
    [InlineData("Power Attack", "1", "combat")]
    [InlineData("Dodge", "3", "defense")]
    [InlineData("Combat Casting", "4", "cast")]
    [InlineData("灵能武器", "1", "psionic")]
    [InlineData("Psionic Fist", "4", "psionic")]
    [InlineData("Bard Song", "5", "class")]
    [InlineData("Alertness", "6", "other")]
    [InlineData("Unlisted", "", "other")]
    public void Tab(string name, string category, string expected) => Assert.Equal(expected, FeatPicking.TabOf(name, category));

    /// <summary>The server's kind (metamagic, divine, incarnum, psionic) wins over the category; an unknown kind is ignored.</summary>
    [Theory]
    [InlineData("法术强效", "4", "meta", "meta")]
    [InlineData("驱散亡灵", "5", "divine", "divine")]
    [InlineData("武器专攻", "1", "weapon", "weapon")]
    [InlineData("狂暴", "5", "class:12", "class")]
    [InlineData("传奇健壮", "3", "epic", "epic")]
    [InlineData("魂能专攻", "6", "incarnum", "incarnum")]
    [InlineData("喷吐升阶", "6", "breath", "breath")]
    [InlineData("Dodge", "3", "", "defense")]
    [InlineData("Dodge", "3", "whatever", "defense")]
    public void TheServersKindDecidesTheTab(string name, string category, string kind, string expected) =>
        Assert.Equal(expected, FeatPicking.TabOf(name, category, kind));

    /// <summary>The kinds the level-up list folds by: each feat's label, name, category, spell and granting class decide.</summary>
    static readonly (string Label, string Name, string Category, int Spell, string Kind)[] KindCases =
    {
        ("Dodge", "闪避", "3", -1, "defense"),
        ("PowerAttack", "猛力攻击", "2", -1, "combat"),
        ("WeaponFocus", "武器专攻（长剑）", "1", -1, "weapon"),
        ("EpicWeaponFocus", "传奇武器专攻（长剑）", "1", -1, "epic"),
        ("ArmorProf", "擅长护甲（重型）", "3", -1, "armor"),
        ("EnergyRes", "元素抵抗，火焰 I", "3", -1, "resist"),
        ("SkillFocus", "技能专攻（唬骗）", "6", -1, "skill"),
        ("SpellFocus", "专攻法术（塑能系法术）", "4", -1, "cast"),
        ("Empower", "法术强效", "4", -1, "meta"),
        ("Rage", "狂暴", "5", -1, "class:3"),
        ("Plague", "疫病术", "5", 317, "spell"),
        ("Tool3", "玩家工具3", "6", -1, "tool"),
        ("FavEnemy", "宿敌：兽人", "6", -1, "enemy"),
        ("CraftWand", "制作魔杖", "6", -1, "craft"),
        ("WildShape", "野性变形", "5", -1, "shape"),
        ("Misc", "杂项", "6", -1, "other"),
        ("Protection_Domain_Power", "防护领域", "6", -1, "divine"),
        ("SoulmeldCore", "魂能核心", "6", -1, "incarnum"),
        ("PsiFist", "灵能拳", "1", -1, "psionic"),
        ("Plain5", "无名职业能力", "5", -1, "class"),
        ("Heighten_Breath", "喷吐升阶", "6", 2972, "breath"),           // metabreath: its own tab, not the metamagic one (user 12-07)
        ("Entangling_Exhalation", "纠缠吐息", "6", 2990, "breath"),
        ("ZH_DragonBreath", "吐息", "2", 19930, "breath"),
        ("Extra_Exhalation_2", "额外吐息 II", "6", -1, "breath"),
        ("Breathless", "无需呼吸", "6", -1, "other"),                    // not a breath weapon feat
    };

    [Fact]
    public void FeatKindsFollowTheLabelNameCategoryAndGrantingClass()
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", ""));
        var src = new OpenWinter.Game.Persistence.MemorySource("kinds");
        void Set(string name, string text) => src.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set("feat", "    LABEL TOOLSCATEGORIES SPELLID\n" + string.Concat(KindCases.Select((c, i) => $"{i}   {c.Label} {c.Category} {c.Spell}\n")));
        Set("classes", "    Label FeatsTable\n0   None ****\n1   None ****\n2   None ****\n3   Barb cls_feat_test\n");
        Set("cls_feat_test", "    FeatLabel FeatIndex List\n0   Rage 9 3\n");
        rm.Add(src);
        var w = new OpenWinter.Game.World(rm);
        var kinds = new HashSet<int>();
        var classOf = OpenWinter.Game.Progression.FeatKinds.ClassOf(w);
        Assert.Equal(3, classOf[9]);
        for (int i = 0; i < KindCases.Length; i++)
            Assert.Equal(KindCases[i].Kind, OpenWinter.Game.Progression.FeatKinds.Of(w, i, KindCases[i].Name, kinds, classOf));
        Assert.Equal("meta", OpenWinter.Game.Progression.FeatKinds.Of(w, 0, "闪避", new HashSet<int> { 0 }, classOf));   // the module's metamagic list
        // every kind it gives is a tab of its own (a class one is the class tab)
        foreach (var c in KindCases.Select(c => c.Kind).Distinct())
            Assert.Contains(FeatPicking.Tabs, t => t.Key == FeatPicking.TabOf("x", "", c));
    }
}