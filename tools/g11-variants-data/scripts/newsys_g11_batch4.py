"""G11 第 4 批手写变体：UA-01..40 里 TODO／TODO-新機制 且尚无同名变体的列。
专长号 28920–28969。输出到 g11_variants/manual4/。python -X utf8 -I -B newsys_g11_batch4.py
读：PRC8 的 spells.2da（法术行号）、cls_feat_fight.2da（战士奖励专长表）、cls_spgn_sorc.2da、base cls_spkn_sorc.2da（战斗术士的施法表）。"""
import os, re
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'g11_variants', 'manual4'); os.makedirs(OUT, exist_ok=True)
PRC = r'E:/Claude/Openwinter/專案資料/prc8-src/nwn/nwnprc/trunk/2das/'
BASE = r'E:/Claude/Openwinter/專案資料/prc8-src/nwn/nwnprc/DocGen/trunk/base_nwn_files/'
BARB, BARD, CLERIC, DRUID, FIGHTER, MONK, PAL, RANGER, ROGUE, SORC, WIZ = 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10
NL = chr(10)

# ---------- 专长 ----------
FEATS = []          # (号, 英文, 简中, 先决, Kind)
_next = [28920]
def feat(en, zh, pre, kind='MARKER'):
    n = _next[0]; _next[0] += 1
    FEATS.append((n, en, zh, pre, kind)); return n

V = []
def var(label, ua, cls, name, desc, replaces='', gives='', excludes='', **extra):
    V.append(dict(Label=label, UA=ua, Name=name, Desc=desc, Class=str(cls), Kind='ALT', Replaces=replaces, Gives=gives, Excludes=excludes, **extra))
def g(*pairs): return ';'.join('%d@%d' % p for p in pairs)
LATER = []
def later(ua, ft, kind, text): LATER.append((ua, str(ft) if ft else '****', kind, text))

# ---------- 法术行号查找 ----------
def _key(s): return re.sub(r'[^a-z]', '', s.lower().replace("'s", '')).replace('s', '')
_P = {}
for _l in open(PRC + 'spells.2da', encoding='utf-8', errors='replace').read().splitlines()[2:]:
    _t = re.findall(r'"[^"]*"|\S+', _l)
    if len(_t) > 2 and _t[0].isdigit() and not _t[1].startswith('****') and int(_t[0]) < 12000:
        _P.setdefault(_key(_t[1]), int(_t[0]))
SPELL_MISS = {}
def sp(tag, items):
    ok = []
    for name, lvl in items:
        r = _P.get(_key(name))
        if r is None: SPELL_MISS.setdefault(tag, []).append((name, lvl))
        else: ok.append((r, lvl))
    return ok

# =============== UA-01 专制圣武士 ===============
f01a = feat('Paladin of Tyranny: Aura of Evil', '专制圣武士：邪恶灵光', '专制圣武士：邪恶灵光，力量等于圣武士等级，如同邪恶神祇的牧师')
f01b = feat('Paladin of Tyranny: Detect Good', '专制圣武士：侦测善良', '专制圣武士：随意使用侦测善良（类法术）')
f01c = feat('Paladin of Tyranny: Smite Good', '专制圣武士：破善斩', '专制圣武士：破善斩（超自然），成长与破邪斩相同')
f01d = feat('Paladin of Tyranny: Death Touch', '专制圣武士：死亡之触', '专制圣武士2级：死亡之触（超自然），取代圣疗')
f01e = feat('Paladin of Tyranny: Aura of Despair', '专制圣武士：绝望圣光', '专制圣武士3级：绝望圣光（超自然），10尺内敌人所有豁免 -2')
f01f = feat('Paladin of Tyranny: Rebuke Undead', '专制圣武士：斥喝不死生物', '专制圣武士4级：斥喝不死生物，取代驱散不死生物')
f01g = feat('Paladin of Tyranny: Inflict Disease', '专制圣武士：引发疾病', '专制圣武士6级：引发疾病（类法术），每周次数等于标准圣武士移除疾病的次数')
f01h = feat('Paladin of Tyranny Spells', '专制圣武士法术', '专制圣武士：圣武士法术表改为邪恶法术表', 'SPELLS')
T1 = sp('Tyranny', [('Bane', 1), ('Corrupt Weapon', 1), ('Create Water', 1), ('Curse Water', 1), ('Detect Poison', 1), ('Detect Undead', 1), ('Divine Favor', 1), ('Doom', 1),
                    ('Endure Elements', 1), ('Inflict Light Wounds', 1), ('Magic Weapon', 1), ('Protection from Chaos', 1), ('Protection from Good', 1), ('Read Magic', 1), ('Resistance', 1), ('Virtue', 1),
                    ("Bull's Strength", 2), ('Cure Light Wounds', 2), ('Darkness', 2), ('Delay Poison', 2), ("Eagle's Splendor", 2), ('Hold Person', 2), ('Inflict Moderate Wounds', 2), ("Owl's Wisdom", 2),
                    ('Resist Elements', 2), ('Undetectable Alignment', 2),
                    ('Bestow Curse', 3), ('Cure Moderate Wounds', 3), ('Deeper Darkness', 3), ('Discern Lies', 3), ('Dispel Magic', 3), ('Greater Magic Weapon', 3), ('Heal Mount', 3), ('Prayer', 3),
                    ('Inflict Serious Wounds', 3), ('Magic Circle against Chaos', 3), ('Magic Circle against Good', 3),
                    ('Break Enchantment', 4), ('Dispel Chaos', 4), ('Dispel Good', 4), ('Cure Serious Wounds', 4), ('Dominate Person', 4), ('Inflict Critical Wounds', 4), ('Unholy Sword', 4)])
