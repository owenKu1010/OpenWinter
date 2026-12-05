using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Requests 85, 123, 128, 194, 198 and 199: what a class asks for as data, spells by descriptor, a race or a module
/// variable that shuts a class, numbered groups, gender and patron deity, a feat's favoured class, skill synergy, and a
/// plan that goes on from its own copy as the real levels do.
/// </summary>
public class ClassPrerequisiteTests
{
    // The class reasons read their wording from the shipped table, as the client does once it has loaded it.
    static ClassPrerequisiteTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "localization", "cn.tsv"))) dir = dir.Parent;
        var table = OpenWinter.Content.UiStrings.Parse(File.ReadLines(Path.Combine(dir!.FullName, "localization", "cn.tsv")));
        ClassReasonText.Lookup = key => table.TryGetValue(key, out var t) ? t : key;
    }

    /// <summary>An interface with no table for it (English) shows the server's reasons as they came.</summary>
    [Fact]
    public void WithoutATranslationTheReasonsStayAsTheyCame()
    {
        var chinese = ClassReasonText.Lookup;
        try
        {
            ClassReasonText.Lookup = key => key;
            Assert.Equal("Requires STR 13.", ClassReasonText.Chinese("Requires STR 13."));
            Assert.Equal("requires base attack bonus +4.", ClassReasonText.FeatChinese("requires base attack bonus +4."));
        }
        finally { ClassReasonText.Lookup = chinese; }
        Assert.Equal("需要基本攻击加值 +4", ClassReasonText.FeatChinese("requires base attack bonus +4."));
    }

    const int Fighter = 4, Cleric = 2, Sorcerer = 9, Rogue = 8, Shadowdancer = 27, Human = 6, Elf = 1;
    const int BurningHands = 10, FlameLash = 60, Fireball = 58, FlameStrike = 61, FireStorm = 57, ConeOfCold = 25;
    const int Fire = 0x400, Cold = 0x8;
    const int Dodge = 10, Mobility = 26, PowerAttack = 28, Cleave = 6, Toughness = 40;

    static World Make(string prerequisites, Action<Action<string, string>>? more = null)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("class prerequisites");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("cls_pres_shadow", "   LABEL ReqType ReqParam1 ReqParam2 ReqParam3\n" + prerequisites);
        var descriptors = new StringBuilder("   Descriptor\n");
        for (int spell = 0; spell <= 100; spell++)
            descriptors.Append(spell).Append(' ').Append(spell switch
            {
                BurningHands or FlameLash or Fireball or FlameStrike or FireStorm => "0x400",
                ConeOfCold => "0x8",
                _ => "****",
            }).Append('\n');
        Table("prc_spells", descriptors.ToString());
        more?.Invoke(Table);
        rm.AddFirst(src);
        return new World(rm);
    }

    static Creature Character(World w, int race, params (int Class, int Level)[] classes)
    {
        var c = new Creature { Race = (ushort)race, LawfulChaotic = 50, GoodEvil = 50 };
        Array.Fill(c.Abilities, 18);
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        c.Skills = new int[w.Resources.TwoDA("skills").RowCount];
        return c;
    }

    static List<string> Refused(World w, Creature c) => ProgressionRules.PrerequisiteErrors(w, c, Shadowdancer).Select(e => e.Message).ToList();

    [DataFact]
    public void TheOldRowsRefuseInTheSameWordsAndComeMeasured()
    {
        var w = Make($"""
            0 a FEAT {Dodge} **** ****
            1 b SKILL 5 8 ****
            2 c FEATOR {PowerAttack} **** ****
            3 d FEATOR {Cleave} **** ****
            4 e RACE {Elf} **** ****
            5 f CLASSNOT {Rogue} **** ****
            6 g VAR X1_AllowShadow 0 ****
            7 h BAB 6 **** ****
            8 i ALIGN 1 0 ****
            """);
        var c = Character(w, Human, (Fighter, 3), (Rogue, 1));
        c.Skills[5] = 2;
        c.Locals.Ints["X1_AllowShadow"] = 1;
        string dodge = ProgressionRules.FeatName(w, Dodge), hide = ProgressionRules.SkillName(w, 5);
        Assert.Equal(
        [
            $"Requires the feat {dodge}.",
            $"Requires 8 ranks in {hide}.",
            $"Cannot be taken by a {ProgressionRules.ClassName(w, Rogue)}.",
            "This class is not allowed here (X1_AllowShadow).",
            "Requires a base attack bonus of +6.",
            $"Requires one of the feats: {ProgressionRules.FeatName(w, PowerAttack)}, {ProgressionRules.FeatName(w, Cleave)}.",
            $"Requires the race: {ProgressionRules.RaceName(w, Elf)}.",
        ], Refused(w, c));

        var rows = ProgressionRules.Prerequisites(w, c, Shadowdancer, player: false);
        var skill = rows.Single(p => p.Type == "SKILL");
        Assert.Equal((1, 8, 2, false, PrerequisiteCheck.Engine, hide), (skill.Row, skill.Need, skill.Have, skill.Met, skill.Check, skill.Name));
        var attack = rows.Single(p => p.Type == "BAB");
        Assert.Equal((6, 3, false), (attack.Need, attack.Have, attack.Met));
        var variable = rows.Single(p => p.Type == "VAR");
        Assert.Equal((PrerequisiteCheck.Script, "character", 0, 1, true), (variable.Check, variable.Source, variable.Need, variable.Have, variable.Blocks));
        var feats = rows.Where(p => p.Group == "FEATOR").ToList();
        Assert.Equal(2, feats.Count);
        Assert.All(feats, p => Assert.Equal((1, 0, false), (p.GroupNeed, p.GroupHave, p.GroupMet)));
        var align = rows.Single(p => p.Type == "ALIGN");
        Assert.True(align.Check == PrerequisiteCheck.None && !align.Blocks);
        // The class's own rules come first, each measured.
        Assert.Equal(["PLAYERCLASS", "LEVELCAP", "FIRSTLEVEL", "CLASSCOUNT", "CLASSMAX", "MONSTERCLASS", "ALIGNMENT", "OATH"], rows.TakeWhile(p => p.Row < 0).Select(p => p.Type));
        Assert.All(rows.Where(p => p.Row < 0), p => Assert.Equal("class", p.Source));
        Assert.Equal(2, rows.Single(p => p.Type == "CLASSCOUNT").Have);
        Assert.Equal(4, rows.Single(p => p.Type == "LEVELCAP").Have);

        // Variables left out: the row is still listed, and no longer blocks.
        var lenient = ProgressionRules.Prerequisites(w, c, Shadowdancer, player: false, checkVariables: false).Single(p => p.Type == "VAR");
        Assert.True(lenient is { Met: false, Waived: true, Blocks: false });
        Assert.DoesNotContain(ProgressionRules.PrerequisiteErrors(w, c, Shadowdancer, checkVariables: false), e => e.Message.Contains("X1_AllowShadow"));

        // Everything met: nothing blocks, and ClassErrors is the same list as before.
        c.Feats.AddRange([Dodge, Cleave]);
        c.Skills[5] = 8;
        c.Race = Elf;
        c.Locals.Ints.Remove("X1_AllowShadow");
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 6 });
        Assert.Empty(Refused(w, c));
        Assert.Empty(ProgressionRules.ClassErrors(w, c, Shadowdancer, player: false));
        Assert.DoesNotContain(ProgressionRules.Prerequisites(w, c, Shadowdancer, player: false), p => p.Blocks);

        // A first-level character is told once that the class is a prestige class, not row by row.
        var fresh = Character(w, Human);
        Assert.Equal([$"{ProgressionRules.ClassName(w, Shadowdancer)} is a prestige class and cannot be taken at first level."],
            ProgressionRules.ClassErrors(w, fresh, Shadowdancer, player: false).Select(e => e.Message));
        Assert.Equal(["That class does not exist."], ProgressionRules.ClassErrors(w, fresh, 9999, player: false).Select(e => e.Message));
    }

    [DataFact]
    public void SpellsOfADescriptorAreCountedAndOneMustBeHighEnough()
    {
        var w = Make($"0 a SPELLDESC 0x400 3 3\n");
        // A sorcerer holds what it knows.
        var sorcerer = Character(w, Human, (Sorcerer, 6));
        var known = sorcerer.Classes[0].KnownSpells;
        known[1].Add(BurningHands);
        known[2].Add(FlameLash);
        known[3].Add(ConeOfCold); // not on the list at this level in the real rules; only its descriptor matters here
        Assert.Equal((2, 2), ProgressionRules.SpellsOfDescriptor(w, sorcerer, Fire));
        Assert.Equal((1, 3), ProgressionRules.SpellsOfDescriptor(w, sorcerer, Cold));
        Assert.Equal(["Requires 3 spells of the descriptor Fire, one of them of level 3 or higher."], Refused(w, sorcerer));
        var row = ProgressionRules.Prerequisites(w, sorcerer, Shadowdancer, player: false).Single(p => p.Type == "SPELLDESC");
        Assert.Equal((3, 2, false, "Fire"), (row.Need, row.Have, row.Met, row.Name));

        // Three, but none of third level: still short.
        known[1].Add(Fireball);
        Assert.Equal((3, 2), ProgressionRules.SpellsOfDescriptor(w, sorcerer, Fire));
        Assert.Single(Refused(w, sorcerer));
        known[1].Remove(Fireball);
        known[3].Add(Fireball);
        Assert.Empty(Refused(w, sorcerer));

        // A cleric holds its whole list at the levels it has slots for.
        var cleric = Character(w, Human, (Cleric, 9));
        Assert.Equal((1, 5), ProgressionRules.SpellsOfDescriptor(w, cleric, Fire));      // flame strike
        cleric.Classes[0].Level = 15;
        Assert.Equal((2, 8), ProgressionRules.SpellsOfDescriptor(w, cleric, Fire));      // and fire storm
        Assert.True(ProgressionRules.SpellsHeld(w, cleric).Count > 50);
        Assert.Empty(ProgressionRules.SpellsHeld(w, Character(w, Human, (Fighter, 9))));

        Assert.Contains(ProgressionRules.Requirements(w, Shadowdancer), r => r is { Kind: "spelldesc", Value: 3 });
    }

    [DataFact]
    public void ARaceOrAModuleVariableShutsAClass()
    {
        var w = Make($"0 a NOTRACE {Elf} **** ****\n1 b MODVAR ZH_OPEN 1 ****\n");
        var elf = Character(w, Elf, (Fighter, 5));
        Assert.Equal([$"Cannot be taken by the race {ProgressionRules.RaceName(w, Elf)}.", "This class is not allowed in this module (ZH_OPEN)."], Refused(w, elf));
        w.Module.Locals.Ints["ZH_OPEN"] = 1;
        Assert.Single(Refused(w, elf));
        Assert.Empty(Refused(w, Character(w, Human, (Fighter, 5))));
        var rows = ProgressionRules.Prerequisites(w, elf, Shadowdancer, player: false);
        Assert.True(rows.Single(p => p.Type == "MODVAR") is { Source: "module", Check: PrerequisiteCheck.Script, Met: true, Have: 1 });
        Assert.True(rows.Single(p => p.Type == "NOTRACE") is { Need: 0, Have: 1, Met: false });
        // The character's own variable of that name is not the module's.
        w.Module.Locals.Ints.Remove("ZH_OPEN");
        elf.Locals.Ints["ZH_OPEN"] = 1;
        Assert.Equal(2, Refused(w, elf).Count);
        Assert.Single(ProgressionRules.PrerequisiteErrors(w, elf, Shadowdancer, checkVariables: false));
        var reqs = ProgressionRules.Requirements(w, Shadowdancer);
        Assert.Contains(reqs, r => r is { Kind: "notrace", Key: "1" });
        Assert.Contains(reqs, r => r is { Kind: "modvar", Key: "ZH_OPEN", Value: 1 });
    }

    [DataFact]
    public void NumberedGroupsAskForSomeOfTheirRowsEachByItself()
    {
        // Two of five domains, and separately one of two feats; a third group mixes a class, a race and a skill.
        var w = Make($"""
            0 a DOMAINGRP 0 1 ****
            1 b DOMAINGRP 5 1 ****
            2 c DOMAINGRP 9 1 ****
            3 d DOMAINGRP 16 1 ****
            4 e DOMAINGRP 18 1 ****
            5 f GRPNEED 1 2 ****
            6 g FEATGRP {Dodge} 2 ****
            7 h FEATGRP {Toughness} 2 ****
            8 i CLASSGRP {Rogue} 3 ****
            9 j RACEGRP {Elf} 3 ****
            10 k SKILLGRP 5 3 4
            11 l FEATOR {PowerAttack} **** ****
            12 m DOMAIN 18 **** ****
            """);
        var c = Character(w, Human, (Cleric, 5));
        (c.Classes[0].Domain1, c.Classes[0].Domain2) = (0, 3);
        var refused = Refused(w, c);
        Assert.Equal(5, refused.Count);
        Assert.StartsWith("Requires the domain ", refused[0]);
        Assert.StartsWith("Requires 2 of: ", refused[1]);
        Assert.EndsWith("(domain).", refused[1]);
        Assert.Equal($"Requires one of: {ProgressionRules.FeatName(w, Dodge)}, {ProgressionRules.FeatName(w, Toughness)}.", refused[2]);
        Assert.Equal($"Requires one of: {ProgressionRules.ClassName(w, Rogue)} (class), {ProgressionRules.RaceName(w, Elf)} (race), {ProgressionRules.SkillName(w, 5)} 4.", refused[3]);
        Assert.StartsWith("Requires one of the feats: ", refused[4]);

        var rows = ProgressionRules.Prerequisites(w, c, Shadowdancer, player: false);
        var domains = rows.Where(p => p.Type == "DOMAINGRP").ToList();
        Assert.All(domains, p => Assert.Equal(("G1", 2, 1, false), (p.Group, p.GroupNeed, p.GroupHave, p.GroupMet)));
        Assert.Equal([true, false, false, false, false], domains.Select(p => p.Met));
        Assert.False(rows.Single(p => p.Type == "GRPNEED").Blocks);

        // One group met leaves the others asked.
        c.Classes[0].Domain2 = 18;
        Assert.DoesNotContain(Refused(w, c), m => m.StartsWith("Requires 2 of: ") || m.StartsWith("Requires the domain "));
        Assert.Equal(3, Refused(w, c).Count);
        c.Feats.Add(Toughness);
        c.Skills[5] = 4;
        c.Feats.Add(PowerAttack);
        Assert.Empty(Refused(w, c));

        var reqs = ProgressionRules.Requirements(w, Shadowdancer);
        Assert.Equal(3, reqs.Count(r => r.Kind == "group"));
        Assert.Contains(reqs, r => r is { Kind: "group", Value: 2 } && r.Text.StartsWith("Requires 2 of: "));
        Assert.Contains(reqs, r => r.Kind == "domain");
    }

    [DataFact]
    public void GroupsAlsoTakeAttackBonusSavesAndSpellLevels()
    {
        // one of: a feat, a base attack bonus of 20, a fortitude save of 30
        var w = Make($"""
            0 a FEATGRP {Dodge} 1 ****
            1 b BABGRP 20 1 ****
            2 c SAVEGRP 1 1 30
            """);
        var c = Character(w, Human, (Fighter, 5));
        var refused = Refused(w, c);
        Assert.Single(refused);
        Assert.Contains("base attack bonus +20", refused[0]);
        Assert.Contains("save +30", refused[0]);
        c.Feats.Add(Dodge);
        Assert.Empty(Refused(w, c));
        Assert.Single(ProgressionRules.Requirements(w, Shadowdancer), r => r.Kind == "group");
    }

    [DataFact]
    public void GenderAndPatronDeityAreAsked()
    {
        var w = Make("0 a GENDER 1 **** ****\n1 b DEITY Hleid|Lady_of_Frost|赫尔德 **** ****\n2 c DEITY \"Auril\" **** ****\n");
        var c = Character(w, Human, (Fighter, 5));
        Assert.Equal(["Requires the gender: Female.", "Requires the patron deity: Hleid or Lady of Frost or 赫尔德 or Auril."], Refused(w, c));
        c.Gender = 1;
        foreach (string deity in new[] { "hleid", " LADY OF FROST ", "赫尔德", "Auril" })
        {
            c.Deity = deity;
            Assert.Empty(Refused(w, c));
        }
        c.Deity = "Lady_of_Frost";
        Assert.Single(Refused(w, c));
        c.Deity = "";
        var rows = ProgressionRules.Prerequisites(w, c, Shadowdancer, player: false);
        Assert.All(rows.Where(p => p.Type == "DEITY"), p => Assert.Equal(("DEITY", 1, 0), (p.Group, p.GroupNeed, p.GroupHave)));
        Assert.True(rows.Single(p => p.Type == "GENDER") is { Met: true, GroupMet: true, Name: "Female" });
        var reqs = ProgressionRules.Requirements(w, Shadowdancer);
        Assert.Contains(reqs, r => r is { Kind: "GENDER", Text: "Requires the gender: Female." });
        Assert.Contains(reqs, r => r.Kind == "DEITY" && r.Text.StartsWith("Requires the patron deity: Hleid or "));

        // The copy a plan works on keeps both.
        c.Gender = 1;
        c.Deity = "Hleid";
        var after = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter }, player: false).After;
        Assert.Equal((1, "Hleid"), ((int)after.Gender, after.Deity));
    }

    [Theory]
    [InlineData("Requires 3 spells of the descriptor Fire, one of them of level 3 or higher.", "需要会 3 个火焰描述符的法术，其中一个至少 3 级")]
    [InlineData("Requires 2 spells of the descriptor Cold or Water.", "需要会 2 个寒冷 或 水描述符的法术")]
    [InlineData("Cannot be taken by the race 精灵.", "种族精灵不能选择")]
    [InlineData("This class is not allowed in this module (ZH_OPEN).", "本模组不开放此职业（ZH_OPEN）")]
    [InlineData("Requires the domain 战争.", "需要领域：战争")]
    [InlineData("Requires the gender: Female.", "需要性别：女性")]
    [InlineData("Requires the patron deity: Hleid or 赫尔德.", "需要守护神：Hleid 或 赫尔德")]
    [InlineData("Requires one of: 闪避, 盗贼 (class), 精灵 (race), 躲藏 4.", "需要以下任一项：闪避, 盗贼（职业）, 精灵（种族）, 躲藏 4")]
    [InlineData("Requires 2 of: 善良 (domain), 战争 (domain).", "需要以下其中 2 项：善良（领域）, 战争（领域）")]
    [InlineData("Cannot be taken by a 盗贼.", "盗贼不能选择")]
    // 接口 265: the rest of the server's prerequisite reasons.
    [InlineData("Requires the ability to manifest level 2 powers.", "需要能展现 2 级异能")]
    [InlineData("Requires the ability to cast level 2 arcane spells.", "需要能施放 2 级奥术")]
    [InlineData("战士 levels past 20 need an epic character (level 21 or higher).", "战士超过 20 级的部分要史诗角色（21 级以上）。")]
    [InlineData("You have broken your oath and need an atonement before taking 剑圣 levels.", "你破了誓言，要先赎罪才能再升剑圣。")]
    [InlineData("Requires a power point reserve of at least 1.", "需要至少 1 点灵能点")]
    [InlineData("Requires having once lost a level or ability points to an undead's draining.", "需要曾被不死生物吸走等级或属性值")]
    [InlineData("Requires having beaten a worthy opponent in single combat with nothing but daggers, kukris or punching daggers.", "需要曾只用匕首、反曲刀或拳刃单挑击败可敬的对手")]
    [InlineData("Requires having slain an illithid, alone or in a party of no more than six.", "需要曾独自或在不超过六人的队伍中杀死一只夺心魔")]
    [InlineData("Requires having explored underground alone and earned half a level's experience within a week, or having gone a year without sunlight.", "需要曾独自在地底探索、一周内赚到半级经验，或一年不见阳光")]
    [InlineData("Requires the alignment: LG or NG.", "需要阵营：守序善良 或 中立善良")]
    [InlineData("Requires damage reduction 5/magic.", "需要伤害减免 5/魔法")]
    [InlineData("Requires damage reduction 10/+3.", "需要伤害减免 10/+3")]
    [InlineData("Requires STR 13.", "需要力量 13")]
    [InlineData("Requires a base Will save of 5.", "需要基础意志豁免 5")]
    [InlineData("Requires sneak attack +2d6.", "需要偷袭 +2d6")]
    [InlineData("That class is for another race.", "这是别的种族的职业。")]
    [InlineData("The levels of your race's class must be finished first.", "要先升完你种族的职业等级。")]
    [InlineData("A race's class is begun at first level.", "种族职业只能从 1 级开始。")]
    [InlineData("Your race begins in its own class.", "你的种族要从自己的种族职业开始。")]
    public void TheNewRefusalsReadInChinese(string english, string chinese) => Assert.Equal(chinese, ClassReasonText.Chinese(english));

    /// <summary>接口 265: a level-up error line is a class reason in Chinese, or else the UI's own translation.</summary>
    [Fact]
    public void ALevelUpErrorLineIsWordedInChinese()
    {
        Assert.Equal("需要能施放 2 级奥术", ClassReasonText.Line("Requires the ability to cast level 2 arcane spells.", s => "x"));
        Assert.Equal("还有技能点", ClassReasonText.Line("Skill points left", s => s == "Skill points left" ? "还有技能点" : s));
    }

    [DataFact]
    public void AFeatMakesAClassAFavouredOneWhileItsDeityIsKept()
    {
        var w = Make("0 a FEAT 0 **** ****\n", table =>
            table("fork_favored", "   Feat Class Deity\n0 30000 2 Hleid|赫尔德\n1 30001 8 ****\n"));
        // An elf's favoured class is wizard: fighter 6, cleric 1 and rogue 3 are all counted, two of them behind.
        var c = Character(w, Elf, (Fighter, 6), (Cleric, 1), (Rogue, 3));
        Assert.Equal(0.6m, CreatureRules.MulticlassXPFactor(w, c));
        c.Feats.Add(30000);
        Assert.Equal(0.6m, CreatureRules.MulticlassXPFactor(w, c));          // not Hleid's
        c.Deity = "hleid";
        Assert.Equal(0.8m, CreatureRules.MulticlassXPFactor(w, c));
        Assert.Equal([Cleric], ForkFavored.Classes(w, c));
        c.Feats.Add(30001);
        Assert.Equal(1m, CreatureRules.MulticlassXPFactor(w, c));
        c.Deity = "Auril";
        Assert.Equal(0.8m, CreatureRules.MulticlassXPFactor(w, c));
        // The classic rules read the table too.
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal([Rogue], ForkFavored.Classes(w, c));
    }

    [DataFact]
    public void RanksInOneSkillAddToAnother()
    {
        const int Lore = 7, Heal = 4, Spellcraft = 16, Bardic = 197;
        var w = Make("0 a FEAT 0 **** ****\n", table => table("fork_synergy", $"""
               Skill FromSkill Ranks Bonus Feat Pnp
            0  {Lore} {Heal} 5 2 {Bardic} 1
            1  {Lore} {Spellcraft} **** **** **** ****
            2  {Heal} {Lore} 3 4 **** 2
            """));
        var c = Character(w, Human, (Fighter, 5));
        w.Register(c);
        c.Skills[Lore] = 3;
        int plain = CreatureRules.SkillRank(w, c, Lore);
        c.Skills[Heal] = 5;
        Assert.Equal(plain, CreatureRules.SkillRank(w, c, Lore));            // without the feat
        c.Feats.Add(Bardic);
        int bard = CreatureRules.SkillRank(w, c, Lore);                       // bardic knowledge itself adds per bard level: none here
        Assert.Equal(plain + 2, bard);
        c.Skills[Heal] = 4;
        Assert.Equal(plain, CreatureRules.SkillRank(w, c, Lore));
        c.Skills[Heal] = 5;
        c.Skills[Spellcraft] = 5;                                             // the defaults: 5 ranks, +2, anyone, both rules
        Assert.Equal(plain + 4, CreatureRules.SkillRank(w, c, Lore));
        int heal = CreatureRules.SkillRank(w, c, Heal);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(plain + 2, CreatureRules.SkillRank(w, c, Lore));        // the tabletop row is gone
        Assert.Equal(heal + 4, CreatureRules.SkillRank(w, c, Heal));         // the classic row counts now
    }

    [DataFact]
    public void RowsOfOneSynergyGroupCountOnce()
    {
        const int Lore = 7, Heal = 4, Spellcraft = 16;
        var w = Make("0 a FEAT 0 **** ****\n", table => table("fork_synergy", $"""
               Skill FromSkill Ranks Bonus Feat Pnp Group
            0  {Lore} {Heal} 5 2 **** **** history
            1  {Lore} {Spellcraft} 5 3 **** **** history
            2  {Lore} {Heal} 5 1 **** **** ****
            """));
        var c = Character(w, Human, (Fighter, 5));
        w.Register(c);
        c.Skills[Lore] = 3;
        int plain = CreatureRules.SkillRank(w, c, Lore);
        c.Skills[Heal] = 5; c.Skills[Spellcraft] = 5;
        Assert.Equal(plain + 3 + 1, CreatureRules.SkillRank(w, c, Lore));     // the group's best (3) once, and the loose row
    }

    [DataFact]
    public void ASynergyWithASituationCountsOnlyWhileTheCheckNamesIt()
    {
        const int Lore = 7, Heal = 4;
        var w = Make("0 a FEAT 0 **** ****\n", table => table("fork_synergy", $"""
               Skill FromSkill Ranks Bonus Feat Pnp Group Situation
            0  {Lore} {Heal} 5 2 **** **** **** scroll
            """));
        var c = Character(w, Human, (Fighter, 5));
        w.Register(c);
        c.Skills[Heal] = 5;
        int plain = CreatureRules.SkillRank(w, c, Lore);
        c.Locals.Strings[ForkFavored.SituationLocal] = "rope;scroll";
        Assert.Equal(plain + 2, CreatureRules.SkillRank(w, c, Lore));
        c.Locals.Strings[ForkFavored.SituationLocal] = "rope";
        Assert.Equal(plain, CreatureRules.SkillRank(w, c, Lore));
    }

    [DataFact]
    public void AChangeOfDeityRunsTheFeatsScriptsAgain()
    {
        var w = Make("0 a FEAT 0 **** ****\n", table => table("fork_passive", " Feat Script Pnp\n0 30000 zh_mark ****\n"));
        var area = new Area { ResRef = "deity", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature { Faction = FactionTable.Commoner, Deity = "Hleid" };
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Feats.Add(30000);
        w.Register(c);
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0, exact: true, enterEvent: false);
        var passive = w.System<ForkPassive>();
        var ran = new List<(int Has, int Why)>();
        passive.Ran = (who, _, _, has, why) => { if (who == c) ran.Add((has, why)); };
        passive.Step(2f);
        passive.Step(2f);
        Assert.Equal([(1, ForkPassive.Entered)], ran);
        c.Deity = "Auril";
        passive.Step(2f);
        passive.Step(2f);
        Assert.Equal([(1, ForkPassive.Entered), (1, ForkPassive.DeityChanged)], ran);
        Assert.Equal(10, ForkPassive.DeityChanged);
    }

    /// <summary>
    /// Request 198: twenty-nine levels planned one after another from the plan's own copy give the same character as
    /// the levels really taken - fighter 10, rogue 10, fighter 10, so the twenty levels before the epic ones are not
    /// the classes in their listed order.
    /// </summary>
    [DataFact]
    public void APlanGoesOnFromItsOwnCopyAsTheRealLevelsDo()
    {
        var w = Make("0 a FEAT 0 **** ****" + "\n");
        var built = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(built.Ok, string.Join("; ", built.Errors));
        var real = w.Creatures.FromTemplate(Gff.Read(Gff.Write(built.Bic!, "BIC ")));
        w.Register(real);
        var copy = real;
        for (int level = 2; level <= 30; level++)
        {
            int cls = level is > 10 and <= 20 ? Rogue : Fighter;
            var choice = PackageBuilder.Complete(w, real, new LevelChoice { Class = cls }, player: false);
            // Take a feat the character already has whenever the rules let it, the case the two sides once differed on.
            var planned = ProgressionRules.Plan(w, copy, choice, player: false);
            var plan = ProgressionRules.Plan(w, real, choice, player: false);
            Assert.Equal(plan.Errors.Select(e => e.Message), planned.Errors.Select(e => e.Message));
            Assert.Equal((plan.SkillPointsCarried, plan.SkillPointsGained, plan.SkillPointsLeft), (planned.SkillPointsCarried, planned.SkillPointsGained, planned.SkillPointsLeft));
            LevelApplier.Apply(w, real, choice, plan, hitDie: 1);
            copy = planned.After;

            string at = $"level {level}";
            Assert.True(real.Abilities.SequenceEqual(copy.Abilities), at);
            Assert.True(real.Skills.SequenceEqual(copy.Skills), at);
            Assert.True(real.Feats.Order().SequenceEqual(copy.Feats.Order()), $"{at}: feats {string.Join(",", real.Feats.Order())} / {string.Join(",", copy.Feats.Order())}");
            Assert.True(real.Classes.Select(k => (k.Class, k.Level)).SequenceEqual(copy.Classes.Select(k => (k.Class, k.Level))), at);
            Assert.True(CreatureRules.BaseAttackBonus(w, real) == CreatureRules.BaseAttackBonus(w, copy), $"{at}: attack {CreatureRules.BaseAttackBonus(w, real)} / {CreatureRules.BaseAttackBonus(w, copy)}");
            for (int save = 1; save <= 3; save++)
                Assert.True(CreatureRules.BaseSave(w, real, save) == CreatureRules.BaseSave(w, copy, save), $"{at}: save {save} {CreatureRules.BaseSave(w, real, save)} / {CreatureRules.BaseSave(w, copy, save)}");
            Assert.Equal(real.Template.GetList("LvlStatList").Count, copy.Template.GetList("LvlStatList").Count);
            Assert.Equal(real.Template.GetList("LvlStatList").Select(e => e.GetInt("LvlStatClass")), copy.Template.GetList("LvlStatList").Select(e => e.GetInt("LvlStatClass")));
            Assert.Equal(real.Template.GetInt("SkillPoints"), copy.Template.GetInt("SkillPoints"));
        }
        Assert.Equal(30, copy.TotalLevel);
        // The real creature's history was not touched by the plans made of it, and the copies never became part of the world.
        Assert.Equal(30, real.Template.GetList("LvlStatList").Count);
    }

    /// <summary>A feat taken twice is held once, in the copy as in the real level.</summary>
    [DataFact]
    public void AFeatTakenAgainIsHeldOnceInThePlansCopy()
    {
        var w = Make("0 a FEAT 0 **** ****" + "\n");
        var c = Character(w, Human, (Fighter, 2));
        c.Feats.Add(Toughness);
        var plan = ProgressionRules.Plan(w, c, new LevelChoice { Class = Fighter, Feats = { Toughness } }, player: false);
        Assert.Equal(1, plan.After.Feats.Count(f => f == Toughness));
        // A blueprint creature's history is its first entry only (later levels follow one that is complete, as the real
        // level writes it); the copy has it, the creature itself is left without.
        Assert.Equal(1, plan.After.Template.GetList("LvlStatList").Count);
        Assert.False(c.Template.Has("LvlStatList"));
    }
}
