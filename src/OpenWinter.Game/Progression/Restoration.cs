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

    // 2026-12-03, every class we implemented, from the class guides' "not done / differs from the book" sections
    // and the classgen notes. Full = no missing rule (presentation differences only); Most = a few missing pieces.
    // Classes still missing several features or a core one stay untagged: the Bahamut warder,
    // the Chronepsis watcher, the Tiamat ravager, Rimefire Witch, Divine Mind, Ardent, Dungeon Delver,
    // Thief-Acrobat and the two monster classes. Whoever finishes a class or race updates this list.
    static readonly Dictionary<string, Level> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dervish"] = Level.Full,                     // 狂舞僧
        ["Kensai"] = Level.Full,                      // 剑圣
        ["HunterOfTheDead"] = Level.Full,             // 亡灵猎手
        ["Bowman"] = Level.Full,                      // 弓手
        ["BearWarrior"] = Level.Full,                 // 熊战士
        ["WarChanter"] = Level.Full,                  // 战之歌者
        ["Spellthief"] = Level.Full,                  // 盗法者
        ["Thaumaturgist"] = Level.Full,               // 咒法召唤师
        ["Dragonkith"] = Level.Most,                  // 龙之邻
        ["DarkwoodStalker"] = Level.Most,             // 暗林行者
        ["InvisibleBlade"] = Level.Most,              // 无踪短刃
        ["IllithidSlayer"] = Level.Most,              // 灵吸怪杀手
        ["Elocater"] = Level.Most,                    // 转位者
        ["OccultSlayer"] = Level.Most,                // 法师杀手
        ["SacredExorcist"] = Level.Most,              // 神圣驱魔师
        ["RainbowServant"] = Level.Most,              // 彩虹侍者
        ["ExoticWeaponMaster"] = Level.Most,          // 异种武器大师
        ["ArcaneScholar"] = Level.Most,               // 烛堡奥术学者
        ["Incantatrix"] = Level.Most,                 // 超魔咒使
        ["ArcaneHierophant"] = Level.Most,            // 奥术大祭司
        ["Elemental_Savant_Acid"] = Level.Most,       // 元素学者（土·奥术）
        ["Elemental_Savant_Cold"] = Level.Most,       // 元素学者（水·奥术）
        ["Elemental_Savant_Elec"] = Level.Most,       // 元素学者（气·奥术）
        ["Elemental_Savant_Fire"] = Level.Most,       // 元素学者（火·奥术）
        ["DIV_ELE_Savant_Acid"] = Level.Most,         // 元素学者（土·神术）
        ["DIV_ELE_Savant_Cold"] = Level.Most,         // 元素学者（水·神术）
        ["DIV_ELE_Savant_Elec"] = Level.Most,         // 元素学者（气·神术）
        ["DIV_ELE_Savant_Fire"] = Level.Most,         // 元素学者（火·神术）
        ["Anti_Paladin"] = Level.Most,                // 邪武士
        ["Soulknife"] = Level.Most,                   // 魂刃者
        ["Soulbow"] = Level.Most,                     // 魂之弓
        ["Loremaster"] = Level.Most,                  // 博学士
        ["Alaghar"] = Level.Most,                     // 阿拉格
        ["Minstrel_of_the_Edge"] = Level.Most,        // 崖畔吟游诗人
        ["Blood_Archer"] = Level.Most,                // 血弓手
        ["CelestialMystic"] = Level.Most,             // 天界秘奥师
        ["Swanmay"] = Level.Most,                     // 天鹅之女
        ["DragonAscendant"] = Level.Most,             // 封神之龙
        ["SavantAboleth"] = Level.Most,               // 底栖魔鱼专家
        ["Streetfighter"] = Level.Most,               // 街头霸王
    };

    // 2026-12-03, all 78 added races, from the handbook's per-race list (differences and written-only traits) plus
    // what it does not print: cold / heat endurance of the arctic and desert races, ghost sound and prestidigitation
    // of the gnomes, the fire hobgoblin's level adjustment. Untagged: Janni, Lillend, Synad, Dragonborn, Kyton.
    static readonly Dictionary<string, Level> Races = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Aquatic_Dwarf"] = Level.Full,               // 水生矮人
        ["Aquatic_Human"] = Level.Full,               // 水生人类
        ["Aquatic_Orc"] = Level.Full,                 // 水生兽人
        ["Aquatic_Half_Orc"] = Level.Full,            // 水生半兽人
        ["Aquatic_Halfling"] = Level.Full,            // 水生半身人
        ["Aquatic_Goblin"] = Level.Full,              // 水生地精
        ["Aquatic_Kobold"] = Level.Full,              // 水生狗头人
        ["Aquatic_Half_Elf_UA"] = Level.Full,         // 水生半精灵（破译奥秘）
        ["Aquatic_Elf_UA"] = Level.Full,              // 水生精灵（破译奥秘）
        ["Aquatic_Half_Elf"] = Level.Full,            // 水生半精灵
        ["Air_Goblin"] = Level.Full,                  // 风地精
        ["Fire_Elf"] = Level.Full,                    // 火精灵
        ["Jungle_Dwarf"] = Level.Full,                // 丛林矮人
        ["Jungle_Elf"] = Level.Full,                  // 丛林精灵
        ["Jungle_Half_Elf"] = Level.Full,             // 丛林半精灵
        ["Jungle_Halfling"] = Level.Full,             // 丛林半身人
        ["Jungle_Half_Orc"] = Level.Full,             // 丛林半兽人
        ["Jungle_Orc"] = Level.Full,                  // 丛林兽人
        ["Shoal_Halfling"] = Level.Full,              // 浅滩半身人
        ["Painted_Elf"] = Level.Full,                 // 纹身精灵
        ["Deepwyrm_Half_Drow"] = Level.Full,          // 深龙半卓尔
        ["Seacliff_Dwarf"] = Level.Full,              // 海崖矮人
        ["Aventi"] = Level.Full,                      // 海灵
        ["Darfellan"] = Level.Full,                   // 虎鲸人
        ["Shield_Dwarf"] = Level.Full,                // 盾矮人
        ["Lightfoot_Halfling"] = Level.Full,          // 轻足半身人
        ["Water_Orc"] = Level.Most,                   // 水兽人
        ["Water_Halfling"] = Level.Most,              // 水半身人
        ["Water_Half_Orc"] = Level.Most,              // 水半兽人
        ["Earth_Dwarf"] = Level.Most,                 // 土矮人
        ["Earth_Kobold"] = Level.Most,                // 土狗头人
        ["Air_Gnome"] = Level.Most,                   // 风侏儒
        ["Fire_Half_Elf"] = Level.Most,               // 火半精灵
        ["Fire_Hobgoblin"] = Level.Most,              // 火大地精
        ["Jungle_Gnome"] = Level.Most,                // 丛林侏儒
        ["Jungle_Goblin"] = Level.Most,               // 丛林地精
        ["Jungle_Kobold"] = Level.Most,               // 丛林狗头人
        ["Aquatic_Gnome"] = Level.Most,               // 水生侏儒
        ["Aquatic_Elf"] = Level.Most,                 // 水生精灵
        ["Arctic_Elf"] = Level.Most,                  // 极地精灵
        ["Arctic_Gnome"] = Level.Most,                // 极地侏儒
        ["Arctic_Half_Elf"] = Level.Most,             // 极地半精灵
        ["Arctic_Halfling"] = Level.Most,             // 极地半身人
        ["Arctic_Half_Orc"] = Level.Most,             // 极地半兽人
        ["Arctic_Orc"] = Level.Most,                  // 极地兽人
        ["Arctic_Goblin"] = Level.Most,               // 极地地精
        ["Arctic_Kobold"] = Level.Most,               // 极地狗头人
        ["Desert_Dwarf"] = Level.Most,                // 沙漠矮人
        ["Desert_Elf"] = Level.Most,                  // 沙漠精灵
        ["Desert_Gnome"] = Level.Most,                // 沙漠侏儒
        ["Desert_Half_Elf"] = Level.Most,             // 沙漠半精灵
        ["Desert_Halfling"] = Level.Most,             // 沙漠半身人
        ["Desert_Half_Orc"] = Level.Most,             // 沙漠半兽人
        ["Desert_Orc"] = Level.Most,                  // 沙漠兽人
        ["Desert_Goblin"] = Level.Most,               // 沙漠地精
        ["Desert_Kobold"] = Level.Most,               // 沙漠狗头人
        ["Chaos_Gnome"] = Level.Most,                 // 混沌侏儒
        ["Ice_Gnome"] = Level.Most,                   // 冰侏儒
        ["Glacier_Dwarf"] = Level.Most,               // 冰川矮人
        ["Illumian"] = Level.Most,                    // 徽民
        ["Sea_Kin"] = Level.Most,                     // 海亲族
        ["Hellbred_Body"] = Level.Most,               // 地狱之子（身体特征）
        ["Hellbred_Soul"] = Level.Most,               // 地狱之子（灵魂特征）
        ["Thri_Kreen"] = Level.Most,                  // 螳螂人
        ["Forestlord_Half_Elf"] = Level.Most,         // 林君半精灵
        ["Frostblood_Half_Orc"] = Level.Most,         // 霜血半兽人
        ["Spellscale"] = Level.Most,                  // 法鳞
        ["Raptoran"] = Level.Most,                    // 枭人
        ["Badlands_Dwarf"] = Level.Most,              // 废土矮人
        ["Scablands_Half_Orc"] = Level.Most,          // 荒地半兽人
        ["Dream_Dwarf"] = Level.Most,                 // 梦矮人
        ["Wavecrest_Gnome"] = Level.Most,             // 浪尖侏儒
        ["Deepwyrm_Drow"] = Level.Most,               // 深龙卓尔
    };

    public static Level OfClass(string label) => Classes.GetValueOrDefault(label.Trim());
    public static Level OfRace(string label) => Races.GetValueOrDefault(label.Trim());
}