var('PaladinOfTyranny', 'UA-01', PAL, '专制圣武士', '圣武士阵营变体(守序邪恶)：邪恶灵光、随意侦测善良、破善斩、死亡之触、绝望圣光、斥喝不死生物、引发疾病，法术表改为邪恶法术。取代破邪斩、驱散不死生物、勇气圣光。'
    '(The_effects_of_the_evil_aura,_Smite_Good,_Death_Touch,_Aura_of_Despair,_Rebuke_Undead_and_Inflict_Disease_are_not_modelled;_the_standard_paladin_spells_are_not_removed;_the_lawful_evil_code_and_companion_rules_are_not_modelled.)',
    'SMITE_EVIL;TURN_UNDEAD;AURA_COURAGE', g((f01a, 1), (f01b, 1), (f01c, 1), (f01d, 2), (f01e, 3), (f01f, 4), (f01g, 6), (f01h, 1)),
    'PaladinOfSlaughter;PaladinOfLiberty;RebukeDragonsPaladin', Align='LE')
later('UA-01', f01a, 'AURA', '邪恶灵光：侦测邪恶用的灵光力量等于圣武士等级（fork_aura 为“不交付”表；没有可用的灵光表）。')
later('UA-01', f01b, 'SPELLLIKE', '随意侦测善良（类法术）：没有“随意使用法术”的表，只有标记。')
later('UA-01', f01c, 'SCRIPT', '破善斩：对善良目标的破邪斩镜像（攻击加魅力、伤害加圣武士等级；每日次数同破邪斩）。引擎的破邪斩（301）只认邪恶目标，要脚本或表支持“破善”。')
later('UA-01', f01d, 'SCRIPT', '死亡之触：接触攻击造成 圣武士等级×魅力调整 点伤害（每日总量），意志豁免(10+半级+魅力)减半，也可对不死生物当作圣疗治疗；需要接口。')
later('UA-01', f01e, 'AURA', '绝望圣光：10尺内敌人所有豁免 -2（勇气圣光镜像）；fork_aura 不交付，需要灵光表支持“敌人减值”。')
later('UA-01', f01f, 'TURN', '斥喝不死生物（取代驱散）：fork_turnkind 只有“驱散某种族／驾驭”的行（RebukeDragons 用它），斥喝不死的驾驭版没有行可套（呵斥龙类的表不含不死）。')
later('UA-01', f01g, 'SPELLLIKE', '引发疾病（疫病术）：每周次数＝标准圣武士移除疾病的次数（6 级起每 3 级 +1）；需要每周次数接口与疫病术触碰。')
later('UA-01', f01h, 'SPELLLIST', '专制圣武士法术表已用 fork_spelllist 把邪恶法术加入；原圣武士法术表中的法术没有“删除”表，仍在（ReplaceSpells 只能逐个换，不能整表替换）。缺的法术见 missing.txt。')

# =============== UA-06 野蛮吟游诗人 ===============
f06a = feat('Barbarian Bard Spells', '野蛮吟游诗人法术', '野蛮吟游诗人：吟游诗人法术表加入自然、野性法术', 'SPELLS')
f06b = feat('Barbarian Bard: Illiteracy', '野蛮吟游诗人：文盲', '野蛮吟游诗人：与野蛮人一样是文盲，不能使用或抄录卷轴')
B6 = sp('BarbarianBard', [('Calm Animals', 1), ('Detect Snares and Pits', 1), ('Endure Elements', 1), ("Summon Nature's Ally I", 1),
                          ("Bull's Strength", 2), ('Pass without Trace', 2), ("Summon Nature's Ally II", 2),
                          ('Snare', 3), ("Summon Nature's Ally III", 3),
                          ('Insect Plague', 4), ("Summon Nature's Ally IV", 4),
                          ('Commune with Nature', 5), ("Summon Nature's Ally V", 5),
                          ('Creeping Doom', 6), ('Reincarnate', 6), ("Summon Nature's Ally VI", 6)])
var('BarbarianBard', 'UA-06', BARD, '野蛮吟游诗人', '吟游诗人变体：必须是混乱阵营，是文盲，法术表加入自然系法术。'
    '(The_good_Fortitude_and_Will_and_poor_Reflex_saves,_the_class_skill_changes,_the_removal_of_Calm_Emotions,_Comprehend_Languages,_Detect_Secret_Doors,_Erase,_Magic_Mouth,_Read_Magic,_Serpent_Sigil_and_Summon_Monster_from_the_spell_list,_and_the_illiteracy_penalties_are_not_modelled.)',
    '', g((f06a, 1), (f06b, 1)), '', Align='CG;CN;CE')
later('UA-06', f06a, 'SPELLLIST', '野蛮吟游诗人要从表中删除安定心神、通晓语言、侦测密门、抹消术、魔法伎俩、阅读魔法、蛇纹法印、怪物召唤术（1-6）：没有“整表删除”表，只加入新增法术；缺的法术见 missing.txt。')
later('UA-06', f06b, 'SCRIPT', '文盲：不能使用或抄录卷轴（吟游诗人本来就不抄录），无对应限制表。')
later('UA-06', None, 'SAVE', '基本豁免改为良好坚韧与意志、较差反射：fork_variant 的 Fort/Ref/Will 是每级固定增减，表达不了好／差豁免曲线的差。')
later('UA-06', None, 'SKILL', '失去文书解读与语言、加入生存：本游戏没有这三个技能行（skills.2da 无 Survival／Decipher Script／Speak Language），SkillAdd／SkillDrop 无法写。')

