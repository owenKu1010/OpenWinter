namespace OpenWinter.Game.Progression;

/// <summary>
/// How faithfully a class or race follows its 3.5 source book, for the gold tags in character creation:
/// <see cref="Level.Full"/> every rule from the book is in, <see cref="Level.Most"/> most of them, with the gaps
/// listed in the project's restoration notes. Keyed by the classes.2da / racialtypes.2da Label (rows move between
/// builds; labels do not). Hand-kept from the class and race lines' audits; a fork addition.
/// </summary>
public static class Restoration
{
    public enum Level { None = 0, Most = 1, Full = 2 }

    // 2026-12-02, from the A lines' "differs from the book" scan (專案資料/遷移/A-與原書不同清單-1202.txt and its
    // A1/A2/A7 triage): Full = no open line; Most = 1 to 4 open lines (or a missing piece named in the class text).
    // Classes with 5 or more open lines, hand-written ones and those without a book are left untagged.
    static readonly Dictionary<string, Level> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dervish"] = Level.Full,              // 狂舞僧
        ["Kensai"] = Level.Full,               // 剑圣
        ["HunterOfTheDead"] = Level.Full,      // 亡灵猎手
        ["Bowman"] = Level.Full,               // 弓手
        ["BearWarrior"] = Level.Full,          // 熊战士
        ["WarChanter"] = Level.Full,           // 战之歌者
        ["Dragonkith"] = Level.Most,           // 龙之邻：龙伙伴已做，尚有待决定项
        ["DarkwoodStalker"] = Level.Most,      // 暗林行者：黑暗视觉表
        ["InvisibleBlade"] = Level.Most,       // 无踪短刃
        ["IllithidSlayer"] = Level.Most,       // 灵吸怪杀手
        ["Elocater"] = Level.Most,             // 转位者
        ["OccultSlayer"] = Level.Most,         // 法师杀手
        ["SacredExorcist"] = Level.Most,       // 神圣驱魔师
        ["RainbowServant"] = Level.Most,       // 彩虹侍者
        ["ExoticWeaponMaster"] = Level.Most,   // 异种武器大师
        ["ArcaneScholar"] = Level.Most,        // 烛堡奥术学者
        ["Incantatrix"] = Level.Most,          // 超魔咒使
        ["ArcaneHierophant"] = Level.Most,     // 奥术大祭司
        ["Elemental_Savant_Acid"] = Level.Most, ["Elemental_Savant_Cold"] = Level.Most,   // 元素学者（奥术）
        ["Elemental_Savant_Elec"] = Level.Most, ["Elemental_Savant_Fire"] = Level.Most,
        ["DIV_ELE_Savant_Acid"] = Level.Most, ["DIV_ELE_Savant_Cold"] = Level.Most,       // 元素学者（神术）
        ["DIV_ELE_Savant_Elec"] = Level.Most, ["DIV_ELE_Savant_Fire"] = Level.Most,
        ["Anti_Paladin"] = Level.Most,         // 邪武士：缺 6 个法术与坐骑
    };

    // From race_port/原书对照.md §8 (the corrected comparison) less what 未还原清单.md still lists.
    static readonly Dictionary<string, Level> Races = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Jungle_Elf"] = Level.Full,           // 丛林精灵
        ["Jungle_Half_Elf"] = Level.Full,      // 丛林半精灵
        ["Jungle_Halfling"] = Level.Full,      // 丛林半身人
        ["Jungle_Half_Orc"] = Level.Full,      // 丛林半兽人
        ["Jungle_Orc"] = Level.Full,           // 丛林兽人
        ["Lightfoot_Halfling"] = Level.Full,   // 轻足半身人
        ["Painted_Elf"] = Level.Full,          // 纹身精灵
        ["Hellbred_Body"] = Level.Most,        // 地狱之子（身体）：魔鬼恩宠未加到属性检定
        ["Jungle_Dwarf"] = Level.Most,         // 丛林矮人：下盘稳固仍是近似
        ["Shield_Dwarf"] = Level.Most,         // 盾矮人：同上
        ["Jungle_Goblin"] = Level.Most,        // 丛林地精：攀爬速度
        ["Jungle_Kobold"] = Level.Most,        // 丛林狗头人：高地适应
        ["Water_Half_Orc"] = Level.Most,       // 水半兽人：元素生物按外观判定
        ["Fire_Half_Elf"] = Level.Most,        // 火半精灵：同上
        ["Dream_Dwarf"] = Level.Most,          // 梦矮人
        ["Chaos_Gnome"] = Level.Most,          // 混沌侏儒
        ["Ice_Gnome"] = Level.Most,            // 冰侏儒
        ["Glacier_Dwarf"] = Level.Most,        // 冰川矮人
        ["Illumian"] = Level.Most,             // 徽民
        ["Sea_Kin"] = Level.Most,              // 海亲族
    };

    public static Level OfClass(string label) => Classes.GetValueOrDefault(label.Trim());
    public static Level OfRace(string label) => Races.GetValueOrDefault(label.Trim());
}
