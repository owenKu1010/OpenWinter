using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 牧师的两个「书里应该有、但以前完全没有」的东西：领域法术位、自发转换。
///
/// 领域位不是数据里现成的：原版把它记在存档 MemorizedList 的 SpellDomain 上，而本引擎建的牧师
/// 从来不写这个标记，于是格子数不含领域位、领域法术哪里都准备不进去。这里把口径钉住：
/// 每环普通法术位之后固定多一格领域位，它只吃两个领域在该环给的法术。
///
/// 自发转换（3.5 规则）以前只有 payload、快捷施法栏一行都不读；这里锁住 payload 的
/// <c>spontaneous[].ready</c>（还能烧几格），客户端两个窗口都按这个字段显示。
/// </summary>
public class ClericDomainSpellbookTests
{
    const int Cleric = 2, Wizard = 10;
    const int Bless = 1, CureLight = 2, CauseLight = 3, DivineFavor = 4, CatsGrace = 5, Prayer = 6;
    const int War = 0, Healing = 1;

    /// <summary>合成夹具：牧师选领域、能自发转换；法术表里有领域法术与治疗/造伤。</summary>
    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("cleric domain spellbook");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously PickDomains
0   -1 0 **** **** **** **** **** **** **** **** ****
1   -1 0 **** **** **** **** **** **** **** **** ****
2   0 Cleric 1 0 1 cls_spgn_clr WIS Cleric **** 1 1
10  0 Wizard 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 0
"""));
        foreach (var table in new[] { "cls_spgn_clr", "cls_spgn_wiz" })
            src.Set(ResKey.Of(table, ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3
0   3 2 1 1
1   3 2 1 1
2   3 2 1 1
3   3 2 1 1
4   3 2 1 1
"""));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Name IconResRef Range School VS Innate MetaMagic TargetType Cleric Wiz_Sorc SpontaneouslyCast
0   Unused **** **** P **** **** 0 0x00 1 **** **** 0
1   Bless bless bless P **** V 1 0x01 1 1 **** 1
2   Cure_Light_Wounds cure cure P **** V 1 0x01 2 1 **** 1
3   Cause_Light_Wounds cause cause T **** V 1 0x01 2 1 **** 0
4   Divine_Favor dfav dfav P **** V 1 0x01 1 1 **** 1
5   Cat_s_Grace cat cat P **** V 2 0x01 2 **** **** 1
6   Prayer pray pray P **** V 3 0x01 1 3 **** 1
7   Magic_Missile mm mm P **** V 1 0x01 2 **** 1 0
"""));
        // 领域：War 每环一个，Healing 1 环治疗；Level_N 存的是 spells.2da 的行号
        src.Set(ResKey.Of("domains", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Icon Level_1 Level_2 Level_3
0   0 war 5 6 -1
1   1 heal 2 -1 -1
"""));
        rm.Add(src);
        return new World(rm);
    }

    static Creature Caster(World w, int cls = Cleric, int level = 3, int domain1 = War, int domain2 = Healing)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityWis] = 20;
        c.Abilities[NwRules.AbilityInt] = 20;
        c.Classes.Add(new CreatureClass { Class = cls, Level = level, Domain1 = domain1, Domain2 = domain2 });
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    static JsonElement Book(World w, Creature c) => JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, c));

    static JsonElement ClassOf(JsonElement book, int cls) =>
        book.GetProperty("classes").EnumerateArray().Single(x => x.GetProperty("class").GetInt32() == cls);

    static JsonElement LevelOf(JsonElement cls, int level) =>
        cls.GetProperty("levels").EnumerateArray().Single(x => x.GetProperty("level").GetInt32() == level);

    static List<int> Ints(JsonElement e, string name) =>
        e.GetProperty(name).EnumerateArray().Select(x => x.GetInt32()).ToList();

    // ------------------------------------------------------------------ 领域法术位存在

    [Fact]
    public void EveryLevelWithSlotsGetsOneDomainSlotAfterTheNormalOnes()
    {
        var w = Make();
        var c = Caster(w);
        // 1 环：cls_spgn_clr 给 2 格 + WIS 20 的 2 格加成 = 4 格普通位
        Assert.Equal(4, CreatureRules.SpellSlots(w, c, Cleric, 1));
        Assert.Equal(5, CreatureRules.MemorizedSlotCount(w, c, Cleric, 1));
        Assert.Equal(4, CreatureRules.DomainSlotOf(w, c, 0, 1));
        Assert.Contains((0, 1, 4), c.DomainSlots);
        // 2 环：1 格 + 1 格加成 = 2 格普通位，领域位在第 3 格
        Assert.Equal(3, CreatureRules.MemorizedSlotCount(w, c, Cleric, 2));
        Assert.Equal(2, CreatureRules.DomainSlotOf(w, c, 0, 2));
        // 戏法没有领域位（领域法术从 1 环起）
        Assert.Equal(-1, CreatureRules.DomainSlotOf(w, c, 0, 0));
    }

    [Fact]
    public void DomainSlotGoesAwayWhenTheLevelHasNoDomainSpellOrNoSlots()
    {
        var w = Make();
        // War 没有 3 环领域法术、Healing 也没有：这一环不该凭空多一格
        var c = Caster(w, level: 1);
        Assert.Equal(-1, CreatureRules.DomainSlotOf(w, c, 0, 3));
        // 没有选领域的牧师没有领域位
        var plain = Caster(w, level: 3, domain1: -1, domain2: -1);
        Assert.Equal(-1, CreatureRules.DomainSlotOf(w, plain, 0, 1));
        Assert.Empty(plain.DomainSlots);
    }

    [Fact]
    public void ClassThatDoesNotPickDomainsGetsNoDomainSlot()
    {
        var w = Make();
        // 法师即使存档里带着领域字段也不该拿到领域位（PickDomains = 0）
        var c = Caster(w, cls: Wizard, level: 3);
        Assert.Equal(-1, CreatureRules.DomainSlotOf(w, c, 0, 1));
        Assert.Empty(c.DomainSlots);
        Assert.Equal(CreatureRules.SpellSlots(w, c, Wizard, 1), CreatureRules.MemorizedSlotCount(w, c, Wizard, 1));
    }

    // ------------------------------------------------------------------ payload 口径

    [Fact]
    public void PayloadExposesDomainsDomainSlotAndItsCandidates()
    {
        var w = Make();
        var c = Caster(w);
        var cls = ClassOf(Book(w, c), Cleric);
        var domains = cls.GetProperty("domains").EnumerateArray().ToList();
        Assert.Equal(new[] { War, Healing }, domains.Select(d => d.GetProperty("id").GetInt32()));
        // 下标 = 环：0 环永远 -1
        Assert.Equal(new[] { -1, CatsGrace, Prayer, -1, -1, -1, -1, -1, -1, -1 }, Ints(domains[0], "spells"));
        Assert.Equal(new[] { -1, CureLight, -1, -1, -1, -1, -1, -1, -1, -1 }, Ints(domains[1], "spells"));

        var level1 = LevelOf(cls, 1);
        Assert.Equal(4, level1.GetProperty("domainSlot").GetInt32());
        Assert.Equal(new[] { CureLight, CatsGrace }, Ints(level1, "domainSpells").OrderBy(x => x));
        // 领域法术不再混进「普通位候选」，但仍然在 available 里（兼容旧客户端）
        Assert.DoesNotContain(CatsGrace, Ints(level1, "classSpells"));
        Assert.Contains(CatsGrace, Ints(level1, "available"));
        // 领域位出现在 slots 里、带 domain 标记
        var slot = level1.GetProperty("slots").EnumerateArray().Single(s => s.GetProperty("index").GetInt32() == 4);
        Assert.True(slot.GetProperty("domain").GetBoolean());
    }

    // ------------------------------------------------------------------ 准备口径

    [Fact]
    public void DomainSpellIsPreparedIntoTheDomainSlotOnly()
    {
        var w = Make();
        var c = Caster(w);
        // 普通位：领域法术进不去
        Assert.Equal("You can't prepare that spell in this slot.", SpellbookRequests.Memorize(w, c, Cleric, 1, 0, CatsGrace, 0));
        // 领域位：进得去
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));
        Assert.Equal((CatsGrace, 0, false), c.Classes[0].Memorized[1][slot]);
        // 职业表的法术不能占领域位
        Assert.NotNull(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, DivineFavor, 0));
        // 另一个领域的法术也可以
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CureLight, 0));
        // 别环的领域法术不能塞进这一环的领域位
        Assert.NotNull(SpellbookRequests.Memorize(w, c, Cleric, 2, CreatureRules.DomainSlotOf(w, c, 0, 2), CatsGrace, 0));
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 2, CreatureRules.DomainSlotOf(w, c, 0, 2), Prayer, 0));
    }

    [Fact]
    public void PreparedDomainSpellIsCountedAndCastFromItsDomainLevel()
    {
        var w = Make();
        var c = Caster(w);
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));
        CreatureRules.RestoreSpells(w, c);

        // 书里这一段：这一环的领域法术有一个「领域」计数，可以点
        var entry = LevelOf(ClassOf(Book(w, c), Cleric), 1).GetProperty("spells").EnumerateArray()
            .Single(s => s.GetProperty("spell").GetInt32() == CatsGrace);
        Assert.Equal(1, entry.GetProperty("domain").GetInt32());
        Assert.Equal(1, entry.GetProperty("ready").GetInt32());

        // 快捷施法栏不带 domain 参数，服务端自己认领域位
        Assert.Equal(1, SpellSlots.InferDomainLevel(w, c, CatsGrace, 0, Cleric, anyMetaInClass: true));
        var found = SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true);
        Assert.NotNull(found);
        Assert.Equal(1, found.SlotLevel);
        SpellSlots.Spend(w, c, found);
        Assert.False(c.Classes[0].Memorized[1][slot].Ready);
        Assert.Equal(0, SpellSlots.InferDomainLevel(w, c, CatsGrace, 0, Cleric, anyMetaInClass: true));
    }

    // ------------------------------------------------------------------ 自发转换

    [Fact]
    public void SpontaneousCandidatesCarryTheRemainingConversions()
    {
        var w = Make();
        w.PnpSpontaneousCasting = true;
        var c = Caster(w);
        // 两格普通 1 环法术；领域位空着
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, 0, Bless, 0));
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, 1, Bless, 0));
        CreatureRules.RestoreSpells(w, c);

        var spontaneous = ClassOf(Book(w, c), Cleric).GetProperty("spontaneous").EnumerateArray().ToList();
        var cure = spontaneous.Single(s => s.GetProperty("spell").GetInt32() == CureLight);
        Assert.Equal(1, cure.GetProperty("level").GetInt32());
        // 两格 1 环都能烧
        Assert.Equal(2, cure.GetProperty("ready").GetInt32());
        // 善良牧师不能转造伤
        Assert.DoesNotContain(spontaneous, s => s.GetProperty("spell").GetInt32() == CauseLight);

        var slot = SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true);
        Assert.NotNull(slot);
        SpellSlots.Spend(w, c, slot);
        Assert.Equal(1, ClassOf(Book(w, c), Cleric).GetProperty("spontaneous").EnumerateArray()
            .Single(s => s.GetProperty("spell").GetInt32() == CureLight).GetProperty("ready").GetInt32());

        // 规则关掉：连这一排都不该出现（原版是「同环才能换」，界面上不当作自发转换）
        w.PnpSpontaneousCasting = false;
        Assert.Empty(ClassOf(Book(w, c), Cleric).GetProperty("spontaneous").EnumerateArray());
    }

    // ------------------------------------------------------------------ 5 版风格准备 + 自发转换

    [Fact]
    public void FiveEStylePrepConvertsFromTheSlotPoolNotFromAPreparedKind()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        w.PnpSpontaneousCasting = true;
        var c = Caster(w);
        // 5 版准备：准备的是「种类」，同一种只占一条
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, 0, Bless, 0));
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, 1, DivineFavor, 0));
        CreatureRules.RestoreSpells(w, c);
        int before = CreatureRules.SlotsLeft(w, c, 0, 1);
        Assert.True(before > 0);

        var slot = SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true);
        Assert.NotNull(slot);
        Assert.True(slot.FiveE);            // 走的是 5 版的按环池子
        Assert.Equal(-1, slot.SlotIndex);    // 不是某一格已准备条目
        Assert.Equal(1, slot.SlotLevel);
        SpellSlots.Spend(w, c, slot);

        // 扣的是池子里的一格
        Assert.Equal(before - 1, CreatureRules.SlotsLeft(w, c, 0, 1));
        // 准备好的种类一个都没有被烧掉（以前会把其中一条 Ready 置 false，等于白准备一天）
        Assert.All(c.Classes[0].Memorized[1].Where(m => m.Spell >= 0), m => Assert.True(m.Ready));

        // 书里这一环的剩余次数和每种法术的可用次数都跟着池子走
        var level1 = LevelOf(ClassOf(Book(w, c), Cleric), 1);
        Assert.Equal(before - 1, level1.GetProperty("left").GetInt32());
        Assert.Equal(before - 1, level1.GetProperty("spells").EnumerateArray()
            .First(s => s.GetProperty("spell").GetInt32() == Bless).GetProperty("ready").GetInt32());
        // 总数是这一环的法术位池，不含领域位那一格
        Assert.Equal(CreatureRules.SpellSlots(w, c, Cleric, 1), level1.GetProperty("spells").EnumerateArray()
            .First(s => s.GetProperty("spell").GetInt32() == Bless).GetProperty("total").GetInt32());
    }

    [Fact]
    public void FiveEStylePrepConversionFallsBackToHigherSlots()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        w.PnpSpontaneousCasting = true;
        var c = Caster(w);
        CreatureRules.RestoreSpells(w, c);
        c.SpellSlotsLeft[(0, 1)] = 0;      // 1 环的池子用光
        var slot = SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true);
        Assert.NotNull(slot);
        Assert.Equal(2, slot.SlotLevel);   // 3.5：拿 2 环的格子换 1 环的治疗
        Assert.True(CreatureRules.SlotsLeft(w, c, 0, 2) > 0);
    }

    [Fact]
    public void FiveEStylePrepKeepsTheNativeSameLevelRuleWhenThePnpRuleIsOff()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        var c = Caster(w);
        CreatureRules.RestoreSpells(w, c);
        c.SpellSlotsLeft[(0, 1)] = 0;
        // 原版口径只烧同环：1 环池子空了就不能拿 2 环换
        Assert.Null(SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true));
        c.SpellSlotsLeft[(0, 1)] = 2;
        var slot = SpellSlots.Find(w, c, CureLight, 0, Cleric, 0, spontaneous: true);
        Assert.NotNull(slot);
        Assert.True(slot.FiveE);
        Assert.Equal(1, slot.SlotLevel);
    }

    [Fact]
    public void FiveEStylePrepReportsTheSlotPoolAsTheConversionsLeft()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        w.PnpSpontaneousCasting = true;
        var c = Caster(w);
        CreatureRules.RestoreSpells(w, c);
        int Pool()
        {
            int sum = 0;
            for (int lv = 1; lv <= 9; lv++) sum += CreatureRules.SlotsLeft(w, c, 0, lv);
            return sum;
        }
        int CureReady() => ClassOf(Book(w, c), Cleric).GetProperty("spontaneous").EnumerateArray()
            .Single(s => s.GetProperty("spell").GetInt32() == CureLight).GetProperty("ready").GetInt32();
        Assert.Equal(Pool(), CureReady());
        c.SpellSlotsLeft[(0, 1)] = 0;
        Assert.Equal(Pool(), CureReady());
        // 池子空了就一次都换不了（界面把「Convert」那一排置灰）
        for (int lv = 1; lv <= 9; lv++) c.SpellSlotsLeft[(0, lv)] = 0;
        Assert.Equal(0, CureReady());
    }

    [Fact]
    public void FiveEStylePrepCastsDomainSpellsFromThePool()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        var c = Caster(w);
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));
        CreatureRules.RestoreSpells(w, c);
        int before = CreatureRules.SlotsLeft(w, c, 0, 1);

        var found = SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true);
        Assert.NotNull(found);
        Assert.True(found.FiveE);        // 次数走池子
        Assert.True(found.Domain);       // 但仍然是从领域位来的
        Assert.Equal(-1, found.SlotIndex);
        SpellSlots.Spend(w, c, found);

        Assert.Equal(before - 1, CreatureRules.SlotsLeft(w, c, 0, 1));
        // 领域位里的「种类」还在：不是「这一格放一次就没了」
        Assert.Equal(CatsGrace, c.Classes[0].Memorized[1][slot].Spell);
        Assert.True(c.Classes[0].Memorized[1][slot].Ready);
        // 池子还有次数，就还能再放
        Assert.NotNull(SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true));
        // 书里这一环的领域法术也按池子显示次数
        var entry = LevelOf(ClassOf(Book(w, c), Cleric), 1).GetProperty("spells").EnumerateArray()
            .Single(s => s.GetProperty("spell").GetInt32() == CatsGrace);
        Assert.Equal(before - 1, entry.GetProperty("ready").GetInt32());
        Assert.Equal(1, entry.GetProperty("domain").GetInt32());
    }

    [Fact]
    public void FiveEStylePrepDomainCastNeedsTheDomainSlotAndSpareSlots()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        var c = Caster(w);
        CreatureRules.RestoreSpells(w, c);
        // 领域位空着：领域法术不能凭空放
        Assert.Null(SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true));
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));
        // 还没休息（种类已备、未 ready）：5 版里同样不能放
        Assert.Null(SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true));
        // 池子空了就放不出（哪怕领域位里还备着）
        c.SpellSlotsLeft[(0, 1)] = 0;
        Assert.Null(SpellSlots.Find(w, c, CatsGrace, 0, Cleric, 1, spontaneous: false, anyMetaInClass: true));
    }

    [Fact]
    public void FiveEStylePrepReportsDomainUsesFromThePoolNotFromTheSlot()
    {
        var w = Make();
        w.FiveESpellPrep = true;
        var c = Caster(w);
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal(CreatureRules.SlotsLeft(w, c, 0, 1),
            CreatureRules.SpellUsesLeft(w, c, Cleric, CatsGrace, 0, domainLevel: 1));
        c.SpellSlotsLeft[(0, 1)] = 0;
        Assert.Equal(0, CreatureRules.SpellUsesLeft(w, c, Cleric, CatsGrace, 0, domainLevel: 1));
    }

    // ------------------------------------------------------------------ 存档传递

    [Fact]
    public void SavingKeepsTheDomainMarkerOnTheDomainSlot()
    {
        var w = Make();
        var c = Caster(w);
        int slot = CreatureRules.DomainSlotOf(w, c, 0, 1);
        Assert.Null(SpellbookRequests.Memorize(w, c, Cleric, 1, slot, CatsGrace, 0));

        var gff = ObjectSerializer.CreatureGff(w, c, uint.MaxValue, asCharacter: true);
        var mem = gff.GetList("ClassList")[0].GetList("MemorizedList1");
        Assert.True(mem.Count > slot);
        Assert.Equal(CatsGrace, (int)mem[slot].GetInt("Spell"));
        Assert.NotEqual(0, mem[slot].GetInt("SpellDomain"));   // 不写回去的话读档后领域位就没了
        for (int i = 0; i < mem.Count; i++)
            if (i != slot) Assert.Equal(0, mem[i].GetInt("SpellDomain"));

        // 读回来：DomainSlots 仍然是那一格
        var again = new Creature { Template = gff };
        again.LoadStats(gff, w.Resources.TwoDA("classes"));
        CreatureRules.EnsureInit(w, again);
        Assert.Contains((0, 1, slot), again.DomainSlots);
    }
}