# =============== UA-08 城市巡林客 ===============
f08a = feat('Urban Tracking', '城市追踪', '城市巡林客1级：以收集信息追踪目标，取代追踪')
f08b = feat('Urban Ranger: Swift Tracker', '城市巡林客：迅捷追踪者', '城市巡林客8级：城市追踪每半小时检定一次且不受 -5 减值')
f08c = feat('Urban Ranger: Hide in Plain Sight', '城市巡林客：躲藏目光（任意区域）', '城市巡林客17级：躲藏目光不限自然地形')
f08d = feat('Urban Ranger Spells', '城市巡林客法术', '城市巡林客：巡林客法术表加入城市法术', 'SPELLS')
f08e = feat('Urban Ranger Traits', '城市巡林客特性', '城市巡林客：动物伙伴不大于中型、野性认同仅半级、宿敌可选组织、没有穿林与伪装')
U8 = sp('UrbanRanger', [('Comprehend Languages', 1), ('Detect Chaos', 1), ('Detect Evil', 1), ('Detect Good', 1), ('Detect Law', 1), ('Detect Secret Doors', 1), ('Message', 1),
                        ('Detect Thoughts', 2), ('Knock', 2), ('Locate Object', 2), ("Eagle's Splendor", 2),
                        ('Discern Lies', 3), ('Invisibility', 3), ('Speak with Dead', 3), ('Glibness', 3),
                        ('Dimensional Anchor', 4), ('Locate Creature', 4), ("Mordenkainen's Faithful Hound", 4), ('True Seeing', 4)])
var('UrbanRanger', 'UA-08', RANGER, '城市巡林客', '巡林客变体：以城市追踪取代追踪，加入察言观色为本职技能，法术表改为城市法术，8级迅捷追踪者，躲藏目光不限地形。'
    '(The_Gather_Information_and_Knowledge_(local)_class_skills,_the_loss_of_Knowledge_(nature,_dungeoneering)_and_Survival,_Urban_Tracking_rules,_Swift_Tracker,_half-level_Wild_Empathy,_organisation_favored_enemies,_the_medium_size_limit_on_animal_companions,_the_loss_of_Woodland_Stride_and_Camouflage,_Hide_in_Plain_Sight_anywhere,_and_the_removal_of_the_nature_spells_are_not_modelled.)',
    'TRACKLESS;RAN_SK_URBAN', g((f08a, 1), (f08b, 8), (f08c, 17), (f08d, 1), (f08e, 1)), 'RangerSandwalker', SkillAdd='30')
later('UA-08', f08a, 'SCRIPT', '城市追踪专长：要追踪失踪者／嫌疑人，收集信息检定 DC 随聚落规模、次数 1d3～2d4+2，每小时一检（侧栏表）；没有这个技能（Gather Information），也没有追踪系统。')
later('UA-08', f08b, 'SCRIPT', '迅捷追踪者：每半小时检定一次且不吃 -5。')
later('UA-08', f08c, 'SCRIPT', '躲藏目光不限地形：没有躲藏目光的地形限制表可放开。')
later('UA-08', f08d, 'SPELLLIST', '城市巡林客要删除的 16 个自然法术（动物使者、魅惑动物、侦测动植物、动物交谈、强力坚韧术、动物定身术、圈套术、植物交谈、命令植物、植物凋零、植物滋长、缩小动物、树化术、水面行走、问道自然、融身入林）没有“删除”表；新增法术已加入，缺的见 missing.txt。')
later('UA-08', f08e, 'SCRIPT', '动物伙伴限中型以下（CompanionList 可限种类，需查伙伴表行号）；野性认同只加半级（fork_wildempathy 只能“加等级”）；宿敌可选组织（fork_variant FoeTypes 限专长，组织不是专长）；失去穿林、伪装（它们不在 fork_vslot 的槽里）。')
later('UA-08', None, 'SKILL', '收集信息、知识（本地）为本职，失去知识（自然、地下城）与生存：skills.2da 没有这些技能行；只加了察言观色(30)。')

# =============== UA-09 位面巡林客 ===============
f09 = feat('Planar Ranger Traits', '位面巡林客特性', '位面巡林客：对天界或炼狱魔法兽的野性认同无惩罚（对动物 -4）；可选天界或炼狱版本动物伙伴；影响动物的法术也影响天界或炼狱版本动物')
var('PlanarRanger', 'UA-09', RANGER, '位面巡林客', '巡林客变体：加入知识(位面)与位面语言为本职技能；非邪恶可选天界版动物伙伴，非善良可选炼狱版动物伙伴；对动物野性认同 -4，对天界或炼狱魔法兽无惩罚。'
    '(The_Knowledge_(planes)_and_planar_language_class_skills,_the_celestial_and_fiendish_animal_companions,_the_changed_Wild_Empathy_penalties_and_spells_affecting_celestial_and_fiendish_animals_are_not_modelled.)',
    '', g((f09, 1)), 'UrbanRanger')
later('UA-09', f09, 'COMPANION', '天界／炼狱版动物伙伴：需要动物伙伴表里有天界／炼狱模板的行，再用 CompanionList 限制（fork_companion 为“不交付”表，行号未定）；阵营条件（非邪恶／非善良）也要核对。')
later('UA-09', f09, 'WILDEMPATHY', '野性认同：对动物 -4、对天界／炼狱魔法兽无惩罚——fork_wildempathy 只能加等级与加值，不能按目标类别区分。')
later('UA-09', f09, 'SPELLRULE', '影响动物的法术也能影响天界／炼狱版动物：没有目标类别改写表。')
later('UA-09', None, 'SKILL', '知识(位面)与位面语言为本职：skills.2da 没有语言技能与知识(位面)单独行。')

# =============== UA-11 德鲁伊复仇者 ===============
f11a = feat('Druid Avenger: Rage', '德鲁伊复仇者：狂暴', '德鲁伊复仇者1级：狂暴(特异)每天1次，每5级多1次；没有高等狂暴、意志坚定、终极狂暴')
f11b = feat('Druid Avenger: Fast Movement', '德鲁伊复仇者：健步如飞', '德鲁伊复仇者：基本地面速度 +10 尺(同野蛮人，特异)')
f11c = feat('Druid Avenger: Tireless Rage', '德鲁伊复仇者：不疲狂暴', '德鲁伊复仇者17级：狂暴后不再疲乏')
f11d = feat('Druid Avenger Penalties', '德鲁伊复仇者代价', '德鲁伊复仇者：没有动物伙伴，不能把法术转换成召唤法术，野性认同检定 -4')
var('DruidAvenger', 'UA-11', DRUID, '德鲁伊复仇者', '德鲁伊变体：获得狂暴与健步如飞，失去动物伙伴与法术转换(自发召唤)，威吓取代交涉为本职技能，野性认同 -4。'
    '(The_rage_uses,_Fast_Movement_(armor_and_load_limits),_Tireless_Rage,_and_the_-4_Wild_Empathy_penalty_are_not_modelled.)',
    'DRU_COMPANION;DRU_SPONT_SUMMON;DRU_SK_AVENGER', g((f11a, 1), (f11b, 1), (f11c, 17), (f11d, 1)), '', SkillAdd='24', SkillDrop='12')
later('UA-11', f11a, 'RAGE', '狂暴 1 次/日、每 5 级 +1：fork_rage 只给“狂暴中的额外加值”，不能授予狂暴能力本身及每日次数（要有 293 狂暴专长与职业次数表）；不给高等狂暴等。')
later('UA-11', f11b, 'SPEED', '健步如飞 +10 尺：fork_feat_gift 的 Land 是无条件加成，但野蛮人原条件（中甲以下、非重载）限制没有表，故不写成无条件；标记。')
later('UA-11', f11c, 'RAGE', '17 级起狂暴后不疲劳：fork_rage 的 Fatigue 只能“加”疲惫轮数，不能取消。')
later('UA-11', f11d, 'WILDEMPATHY', '野性认同检定 -4：fork_wildempathy 的 Bonus 可为负，但是行为是“职业等级算进野性认同等级”，会重复计算德鲁伊等级，不能只加减值。')

# =============== UA-12 猎手德鲁伊 ===============
f12a = feat('Hunter Druid: Wisdom AC and Speed', '猎手德鲁伊：无甲防御与速度', '猎手德鲁伊：无甲 AC 加值(同武僧，用感知调整值)与快速移动(同武僧)')
f12b = feat('Hunter Druid: Track', '猎手德鲁伊：追踪', '猎手德鲁伊：奖励专长追踪；8级起快速追踪(同巡林客)')
f12c = feat('Hunter Druid: Favored Enemy', '猎手德鲁伊：宿敌', '猎手德鲁伊：宿敌(同巡林客)')
WS = [(305, 5), (335, 6), (336, 7), (337, 10), (338, 14), (339, 18), (304, 16), (340, 17), (341, 19), (342, 20)]
WSN = ['DRU_WS_%d' % i for i in range(len(WS))]
var('HunterDruid', 'UA-12', DRUID, '无名变体:猎手德鲁伊', '德鲁伊变体：失去防具与盾牌擅长和荒野变形；获得无甲 AC 加值(感知)、快速移动、宿敌、追踪与快速追踪。'
    '(The_unarmored_AC_bonus,_Fast_Movement_for_a_monk,_Favored_Enemy,_Track_and_Swift_Tracking_are_not_modelled.)',
    'DRU_ARM_LIGHT;DRU_ARM_MED;DRU_SHIELD;' + ';'.join(WSN), g((f12a, 1), (f12b, 1), (f12c, 1)), 'DruidNaturalFeatures')
later('UA-12', f12a, 'AC', '无甲 AC 加值(如武僧，感知调整)：fork_variant 无按感知的无甲 AC 栏（MONK_AC 是武僧专长 260，只看武僧等级）；快速移动(武僧速度)只认武僧职业等级（fork_extenduses 的 MONK_SPEED）。')
later('UA-12', f12b, 'TRACK', '追踪(奖励专长)与快速追踪：没有追踪系统，PRC 有 Track(2569) 但本变体无法保证接入；标记。')
later('UA-12', f12c, 'FOE', '宿敌(如游侠，1/5/10/15/20 级升)：游侠宿敌选择在 FAVORED_ENEMY 脚本槽；德鲁伊没有宿敌选择入口，PickTable 要选在替换槽的等级，对不上 1/5/10/15/20。')

# =============== UA-25 猎人野蛮人 ===============
f25a = feat('Hunter Barbarian: Favored Enemy', '猎人野蛮人：宿敌', '猎人野蛮人：宿敌(同巡林客)')
f25b = feat('Hunter Barbarian: Improved Precise Shot', '猎人野蛮人：精通精准射击', '猎人野蛮人11级：箭术风格熟稔(精通精准射击)')
var('HunterBarbarian', 'UA-25', BARB, '无名变体:猎人野蛮人', '野蛮人变体：失去狂暴、高等狂暴、意志坚定、不疲狂暴、终极狂暴；获得宿敌与箭术风格(2级连珠箭、6级多重射击、11级精通精准射击)。'
    '(Favored_Enemy,_the_loss_of_Indomitable_Will,_Tireless_Rage_and_Mighty_Rage,_and_Improved_Precise_Shot_are_not_modelled.)',
    'RAGE;BARB_GREATER_RAGE', g((f25a, 1), (30, 2), (3306, 6), (f25b, 11)), 'WhirlwindRage')
later('UA-25', f25a, 'FOE', '宿敌(如游侠)：游侠宿敌选择在 FAVORED_ENEMY 脚本槽，野蛮人没有入口；需要接口（宿敌选择与成长按职业等级）。')
later('UA-25', f25b, 'FEAT', '精通精准射击：基础 feat.2da 没有对应专长行（Manyshot 3306 有），无法 Gives。')
later('UA-25', None, 'SLOT', '失去意志坚定、不疲狂暴、终极狂暴：没有对应的 fork_vslot 槽（PRC cls_feat_barb 只有 BarbarianRage 293、GreaterRage 329），故只能取代 RAGE 与 GREATER_RAGE。')

# =============== UA-26 暴徒 ===============
f26 = feat('Thug', '暴徒', '战士变体暴徒：每级技能点 4+智力；只熟练简易与军用武器和轻甲；城市追踪加入奖励专长表')
var('Thug', 'UA-26', FIGHTER, '暴徒', '战士变体：放弃1级奖励专长以及中甲、重甲、盾牌熟练；加入唬骗与手上功夫为本职技能。'
    '(The_4+Int_skill_points_per_level,_the_Gather_Information_and_Knowledge_(local)_class_skills,_and_Urban_Tracking_as_a_bonus_feat_are_not_modelled.)',
    'BONUS_1;MEDIUM_ARMOR;HEAVY_ARMOR;SHIELD;FTR_SK_THUG', g((f26, 1)), 'SneakFighter', SkillAdd='23;13')
later('UA-26', f26, 'SKILLPOINTS', '每级技能点 4+智力：fork_variant 没有技能点栏（SkillPointBase 是职业表的）。')
later('UA-26', f26, 'FEATLIST', '城市追踪加入战士奖励专长表：没有“向奖励专长表加专长”的表（fork_pick 是新自选组）；且城市追踪本身未实现。')
later('UA-26', None, 'SKILL', '收集信息、知识(本地)为本职：skills.2da 无此行；手上功夫＝Pick Pocket(13) 的对应是推断，请确认。')

# =============== UA-27 偷袭战士 ===============
FSLOTS = [1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20]
SNEAK = [221, 345, 346, 347, 348, 349, 350, 351, 352, 353]       # 1,3,5,…,19 级（同游荡者）
var('SneakFighter', 'UA-27', FIGHTER, '无名变体:偷袭战士', '战士变体：失去全部奖励专长，获得偷袭(如同盗贼，骰数按战士等级每两级成长，1级1d6、3级2d6…19级10d6)。',
    ';'.join('BONUS_%d' % n for n in FSLOTS), ';'.join('%d@%d' % (f, 1 + 2 * i) for i, f in enumerate(SNEAK)), 'Thug')
later('UA-27', None, 'NOTE', '偷袭战士用 PRC 的偷袭专长 221/345–353（同游荡者 cls_feat_rog 的升级：1,3,5…19 级）；原文译注说“骰数如盗贼那样成长”，此处照办。20 级以上（史诗）的战士奖励专长未取代。')

# =============== UA-28 战斗术士 ===============
f28a = feat('Combat Sorcerer: Light Armor Casting', '战斗术士：轻甲施法', '战斗术士：穿轻甲施放术士法术没有奥术失败率', 'ASF')
f28b = feat('Combat Sorcerer: Weapon Proficiency', '战斗术士：武器擅长', '战斗术士1级：任选一件军用轻武器或单手武器的擅长')
var('CombatSorcerer', 'UA-28', SORC, '战斗术士', '术士变体：生命骰 d8，基本攻击加值取牧师(3/4)，威吓取代唬骗为本职技能，1级获得轻甲擅长与一件军用轻武器或单手武器擅长，穿轻甲施术士法术无奥术失败率；每日法术每环 -1，已知法术每环 -1(至少1)。'
    '(The_chosen_martial_weapon_proficiency_and_the_arcane_spell_failure_for_chain_shirts_are_not_modelled.)',
    'SOR_CASTING;SOR_SK_COMBAT', g((3, 1), (f28a, 1), (f28b, 1)), '', Hd='8', BabProg='MEDIUM', SkillAdd='24', SkillDrop='23', GainTable='cls_spgn_csorc', KnownTable='cls_spkn_csorc')
later('UA-28', f28b, 'CHOICE', '选一件军用轻武器或单手武器擅长：需要“选武器”的选择入口（PickTable/PickFree 或脚本）；基础 feat.2da 里每件武器擅长是单独行，选择类。')
later('UA-28', f28a, 'ASF', 'fork_asf：MaxAC 写 3（衬垫、皮甲、镶钉皮甲），Metal 1；链衫(PnP 轻甲)的 NWN AC 数值与鳞甲(中甲)重叠，没有放进去。')

# =============== UA-30..37 武僧战斗方式 ===============
STYLE_SLOTS = 'MONK_STUN_FIST;MONK_DEF_ARROW;MONK_IMP_TRIP'
fCR = feat('Combat Reflexes', '战斗反射', '武僧战斗方式用：基础没有战斗反射专长行，标记')
fIF = feat('Improved Feint', '精通佯攻', '武僧战斗方式用：基础没有精通佯攻专长行，标记')
fIS = feat('Improved Sunder', '精通击破武器', '武僧战斗方式用：基础没有精通击破武器专长行，标记')
fDH = feat('Diehard', '顽强', '武僧战斗方式用：基础没有顽强专长行，标记')
# (label, UA, 英文名, 简中名, 技能行, 技能英文, 技能中文, 1级专长, 2级专长, 6级专长, 6级奖励说明, 取代槽)
STY = [('MonkStyleSnake', 'UA-30', 'Snake Strike', '蛇击流', None, 'Escape Artist', '脱逃', (10, 26, 392), '由闪避专长授予的防御等级闪避加值提高到 +2(先决：平衡 4 级，脱逃 9 级)'),
       ('MonkStyleWuji', 'UA-31', 'Wuji (grapple and disarm)', '无极流', 21, 'Tumble', '翻滚', (2804, fCR, 16), '防御式战斗或寓守于攻时，擒抱与卸除武器检定 +2(先决：翻滚 9 级，寓守于攻)'),
       ('MonkStyleFistFoot', 'UA-32', 'Fist and Foot', '拳脚流', 32, 'Balance', '平衡', (39, 8, 2807), '对试图冲撞或绊摔你的对手借机攻击 +2，避免被绊摔或冲撞的检定 +4(先决：平衡 9 级，翻滚 4 级)'),
       ('MonkStyleHiddenEye', 'UA-33', 'Hidden Eye', '隐目流', 6, 'Listen', '聆听', (fCR, 24, 408), '徒手防御战斗、寓守于攻或完全防御时，闪避防御加值再 +1(先决：聆听 9 级，灵敏)'),
       ('MonkStyleDestroying', 'UA-34', 'Destroying Strike', '灭击流', 24, 'Intimidate', '威吓', (28, 2806, 2805), '威吓使对手士气受挫后10轮内，对其冲撞与闯越的力量检定 +4(先决：威吓 4 级，表演舞蹈 4 级)'),
       ('MonkStylePassive', 'UA-35', 'Passive (feint)', '被动流', 23, 'Bluff', '唬骗', (389, 2807, fIF), '对失去敏捷加值的对手绊摔的力量检定 +4(先决：唬骗 4 级，察言观色 4 级，技能专攻唬骗)'),
       ('MonkStyleTiger', 'UA-36', 'Sleeping Tiger', '睡虎流', 5, 'Hide', '躲藏', (42, 377, fIS), '每轮一次，对失去敏捷加值的对手轻型武器近战多 1d6(先决：躲藏 9 级，猛力攻击)'),
       ('MonkStyleEternal', 'UA-37', 'Eternal (endurance)', '永恒流', 1, 'Concentration', '专注', (40, 2568, fDH), '防御式战斗、寓守于攻或完全防御时伤害减免 2/-(先决：专注 9 级)')]
SKILL_ROWS = []
STYLE_LABELS = [s[0] for s in STY]
for lab, ua, en, zh, sk, ske, skz, fs, cap in STY:
    fid = feat('Monk Style %s: %s +2' % (en, ske), '武僧战斗方式%s：%s +2' % (zh, skz), '武僧1级选%s：%s检定 +2；6级奖励能力（%s）未做' % (zh, skz, cap), 'SKILL' if sk is not None else 'MARKER')
    if sk is not None: SKILL_ROWS.append([fid, sk, 2])
    rep = '' if lab == 'MonkStyleFistFoot' else STYLE_SLOTS
    gv = g(*([(fid, 1)] + ([(fs[0], 1), (fs[1], 2), (fs[2], 6)] if lab != 'MonkStyleFistFoot' else [])))
    others = ';'.join(x for x in STYLE_LABELS if x != lab)
    desc = '武僧战斗方式(1级选)：%s。1级技能 %s +2，奖励专长改为指定三项。' % (zh, skz)
    tag = ('(The_6th-level_bonus_ability_is_not_modelled' + ('' if sk is not None else ',_nor_the_Escape_Artist_bonus_(no_such_skill)') + '.)')
    var(lab, ua, MONK, '战斗方式:' + zh, desc + tag, rep, gv, others)
    later(ua, fid, 'SCRIPT', '6级奖励能力：%s。条件性且有先决条件（到6级时已满足才给），没有对应表。' % cap)
    if sk is None: later(ua, fid, 'SKILL', '脱逃(Escape Artist)技能 +2：skills.2da 没有这个技能行，只有标记。')
later('UA-30..37', fCR, 'FEAT', '战斗反射(Combat Reflexes)：基础 feat.2da 没有这个专长（Lightning Reflexes=24 有），用标记专长代替；其效果（每轮多次借机攻击）未实现。')
later('UA-30..37', fIF, 'FEAT', '精通佯攻：基础 feat.2da 无此专长，标记。')
later('UA-30..37', fIS, 'FEAT', '精通击破武器：基础 feat.2da 无此专长，标记。')
later('UA-30..37', fDH, 'FEAT', '顽强(Diehard)：基础 feat.2da 无此专长，标记。')
later('UA-30..37', None, 'SLOT', '武僧的 1/2/6 级奖励专长在 PRC 的 cls_feat_monk 里是固定的震慑拳(39)／拨挡飞箭(8)／精通绊摔(2807)，无选择；战斗方式取代这三个槽（MONK_STUN_FIST／MONK_DEF_ARROW／MONK_IMP_TRIP）。拳脚流恰好等于这三项，故不取代。')

# =============== UA-39 荒野游荡者 ===============
f39 = feat('Wilderness Rogue Special Abilities', '荒野游荡者特殊能力', '荒野游荡者：特殊能力(10、13、16、19级选取)的可选列表加入穿林(游侠7级)、伪装(游侠13级)、躲藏目光(游侠17级，先决伪装)')
var('WildernessRogue', 'UA-39', ROGUE, '荒野游荡者', '游荡者变体：失去估价与交涉为本职技能，加入驯养动物(动物共鸣)与骑术为本职技能；特殊能力可选列表加入穿林、伪装、躲藏目光。'
    '(The_Decipher_Script,_Forgery,_Gather_Information,_Handle_Animal,_Knowledge_(geography,_nature)_and_Survival_skill_changes_and_the_extra_special_abilities_are_not_modelled.)',
    'ROG_SK_WILD', g((f39, 10)), '', SkillAdd='0;27', SkillDrop='20;12')
later('UA-39', f39, 'PICK', '游荡者特殊能力 10/13/16/19 级的自选列表：加入穿林(200)、伪装、躲藏目光——伪装、躲藏目光在基础专长里没有，且游荡者特殊能力选择的 fork_pick 组归职业表，本变体没有往组里加专长的栏。')
later('UA-39', None, 'SKILL', '文书解读、伪造文书、收集信息、知识(地理、自然)与生存：skills.2da 没有这些行。驯养动物这里对应成 Animal Empathy(0)，请确认；知识(自然)＝Lore 游荡者本来就有。')

# =============== UA-40 正面游荡者 ===============
FIGHT = []
for l in open(PRC + 'cls_feat_fight.2da', encoding='utf-8', errors='replace'):
    t = l.split()
    if len(t) >= 4 and t[0].isdigit() and t[3] == '1': FIGHT.append(int(t[2]))
FIGHT = sorted(set(FIGHT))
RSL = [(f, 1 + 2 * i) for i, f in enumerate(SNEAK)]
f40 = feat('Brawler Rogue: Fighter Bonus Feats', '正面游荡者：战士奖励专长', '正面游荡者：偷袭的每个升级处改为一个战士奖励专长（先决照常）')
var('RogueBrawler', 'UA-40', ROGUE, '无名变体:正面游荡者', '游荡者变体：失去偷袭，获得战士奖励专长(原偷袭成长的10个等级各自选一个)。'
    '(The_fighter_bonus_feat_levels_follow_the_lost_sneak_attack_dice_(1,_3,_5…19)_rather_than_the_fighter_levels.)',
    ';'.join('ROG_SNEAK_%d' % lv for _, lv in RSL), g((f40, 1)), '', PickTable='ow_pick_rog_ftr', PickGroup='RogueBrawlerBonus', PickCount='1')
later('UA-40', f40, 'PICK', '战士奖励专长：自选专长出现在被取代的偷袭槽的等级（1,3,5…19，共 10 个），战士是 1,2,4,6…20（11 个）；等级对不上、数量差一，请 J 看是否要加槽。清单取自 PRC cls_feat_fight 的 List 1，共 %d 项。' % len(FIGHT))

# =============== UA-10 变形者巡林客（fork_form） ===============
f10 = feat('Shapechanger Ranger', '变形者巡林客', '巡林客变体：荒野变形(仅限小型或中型动物)与健步如飞，失去战斗风格')
var('RangerShapechanger', 'UA-10', RANGER, '无名变体:巡林客(变形者)', '巡林客变体：失去战斗风格、精通战斗风格、战斗风格熟稔；获得荒野变形(同德鲁伊，仅限小型或中型动物)与健步如飞(同野蛮人)。'
    '(Wild_Shape_into_small_and_medium_animals,_Fast_Movement,_and_the_loss_of_the_combat_style_are_not_modelled.)',
    '', g((f10, 1)))
later('UA-10', f10, 'FORM', '荒野变形(小／中型动物)：用 fork_form 形态表（需求 363），形态数据待补（动物清单、体型、属性、天生攻击）；荒野变形的每日次数也没有表。')
later('UA-10', f10, 'SPEED', '健步如飞 +10 尺：条件限制（轻甲／非重载），没有表，不写成无条件。')
later('UA-10', f10, 'SLOT', '失去战斗风格(2/6/11 级)：游侠的风格专长槽未定义（RangerDual 374 是固定给的），没有取代，即这个变体不会拿掉任何东西。')

# =============== UA-13 自然特征 ===============
f13 = feat('Natural Features Wild Shape', '自然特征荒野变形', '德鲁伊变体：荒野变形改为5/8/11/15级可同时叠加的自然特征（灵活、水生、飞行、元素等），每个特征消耗一次荒野变形')
var('DruidNaturalFeatures', 'UA-13', DRUID, '荒野形态变体:自然特征', '德鲁伊变体：荒野变形改为叠加自然特征(灵活、水生、风/土/火/水元素、忍耐、飞行等)，5级1个、8级2个、11级3个、15级4个，每个耗1次荒野变形，持续每等级1分钟。'
    '(The_natural_features,_their_stacking_rules,_and_the_replacement_of_animal_Wild_Shape_are_not_modelled.)',
    '', g((f13, 5)), 'HunterDruid')
later('UA-13', f13, 'FORM', '自然特征是多段可选、可叠加、与荒野变形次数挂钩的特征系统（灵活 DEX +8/STR -4、水生 游泳 40、飞行 40、四元素 16 级等），一行 fork_form 表达不了；fork_form 行也不交付。此变体不取代荒野变形槽，标记而已。')

# ---------- 自选专长表（正面游荡者：战士奖励专长） ----------
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)] + ['%d %s' % (i, ' '.join(str(c) if str(c) != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
def w(name, text): open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='').write(text)
def us(s): return s.replace(' ', '_')

w('ow_pick_rog_ftr.2da', two_da(['FeatIndex'], [[x] for x in FIGHT]))

# ---------- 战斗术士的施法表 ----------
def read_tbl(path):
    L = [l for l in open(path, encoding='utf-8', errors='replace').read().splitlines() if l.strip()]
    for i, l in enumerate(L):
        if l.split() and l.split()[0] == 'Level':
            hdr = l.split(); rows = []
            for r in L[i + 1:]:
                t = r.split()
                if t and t[0].isdigit(): rows.append(t[1:])
            return hdr, rows
GH, GR = read_tbl(PRC + 'cls_spgn_sorc.2da')
KH, KR = read_tbl(BASE + 'cls_spkn_sorc.2da')
def sub1(v, lo):
    return str(max(lo, int(v) - 1)) if v.isdigit() else v
GR2 = [r[:2] + [sub1(x, 0) for x in r[2:]] for r in GR]      # Level NumSpellLevels SpellLevel0..9
KR2 = [r[:1] + [sub1(x, 1) for x in r[1:]] for r in KR]      # Level SpellLevel0..9
w('cls_spgn_csorc.2da', two_da(GH, GR2))
w('cls_spkn_csorc.2da', two_da(KH, KR2))

# ---------- 法术表 ----------
spl = []
for fid, lst, cl in ((f01h, T1, PAL), (f06a, B6, BARD), (f08d, U8, RANGER)):
    for s, lv in lst: spl.append([fid, cl, 1, s, lv, cl])
w('fork_spelllist.2da', two_da(['Feat', 'Class', 'MinLevel', 'Spell', 'SpellLevel', 'ToClass'], spl))
w('fork_feat_skill.2da', two_da(['Feat', 'Skill', 'Amount'], SKILL_ROWS))
w('fork_asf.2da', two_da(['Feat', 'MaxAC', 'Metal'], [[f28a, 3, 1]]))
missing = []
for tag, items in SPELL_MISS.items(): missing.append('%s缺：%s' % (tag, ', '.join('%s(%d环)' % (n, l) for n, l in items)))
w('missing.txt', NL.join(missing) + NL)
for tag, items in SPELL_MISS.items():
    later({'Tyranny': 'UA-01', 'BarbarianBard': 'UA-06', 'UrbanRanger': 'UA-08'}[tag], None, 'SPELLROW', '%s 的法术在 PRC spells.2da 查不到行号，没写进 fork_spelllist：%s。' % (tag, '、'.join(n for n, _ in items)))

# ---------- 槽 ----------
VS = [[RANGER, 'RAN_SK_URBAN', 'RAN_SK_URBAN', 'SKILL', '****', 1],
      [DRUID, 'DRU_COMPANION', 'DRU_COMPANION', 'FEAT', 199, 1], [DRUID, 'DRU_SPONT_SUMMON', 'DRU_SPONT_SUMMON', 'FEAT', 2372, 1], [DRUID, 'DRU_SK_AVENGER', 'DRU_SK_AVENGER', 'SKILL', '****', 1],
      [DRUID, 'DRU_ARM_LIGHT', 'DRU_ARM_LIGHT', 'PROF', 3, 1], [DRUID, 'DRU_ARM_MED', 'DRU_ARM_MED', 'PROF', 4, 1], [DRUID, 'DRU_SHIELD', 'DRU_SHIELD', 'FEAT', 32, 1]]
VS += [[DRUID, n, n, 'FEAT', f, lv] for n, (f, lv) in zip(WSN, WS)]
VS += [[BARB, 'BARB_GREATER_RAGE', 'BARB_GREATER_RAGE', 'FEAT', 329, 15]]
VS += [[FIGHTER, 'BONUS_%d' % n, 'BONUS_%d' % n, 'BONUSFEAT', '****', n] for n in FSLOTS if n not in (1, 2, 4, 8)]
VS += [[FIGHTER, 'FTR_SK_THUG', 'FTR_SK_THUG', 'SKILL', '****', 1], [SORC, 'SOR_CASTING', 'SOR_CASTING', 'CASTING', '****', 1], [SORC, 'SOR_SK_COMBAT', 'SOR_SK_COMBAT', 'SKILL', '****', 1],
       [MONK, 'MONK_STUN_FIST', 'MONK_STUN_FIST', 'FEAT', 39, 1], [MONK, 'MONK_DEF_ARROW', 'MONK_DEF_ARROW', 'FEAT', 8, 2], [MONK, 'MONK_IMP_TRIP', 'MONK_IMP_TRIP', 'FEAT', 2807, 6],
       [ROGUE, 'ROG_SK_WILD', 'ROG_SK_WILD', 'SKILL', '****', 1]]
VS += [[ROGUE, 'ROG_SNEAK_%d' % lv, 'ROG_SNEAK_%d' % lv, 'FEAT', f, lv] for f, lv in RSL]
w('fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), VS))

# ---------- 变体表、专长表、待补 ----------
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System Hd BabProg Align SkillAdd SkillDrop GainTable KnownTable PickTable PickGroup PickCount'.split()
rows = []
for v in V:
    rows.append([v['Label'], us(v['Name']), us(v['Desc']), v['Class'], v['Kind'], v['Replaces'] or '****', v['Gives'] or '****', '****', v['Excludes'] or '****', '****',
                 v.get('Hd', '****'), v.get('BabProg', '****'), v.get('Align', '****'), v.get('SkillAdd', '****'), v.get('SkillDrop', '****'),
                 v.get('GainTable', '****'), v.get('KnownTable', '****'), v.get('PickTable', '****'), v.get('PickGroup', '****'), v.get('PickCount', '****')])
w('fork_variant.2da', two_da(HDR, rows))
w('feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % f for f in FEATS))
w('待補.tsv', 'ID\tFeat\tNeedKind\tDescription\r\n' + ''.join('\t'.join(x) + '\r\n' for x in LATER))

# ---------- 校验 ----------
assert FEATS[-1][0] <= 28969, FEATS[-1][0]
labs = [v['Label'] for v in V]; assert len(labs) == len(set(labs))
merged = [l.split()[1] for l in open(os.path.join(HERE, 'g11_variants', 'merged', 'fork_variant.2da'), encoding='utf-8').read().splitlines()[3:] if l.strip()]
for lb in labs: assert lb not in merged, lb
allv = set(labs) | set(merged)
fn = {f[0] for f in FEATS}
for v in V:
    for x in v['Excludes'].split(';'):
        if x: assert x in allv, (v['Label'], x)
    for x in v['Gives'].split(';'):
        if x:
            fid = int(x.split('@')[0]); assert fid in fn or fid < 5000, (v['Label'], x)
vs_have = set()
for l in open(os.path.join(HERE, 'g11_variants', 'merged', 'fork_vslot.2da'), encoding='utf-8').read().splitlines()[3:]:
    t = l.split()
    if len(t) > 2: vs_have.add((t[1], t[2]))
vs_have |= {(str(r[0]), r[1]) for r in VS}
for v in V:
    for s in v['Replaces'].split(';'):
        if s: assert (v['Class'], s) in vs_have, (v['Label'], s)
for fid in (f01h, f06a, f08d, f28a): assert fid in fn
print(len(V), 'variants', len(FEATS), 'feats', FEATS[0][0], '-', FEATS[-1][0], 'later', len(LATER), 'spell rows', len(spl), 'fighter pick', len(FIGHT))
for m in missing: print(m)
