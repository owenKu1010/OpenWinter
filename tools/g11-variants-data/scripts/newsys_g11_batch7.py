"""G11 第 7 批手写变体：CC 完美斗士、CW 完美战力、CM 完美巫师、DotU 幽域卓尔、DrM 龙之魔力。
原文：参考资料/3R扩展大不全v2.52/txt/ 下各书的 职业变体.txt／变体职业特性..txt／替代职业特性.txt／职业特性.txt（逐条读过）。
专长编号 29050–29099（只用该区间）。输出到 g11_variants/manual7/。
python -X utf8 -I -B newsys_g11_batch7.py"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'g11_variants', 'manual7')
os.makedirs(OUT, exist_ok=True)
FIRST, LAST = 29050, 29099

# ---------------------------------------------------------------- 专长（key: 英文, 中文, 前提说明, Kind）
F = [
    # CC 灵魂图腾（1 级）
    ('st_eagle', 'Spiritual Totem: Eagle (Su)', '灵魂图腾：鹰(Su)', 'CC 完美斗士野蛮人 1 级：搜索与侦察 +4', 'SKILL'),
    ('st_fox', 'Spiritual Totem: Fox (Su)', '灵魂图腾：狐(Su)', 'CC 完美斗士野蛮人 1 级：躲藏与潜行 +4', 'SKILL'),
    ('st_lion', 'Spiritual Totem: Lion (Su)', '灵魂图腾：狮(Su)', 'CC 完美斗士野蛮人 1 级：猛扑', 'MARKER'),
    ('st_wolf', 'Spiritual Totem: Wolf (Su)', '灵魂图腾：狼(Su)', 'CC 完美斗士野蛮人 1 级：夹击敌人时命中 +2', 'MARKER'),
    # CC 图腾显现（7 级）
    ('tm_bear', 'Totem Manifestation: Bear (Su)', '图腾显现：熊(Su)', 'CC 完美斗士野蛮人 7 级：每野蛮人等级 +1 生命', 'HP'),
    ('tm_eagle', 'Totem Manifestation: Eagle (Su)', '图腾显现：鹰(Su)', 'CC 完美斗士野蛮人 7 级：搜索与侦察加值增长', 'MARKER'),
    ('tm_fox', 'Totem Manifestation: Fox (Su)', '图腾显现：狐(Su)', 'CC 完美斗士野蛮人 7 级：闪避加值 AC +1，10/13/16/19 级各再 +1', 'GRANT'),
    ('tm_lion', 'Totem Manifestation: Lion (Su)', '图腾显现：狮(Su)', 'CC 完美斗士野蛮人 7 级：咆哮使 30 尺内生物颤栗', 'MARKER'),
    ('tm_wolf', 'Totem Manifestation: Wolf (Su)', '图腾显现：狼(Su)', 'CC 完美斗士野蛮人 7 级：追踪专长与生存 +2 神圣加值', 'MARKER'),
    ('spirit_world', 'View the Spirit World (Su)', '看见灵魂世界(Su)', 'CC 完美斗士野蛮人 5 级：每日 1 次窥视灵魂世界（等于野蛮人等级一半轮）', 'MARKER'),
    ('hymn_heal', 'Healing Hymn (Sp)', '治愈赞歌(Sp)', 'CC 完美斗士吟游诗人 1 级：表演 3 级；盟友医疗法术治疗量加值', 'MARKER'),
    ('hymn_fort', 'Hymn of Fortification (Sp)', '壁垒赞歌(Sp)', 'CC 完美斗士吟游诗人 3 级：表演（歌唱或演讲）6 级；防护邪恶式保护', 'MARKER'),
    ('pool_heal', 'Pool of Healing (Sp)', '医疗之池(Sp)', 'CC 完美斗士牧师 7 级：每日 5x(1+神术施法等级) 点治疗池，用法同圣疗', 'MARKER'),
    ('armor_god', 'Armor of God (Su)', '神之铠甲(Su)', 'CC 完美斗士战士 8 级起偶数级：基础意志豁免换 AC', 'MARKER'),
    ('resolute', 'Resolute (Su)', '坚定(Su)', 'CC 完美斗士战士偶数级：基础攻击减半换意志豁免', 'MARKER'),
    ('holy_warrior', 'Holy Warrior', '神圣战士', 'CC 完美斗士圣武士 1 级：4/8/11/14 级从清单选奖励专长，不能再用魔法物品', 'MARKER'),
    ('underdark_knight', 'Underdark Knight', '地底骑士', 'CC 完美斗士圣武士 5 级：速度 +10 尺；7 级刺石术；12 级土行；15 级任意门', 'SPEED'),
    ('champion_wild', 'Champion of the Wild', '荒野好手', 'CC 完美斗士游侠 1 级：4/8/11/14 级从清单选奖励专长，不能再用魔法物品', 'MARKER'),
    ('spirit_conn', 'Spiritual Connection (Sp)', '智灵连结(Sp)', 'CC 完美斗士游侠 1 级：每日 3 次动物交谈与植物交谈', 'MARKER'),
    ('spirit_guide', 'Spirit Guide', '智灵引导', 'CC 完美斗士游侠 4 级：精魂向导；自然环境中相关检定神圣加值，每日 1 次问道自然', 'MARKER'),
    ('deaths_ruin', "Death's Ruin (Su)", '死亡崩坏(Su)', 'CC 完美斗士游荡者 3 级：可偷袭不死生物（偷袭骰减半）', 'MARKER'),
    ('friend_evasion', "Friend's Evasion", '友伴之反射闪避', 'CC 完美斗士游荡者 10/13/16/19 级：邻近同伴获得反射闪避', 'MARKER'),
    ('holy_stalker', 'Holy Stalker (Su)', '神圣潜行者(Su)', 'CC 完美斗士非邪恶游荡者 10/13/16/19 级：偷袭不死生物改造成正能量伤害', 'MARKER'),
    ('domain_access', 'Domain Access', '领域使用', 'CC 完美斗士术士 5 级：牧师领域神授能力，每环每日一次领域法术', 'MARKER'),
    ('spont_div', 'Spontaneous Divination', '自发预言', 'CC 完美斗士法师 5/10/15/20 级：法术位转预言系法术', 'MARKER'),
    # CW
    ('var_paladin', 'Variant Paladin (No Spellcasting)', '变体圣武士（无施法）', 'CW 完美战力圣武士：6 级祝福武器、11 级神圣力量、13 级护理坐骑、16 级圣剑术', 'MARKER'),
    ('var_ranger', 'Variant Ranger (No Spellcasting)', '变体游侠（无施法）', 'CW 完美战力游侠：6 级健步如飞、11 级自然祝福、13 级医疗之触、16 级自由行动', 'MARKER'),
    # CM
    ('spell_sense', 'Spell Sense (Ex)', '法术感知(Ex)', 'CM 完美巫师野蛮人或游荡者 3 级，奥秘知识 1 级：对法术闪避 AC +1，每 3 级再 +1', 'MARKER'),
    ('div_counter', 'Divine Counterspell (Su)', '神圣反咒(Su)', 'CM 完美巫师牧师 1 级或圣武士 4 级，奥秘知识 1 级：每日 1+魅力调整值次以意志反制法术', 'MARKER'),
    ('div_magician', 'Divine Magician', '神圣术者', 'CM 完美巫师牧师 1 级，奥秘知识 1 级：只选一个领域，每环加一个法师法术（防护、预言、死灵）', 'MARKER'),
    ('elem_comp', 'Elemental Companion', '元素伙伴', 'CM 完美巫师德鲁伊 1 级，知识（位面）1 级与元素语：以小型元素代替动物伙伴', 'MARKER'),
    ('armored_mage', 'Armored Mage', '着甲法师', 'CM 完美巫师战士 1 级，奥秘知识 1 级：穿轻甲轻盾时无视所选奥术职业的奥术失败率', 'MARKER'),
    ('soulwarp', 'Soulwarp Strike (Su)', '扭魂打击(Su)', 'CM 完美巫师武僧 1 级，奥秘知识 1 级：每日武僧等级次，徒手攻击使目标反胃', 'MARKER'),
    ('spell_reflect', 'Spell Reflection (Su)', '法术反射(Su)', 'CM 完美巫师武僧／盗贼 2 级、斥候 5 级、游侠 9 级，奥秘知识 1 级：每日 1+敏捷调整值次反弹法术', 'MARKER'),
    ('curse_breaker', 'Curse Breaker (Sp)', '诅咒破除者(Sp)', 'CM 完美巫师圣武士 6 级，奥秘知识 1 级：每周移除诅咒，12 级起破除结界', 'MARKER'),
    ('arcane_hunter', 'Arcane Hunter', '奥法猎人', 'CM 完美巫师游侠 1 级，奥秘知识 1 级：1 级宿敌为奥术施法者与邪术使用者', 'MARKER'),
    ('stalwart', 'Stalwart Sorcerer', '健壮术士', 'CM 完美巫师术士 1 级，奥秘知识 1 级：每术士等级 +2 生命', 'HP'),
    ('focused_spec', 'Focused Specialist', '专攻专精法师', 'CM 完美巫师专精法师 1 级：每环多准备两个专精学派法术', 'MARKER'),
    # DotU
    ('poison_use', 'Poison Use', '用毒', '幽域卓尔诗人或游荡者 1 级：受过用毒训练，淬毒不会毒到自己', 'MARKER'),
    ('master_spiders', 'Master of Spiders', '蜘蛛大师', '幽域卓尔牧师 1 级：斥喝或命令虫类', 'TURN'),
    ('spider_shape', 'Spider Shape', '蜘蛛形态', '幽域卓尔德鲁伊 5 级：野性变身为变种蜘蛛', 'MARKER'),
    ('sense_prey', 'Sense Prey (Su)', '感知之祷(Su)', '幽域天佑者 5 级：每日 3 次颤动感知', 'MARKER'),
    ('hit_run', 'Hit-and-Run Tactics', '麻雀战术', '幽域卓尔战士 1 级：先攻 +2，对措手不及的目标伤害加敏捷', 'GRANT'),
    ('drow_wizard', 'Drow Specialization', '卓尔专精', '幽域卓尔法师 1 级：专精混乱、胁迫、黑暗、邪恶、恐惧', 'MARKER'),
    # DrM
    ('dragon_aspect', 'Aspect of the Dragon', '龙之仪态', '龙之魔力德鲁伊 5 级：分部位变为龙的样子', 'MARKER'),
    ('draconic_fist', 'Draconic Fist', '龙拳', '龙之魔力武僧 1 级：每日武僧等级次，徒手攻击加能量伤害', 'MARKER'),
    ('drakken_fam', 'Drakken Familiar', '龙化魔宠', '龙之魔力魔剑客 4 级／术士或法师 1 级：魔宠有龙的外表与喷吐', 'MARKER'),
    ('favored_dragon', 'Favored of Bahamut/Tiamat', '巴哈姆特／提亚马特的宠爱', '龙之魔力天佑者 3 级，献身于巴哈姆特或提亚马特', 'MARKER'),
    ('inspire_awe', 'Inspire Awe', '四面楚歌', '龙之魔力吟游诗人 1 级：表演使敌人战栗', 'MARKER'),
    ('phynxkin', 'Phynxkin Companion', '猫龙搭档', '龙之魔力德鲁伊 1 级／游侠 4 级：猫龙动物伙伴', 'MARKER'),
]
FID = {}
for i, f in enumerate(F):
    FID[f[0]] = FIRST + i
assert FIRST + len(F) - 1 <= LAST, ('专长编号用超出：', FIRST + len(F) - 1)
BEAR_GRAPPLE = 28830  # manual 里已有“图腾精通擒抱”（+4 擒抱），灵魂图腾：熊直接用它


def fid(k):
    return k if isinstance(k, int) else FID[k]


# ---------------------------------------------------------------- 新槽（fork_vslot；都是标记槽，只有 PROF／FEAT／BONUSFEAT 才真的拿掉专长）
SLOTS = [
    (0, 'FAST_MOVEMENT', 'SPEED', '****', '1'),
    (0, 'TRAP_SENSE', 'SCRIPT', '****', '3'),
    (1, 'COUNTERSONG', 'SCRIPT', '****', '1'),
    (1, 'INSPIRE_COURAGE', 'SCRIPT', '****', '1'),
    (1, 'BARDIC_KNOWLEDGE', 'SCRIPT', '****', '1'),
    (1, 'INSPIRE_COMPETENCE', 'SCRIPT', '****', '3'),
    (2, 'CLERIC_DOMAINS', 'SCRIPT', '****', '1'),
    (3, 'ANIMAL_COMPANION', 'SCRIPT', '****', '1'),
    (3, 'WILD_EMPATHY', 'SCRIPT', '****', '1'),
    (3, 'WILD_SHAPE_ANIMAL', 'SCRIPT', '****', '5'),
    (5, 'MONK_BONUS_1', 'BONUSFEAT', '****', '1'),
    (5, 'EVASION', 'FEAT', '206', '2'),
    (6, 'CASTING', 'CASTING', '****', '4'),
    (6, 'SPECIAL_MOUNT', 'SCRIPT', '****', '5'),
    (6, 'REMOVE_DISEASE', 'SCRIPT', '****', '6'),
    (7, 'CASTING', 'CASTING', '****', '4'),
    (7, 'ANIMAL_COMPANION', 'SCRIPT', '****', '4'),
    (7, 'WILD_EMPATHY', 'SCRIPT', '****', '1'),
    (7, 'FAVORED_ENEMY_1', 'SCRIPT', '****', '1'),
    (7, 'EVASION', 'SCRIPT', '****', '9'),
    (8, 'TRAPFINDING', 'SCRIPT', '****', '1'),
    (8, 'TRAP_SENSE', 'SCRIPT', '****', '3'),
    (8, 'IMPROVED_EVASION', 'SCRIPT', '****', '10'),
    (8, 'CRIPPLING_STRIKE', 'SCRIPT', '****', '10'),
    (9, 'FAMILIAR', 'SCRIPT', '****', '1'),
    (10, 'FAMILIAR', 'SCRIPT', '****', '1'),
    (62, 'FAMILIAR', 'SCRIPT', '****', '4'),
    (63, 'EVASION', 'SCRIPT', '****', '5'),
    (225, 'RESIST_ELECTRICITY', 'SCRIPT', '****', '5'),
]

# ---------------------------------------------------------------- 变体
UA_TOTEMS = ['TotemApe', 'TotemBear', 'TotemDragon', 'TotemEagle', 'TotemHorse', 'TotemLion', 'TotemSerpent', 'TotemWolf', 'BoarTotemRage']
SPIRIT = ['SpiritTotemBear', 'SpiritTotemEagle', 'SpiritTotemFox', 'SpiritTotemLion', 'SpiritTotemWolf']
MANIF = ['TotemManifestBear', 'TotemManifestEagle', 'TotemManifestFox', 'TotemManifestLion', 'TotemManifestWolf']
DROW = '163;164'
ALL_ALIGN_NONEVIL = 'LG;NG;CG;LN;TN;CN'
V = []   # dict 行
MISS = []  # 待补：(行ID, 专长, NeedKind, 说明)


def sp(s):
    return s.replace(' ', '_')


def add(label, name, zh, tail, cls, replaces, gives, races='****', excludes=(), align='****'):
    desc = sp(zh) + ('_(' + sp(tail) + '_is_not_modelled.)' if tail else '')
    V.append(dict(Label=label, Name=sp(name), Desc=desc, Class=str(cls), Kind='ALT', Replaces=';'.join(replaces) or '****',
                  Gives=';'.join('%d@%d' % (fid(k), l) for k, l in gives), Races=races, Excludes=';'.join(excludes) or '****',
                  System='****', Align=align))


def miss(rid, feat, kind, text):
    MISS.append((rid, fid(feat), kind, text))


# ---- CC 完美斗士
tot = [('Bear', '熊', BEAR_GRAPPLE, '熊图腾：精通擒抱', ''), ('Eagle', '鹰', 'st_eagle', '鹰图腾：搜索与侦察 +4', ''),
       ('Fox', '狐', 'st_fox', '狐图腾：躲藏与潜行 +4', ''), ('Lion', '狮', 'st_lion', '狮图腾：猛扑', 'Pounce'),
       ('Wolf', '狼', 'st_wolf', '狼图腾：夹击敌人时命中 +2', 'The flanking attack bonus')]
for en, zh, feat, d, tail in tot:
    others = [x for x in SPIRIT if x != 'SpiritTotem' + en]
    add('SpiritTotem' + en, 'Spiritual_Totem:_' + en, '灵魂图腾：%s。野蛮人 1 级失去快速移动，获得%s。' % (zh, d), (tail + '_and_the_loss_of_Fast_Movement') if tail else 'The_loss_of_Fast_Movement', 0, ['FAST_MOVEMENT'],
        [(feat, 1)], excludes=others + UA_TOTEMS)

miss('CC#1', 'st_lion', 'SCRIPT', '猛扑(Pounce)：冲锋时可全力攻击，现有表无此效果，需脚本。')
miss('CC#1', 'st_wolf', 'SCRIPT', '夹击时命中 +2 是条件性加值（fork_feat_hit 只有武器类，没有夹击条件），需脚本。')

man = [('Bear', '熊', 'tm_bear', '每野蛮人等级额外 +1 生命', ''),
       ('Eagle', '鹰', 'tm_eagle', '搜索与侦察加值再增加，10/13/16/19 级各再 +1', 'The_increased_Search_and_Spot_bonus'),
       ('Fox', '狐', 'tm_fox', '闪避加值 AC +1，10/13/16/19 级各再 +1', ''),
       ('Lion', '狮', 'tm_lion', '咆哮：30 尺内生物意志豁免（DC 10+1/2 野蛮人等级+力量调整值），失败则颤栗；每日一次，10/13/16/19 级各多一次', 'The_roar'),
       ('Wolf', '狼', 'tm_wolf', '追踪专长，生存检定 +2 神圣加值', 'The_Track_feat_and_the_Survival_bonus')]
for en, zh, feat, d, tail in man:
    others = [x for x in MANIF if x != 'TotemManifest' + en] + [x for x in SPIRIT if x != 'SpiritTotem' + en]
    add('TotemManifest' + en, 'Totem_Manifestation:_' + en, '图腾显现：%s。野蛮人 7 级失去伤害减免，改得到：%s（须与灵魂图腾同一种）。' % (zh, d),
        tail, 0, ['DAMAGE_REDUCTION'], [(feat, 7)], excludes=others)
miss('CC#2', 'tm_eagle', 'SCRIPT', '搜索与侦察加值的数值（7 级起、之后 10/13/16/19 级各 +1）按等级成长，且原文没有给出 7 级初始数值，fork_feat_skill 是固定值，需脚本。')
miss('CC#2', 'tm_lion', 'SCRIPT', '咆哮（颤栗）：DC 随等级、每日次数随等级成长；fork_onhit 是击中后触发，咆哮是标准动作的范围效果，需脚本。')
miss('CC#2', 'tm_wolf', 'SCRIPT', '追踪专长（引擎 Track 行）与生存 +2 神圣加值：OpenWinter 技能表没有生存，需脚本或技能行确认。')
add('ViewSpiritWorld', 'View_the_Spirit_World', '看见灵魂世界：野蛮人 5 级失去精通直觉闪避。每日一次窥视灵魂世界等于野蛮人等级一半的轮数：60 尺黑暗视觉、可看见隐形生物、搜索与侦察 +2。迅捷动作，超自然能力。',
    'The_once-per-day_spirit_world_sight', 0, ['UNCANNY_DODGE2'], [('spirit_world', 5)])
miss('CC#3', 'spirit_world', 'SCRIPT', '每日一次、持续 野蛮人等级/2 轮的窥视灵魂世界（黑暗视觉、识破隐形、搜索与侦察 +2），需 UsesPerDay 与脚本。')
add('HealingHymn', 'Healing_Hymn', '治愈赞歌：吟游诗人 1 级失去迷魂曲。表演 3 级以上可演奏：盟友施展咒法(医疗)法术的治疗量加你每表演等级 +1 的神圣加值（邪恶则为亵渎）；休息前演奏 1 分钟可得 24 小时卧床休息的好处。类法术能力，耗一次吟唱次数。',
    'The_healing_bonus_and_rest_effect', 1, ['COUNTERSONG'], [('hymn_heal', 1)])
miss('CC#4', 'hymn_heal', 'SCRIPT', '治疗量加值（表演等级+1 且不超过法术上限）与休息恢复；取代的是 BardSongs 内建的迷魂曲，这里用标记槽 COUNTERSONG，需脚本。')
add('HymnOfFortification', 'Hymn_of_Fortification', '壁垒赞歌：吟游诗人 3 级失去提振技能。表演（歌唱或演讲）6 级以上，效果相当于防护邪恶，保护自己或 30 尺内盟友，专注至多 2 分钟。类法术能力，耗一次吟唱次数。',
    'The_protection_from_evil_effect', 1, ['INSPIRE_COMPETENCE'], [('hymn_fort', 3)])
miss('CC#5', 'hymn_fort', 'SCRIPT', '防护邪恶式光环（对象为自己或 30 尺内盟友，专注），提振技能是 BardSongs 内建选项，用标记槽 INSPIRE_COMPETENCE，需脚本。')
add('PoolOfHealing', 'Pool_of_Healing', '医疗之池：牧师 7 级永久失去一个四环法术格，每日可治疗 5x(1+神术施法等级) 点生命，用法同圣武士的圣疗。类法术能力。',
    'The_healing_pool_and_the_lost_4th-level_slot', 2, [], [('pool_heal', 7)])
miss('CC#6', 'pool_heal', 'SCRIPT', '医疗之池（类圣疗的治疗池）与失去的一个四环法术位；没有减法术位的表，需脚本与 fork_extraslot 的负值支持。')
add('ArmorOfGod', 'Armor_of_God', '神之铠甲：战士 8 级起偶数级失去奖励专长。直觉动作：基础意志豁免降为 +0，其加值换成防护等级加值，持续到下一轮开始前。超自然能力。',
    'The_Will_save_to_AC_swap', 4, ['BONUS_8'], [('armor_god', 8)])
miss('CC#8', 'armor_god', 'SCRIPT', '直觉动作把基础意志豁免换成 AC 加值，需脚本（fork_feat_grant 是常驻加值，不是切换）。')
add('Resolute', 'Resolute', '坚定：战士偶数级失去奖励专长。直觉动作：基础攻击加值减半，减去的数值加到意志豁免上，持续到下一轮开始前。超自然能力。',
    'The_BAB_to_Will_save_swap', 4, ['BONUS_2'], [('resolute', 2)])
miss('CC#9', 'resolute', 'SCRIPT', '直觉动作把一半基础攻击换成意志豁免加值，需脚本。')
add('HolyWarrior', 'Holy_Warrior', '神圣战士：圣武士 1 级失去施法能力，4/8/11/14 级获得奖励专长，从清单中选（任何神圣专长、顺势斩、额外打击、额外驱散、精通顺势斩、精通打击、骑乘战斗、骑乘射击、猛力打击、快速骑乘攻击、技能专精(骑术)、奋力冲刺、践踏）。选择后不能再使用卷轴、魔杖等魔法物品。',
    'The_bonus_feat_list_and_the_magic_item_ban', 6, ['CASTING'], [('holy_warrior', 4)])
miss('CC#12', 'holy_warrior', 'PickTable', '4/8/11/14 级自选专长需 PickTable 清单（先查 feat.2da 的行号，“神圣专长”没有统一标记）与禁用魔法物品的新限制。')
add('UnderdarkKnight', 'Underdark_Knight', '地底骑士：圣武士 5 级失去特殊坐骑。5 级基础速度 +10 尺；平衡、攀爬、跳跃 +2；地底有昏暗视觉。7 级每日一次刺石术，12 级获得土行，15 级每五个圣武士等级一次任意门（施法者等级同圣武士等级）。',
    'The_Balance/Climb/Jump_bonus,_underground_low-light_vision,_stone_shape,_earth_glide_and_dimension_door', 6, ['SPECIAL_MOUNT'], [('underdark_knight', 5)])
miss('CC#13', 'underdark_knight', 'SCRIPT', '7 级刺石术每日 1 次、12 级土行、15 级任意门（每 5 级一次）、平衡/攀爬/跳跃 +2（OpenWinter 技能表没有这三项）、地底昏暗视觉；速度 +10 已用 fork_feat_gift。')
add('ChampionOfTheWild', 'Champion_of_the_Wild', '荒野好手：游侠 1 级失去施法能力，4/8/11/14 级获得奖励专长，从清单中选（盲战、寓守于攻、背后有眼、精通卸武、进阶宿敌、精通虚招、精通摔绊；弓箭流派与双武流派另有清单）。选择后不能再使用卷轴、魔杖等魔法物品。',
    'The_bonus_feat_lists_and_the_magic_item_ban', 7, ['CASTING'], [('champion_wild', 4)])
miss('CC#14', 'champion_wild', 'PickTable', '4/8/11/14 级自选专长需 PickTable 清单（通用七项＋弓箭流派／双武流派两份）与禁用魔法物品的新限制；清单需查 feat.2da 行号。')
add('SpiritualConnection', 'Spiritual_Connection', '智灵连结：游侠 1 级失去野性认同。每日三次可施展动物交谈与植物交谈，施法者等级等同游侠等级。',
    'The_daily_talk_spells', 7, ['WILD_EMPATHY'], [('spirit_conn', 1)])
miss('CC#15', 'spirit_conn', 'SCRIPT', '每日 3 次动物交谈／植物交谈（类法术），需 UsesPerDay 与法术行号。')
add('SpiritGuide', 'Spirit_Guide', '智灵引导：游侠 4 级取代动物伙伴，得到只在自然环境中有用的精魂向导；在驯养动物、知识(自然)、聆听、搜索、侦察、生存检定获得游侠等级四分之一的神圣加值；每日一次问道自然（施法者等级为游侠等级四分之一）。',
    'The_guide_skill_bonuses_and_the_daily_Augury-like_spell', 7, ['ANIMAL_COMPANION'], [('spirit_guide', 4)])
miss('CC#16', 'spirit_guide', 'SCRIPT', '精魂向导：只在自然环境才有效的技能神圣加值（条件性）、每日一次问道自然；动物伙伴替换用标记槽 ANIMAL_COMPANION。')
add('DeathsRuin', "Death's_Ruin", '死亡崩坏：游荡者 3 级失去陷阱感知及其后续优势（不是寻找陷阱）。可对不死生物偷袭，但偷袭骰数减半（向下取整）。超自然能力。',
    'Sneak_attack_against_undead_at_half_dice', 8, ['TRAP_SENSE'], [('deaths_ruin', 3)])
miss('CC#18', 'deaths_ruin', 'fork_sneak', '只对不死生物生效的偷袭并减半骰数：fork_sneak 的 DiceDiv 对所有目标一律生效，写进去会让对所有敌人的偷袭都减半，故不写；需要“只对 Immune 种族减半”的条件。')
add('FriendsEvasion', "Friend's_Evasion", '友伴之反射闪避：游荡者 10/13/16/19 级之一失去精通反射闪避，邻近的所有同伴都获得反射闪避。特异能力。',
    'Sharing_Evasion_with_adjacent_allies', 8, ['IMPROVED_EVASION'], [('friend_evasion', 10)])
miss('CC#19', 'friend_evasion', 'SCRIPT', '邻近同伴得到反射闪避（光环式）；原文可选 10/13/16/19 级，这里 Gives 取 10 级。fork_familiar.Who=BOTH 语义不符，需脚本。')
add('HolyStalker', 'Holy_Stalker', '神圣潜行者：非邪恶游荡者 10/13/16/19 级之一失去削弱攻击。符合偷袭条件时攻击不死生物，每个偷袭骰改对其造成两点正能量伤害；依然不能偷袭不死生物。超自然能力。',
    'The_positive_energy_damage_against_undead', 8, ['CRIPPLING_STRIKE'], [('holy_stalker', 10)], align=ALL_ALIGN_NONEVIL)
miss('CC#20', 'holy_stalker', 'fork_sneak', '只在对不死生物时把偷袭改成每骰 2 点正能量伤害：fork_sneak 的 Energy 对所有目标生效，条件性，不写。原文可选 10/13/16/19 级，Gives 取 10 级。')
add('DomainAccess', 'Domain_Access', '领域使用：术士 5 级无法学得一个新的 1 环与一个新的 2 环法术。选一个牧师领域（须是所信神的领域），获得该领域神授能力，每个法术等级每天一次能施展该领域法术；之后每个能施展的法术等级少一个已知法术。',
    'The_domain_granted_power,_the_daily_domain_spells_and_the_known-spell_loss', 9, [], [('domain_access', 5)])
miss('CC#22', 'domain_access', 'SCRIPT', '领域选择、神授能力、每环一次领域法术与已知法术扣减；术士没有领域位，需脚本（可参考 fork_variant 的 Domain／DomainSlot 栏，但这里是自发施法者）。')
add('SpontaneousDivination', 'Spontaneous_Divination', '自发预言：法师 5/10/15/20 级之一失去一个奖励专长。可将法术位转化为同级或更低级的法师/术士法术列表上的预言系法术。',
    'The_conversion_of_spell_slots_into_divination_spells', 10, ['BONUS_5'], [('spont_div', 5)])
miss('CC#24', 'spont_div', 'fork_spont', '预言系法术转换需要 fork_spont 列出所有同级或较低的预言系法师法术（按 spells.2da 行号逐条写 To），本批未列；原文可选 5/10/15/20 级，Gives 取 5 级。')

# ---- CW 完美战力
add('VariantPaladin', 'Variant_Paladin', '变体圣武士（无施法）：不能施展神术。6 级祝福武器（近战武器视为善良）；11 级神圣力量（每日一次，力量、感知或魅力 +4，1 分钟/等级）；13 级护理坐骑（圣疗可医治坐骑并结束不利状态）；16 级每日一次圣剑术（施法者等级为等级一半）。',
    'Blessed_Weapon,_Divine_Might,_Tend_Mount_and_Holy_Sword', 6, ['CASTING'], [('var_paladin', 6)])
miss('CW#25', 'var_paladin', 'SCRIPT', '祝福武器、神圣力量、护理坐骑、圣剑术共四项，标记专长只在 6 级给一个；每项需各自脚本与 UsesPerDay。')
add('VariantRanger', 'Variant_Ranger', '变体游侠（无施法）：不能施展神术。6 级健步如飞（基础陆地速度 +10 尺，仅限未穿甲、轻甲、中甲且非重载）；11 级自然祝福（每日一次，体质、敏捷或感知 +4，1 分钟/等级）；13 级医疗之触（每日一次中和毒素或移除疾病）；16 级每日一次自由行动。',
    'Fleet_of_Foot,_Nature_Blessing,_Healing_Touch_and_Freedom_of_Movement', 7, ['CASTING'], [('var_ranger', 6)])
miss('CW#26', 'var_ranger', 'SCRIPT', '健步如飞（速度 +10，带穿甲与载重条件）、自然祝福、医疗之触、自由行动共四项，标记专长只在 6 级给一个；需各自脚本。')

# ---- CM 完美巫师（限制：知识(奥秘) 1 级，各变体共通）
add('SpellSenseBarbarian', 'Spell_Sense_(Barbarian)', '法术感知：野蛮人 3 级失去陷阱感知。面对法术或法术型能力时闪避 AC +1，每三级再多 +1（6 级 +2、9 级 +3，18 级 +6）。特异能力。需知识（奥秘）1 级。',
    'The_Dodge_AC_bonus_against_spells', 0, ['TRAP_SENSE'], [('spell_sense', 3)])
add('SpellSenseRogue', 'Spell_Sense_(Rogue)', '法术感知：游荡者 3 级失去陷阱感知。面对法术或法术型能力时闪避 AC +1，每三级再多 +1（6 级 +2、9 级 +3，18 级 +6）。特异能力。需知识（奥秘）1 级。',
    'The_Dodge_AC_bonus_against_spells', 8, ['TRAP_SENSE'], [('spell_sense', 3)])
miss('CM#27', 'spell_sense', 'SCRIPT', '只对法术与法术型能力的闪避 AC（成长）：fork_spellac 只管接触攻击法术，其它法术不涉及 AC，条件性，不写。')
add('DivineCounterspellCleric', 'Divine_Counterspell_(Cleric)', '神圣反咒：牧师 1 级失去驱散或斥喝不死生物。用意志反制其他施法者的魔法，如同解除魔法，以牧师等级代替施法者等级；每日 1+魅力调整值次；有奥秘知识 5 级以上者反制检定 +2。超自然能力。需知识（奥秘）1 级。',
    'The_counterspelling_ability', 2, ['TURN_UNDEAD'], [('div_counter', 1)])
add('DivineCounterspellPaladin', 'Divine_Counterspell_(Paladin)', '神圣反咒：圣武士 4 级失去驱散或斥喝不死生物。用意志反制其他施法者的魔法，如同解除魔法，以有效牧师等级代替施法者等级；每日 1+魅力调整值次；有奥秘知识 5 级以上者反制检定 +2。超自然能力。需知识（奥秘）1 级。',
    'The_counterspelling_ability', 6, ['TURN_UNDEAD'], [('div_counter', 4)])
miss('CM#29', 'div_counter', 'SCRIPT', '以意志反制施法（解除魔法式反制检定，每日 1+魅力调整值次，知识(奥秘) 5 级 +2），需脚本与 UsesPerDay。')
add('DivineMagician', 'Divine_Magician', '神圣术者：牧师 1 级只能选一个领域（失去原先两个领域之一）。每当获得新的牧师法术环时，从法师/术士法术列表选一个防护系、预言系或死灵系法术加入牧师法术列表。需知识（奥秘）1 级。',
    'The_single_domain_limit_and_the_added_wizard_spells', 2, ['CLERIC_DOMAINS'], [('div_magician', 1)])
miss('CM#30', 'div_magician', 'fork_spelllist', '每个新法术环选一个法师/术士的防护、预言或死灵法术加入牧师表：fork_spelllist 是固定法术行，无升级时自选，需 PickTable 式选择；领域数减一的限制也需脚本。')
add('ElementalCompanion', 'Elemental_Companion', '元素伙伴：德鲁伊 1 级失去动物伙伴与野性认同，得到小型元素（风、土、水、火之一）作为伙伴；须会说对应语言（水族、风族、火族或土族语），需知识（位面）1 级。4 级变中型元素；10 级可变大型元素，或仍为中型但获得 +2 HD、+2 力量、+2 体质、伤害减免 5/—；16 级可变超大型元素，或仍保持现状但 +4 HD、+4 力量、+4 体质、伤害减免 5/—（叠加，伤害减免不叠加）。',
    'The_elemental_companion_and_its_progression', 3, ['ANIMAL_COMPANION', 'WILD_EMPATHY'], [('elem_comp', 1)])
miss('CM#31', 'elem_comp', 'fork_companion', '元素伙伴：fork_companion 动物伙伴表没有元素行（需风、土、水、火各 小/中/大/超大 共 16 行，数据见 g11_variants/元素夥伴/元素夥伴-數據.md），且 10/16 级的“变大一档或加 HD／属性／DR”是选项；有了表才能写 CompanionRow／CompanionList。当前只有标记。')
add('ArmoredMage', 'Armored_Mage', '着甲法师：战士 1 级失去中甲与重甲熟练。选择一个奥术施法职业，穿轻甲轻盾时无视该职业的奥术失败率，且只对法术等级不超过战士等级+1 的法术有效。需知识（奥秘）1 级。',
    'The_arcane_spell_failure_exemption', 4, ['MEDIUM_ARMOR', 'HEAVY_ARMOR'], [('armored_mage', 1)])
miss('CM#32', 'armored_mage', 'fork_asf', '无视所选奥术职业在轻甲轻盾时的奥术失败率，限法术等级 ≤ 战士等级+1：fork_asf 的列待核对，且需选职业，需脚本。')
add('SoulwarpStrike', 'Soulwarp_Strike', '扭魂打击：武僧 1 级失去 1 级额外专长。攻击前声明，徒手攻击使活的生物反胃一轮（强韧豁免成功则只恶心一轮），豁免 DC 10+1/2 角色等级+感知调整值；每日次数等于武僧等级，每轮至多一次；对免疫死灵效果的生物无效。超自然能力。需知识（奥秘）1 级。',
    'The_nauseating_strike', 5, ['MONK_BONUS_1'], [('soulwarp', 1)])
miss('CM#33', 'soulwarp', 'fork_onhit', '扭魂打击：fork_onhit 可挂 NAUSEATED，但需“攻击前声明、每日次数＝武僧等级、每轮一次”，不是每击无条件，也无豁免成功则恶心的二段效果；DC 随角色等级与感知变化，故不写。')
SR_NOTE = '法术反射：能闪避法术并还击。对方用法术或类法术能力针对你却失手时，可用直觉动作将其弹回，用施法者原先的攻击检定加值再检定是否命中施法者；只对需要攻击检定的法术有效，多次攻击检定（如灼热射线）可弹回所有未命中的。每日 1+敏捷调整值次。需知识（奥秘）1 级。'
for lab, nm, cls, slot, lvl, who in (('SpellReflectionMonk', 'Monk', 5, 'EVASION', 2, '武僧 2 级失去反射闪避。'), ('SpellReflectionRanger', 'Ranger', 7, 'EVASION', 9, '游侠 9 级失去反射闪避。'),
                                     ('SpellReflectionRogue', 'Rogue', 8, 'EVASION', 2, '游荡者 2 级失去反射闪避。'), ('SpellReflectionScout', 'Scout', 63, 'EVASION', 5, '斥候 5 级失去反射闪避。')):
    add(lab, 'Spell_Reflection_(%s)' % nm, who + SR_NOTE, 'The_spell_reflection_and_regaining_Evasion_with_Improved_Evasion', cls, [slot], [('spell_reflect', lvl)])
miss('CM#34', 'spell_reflect', 'SCRIPT', '反弹法术（需拦截针对自己的攻击检定类法术并重掷），每日 1+敏捷调整值次，需脚本；之后获得精通反射闪避时改为获得反射闪避也未做。游侠的槽 EVASION（9 级）与斥候（5 级）是标记槽。')
add('CurseBreaker', 'Curse_Breaker', '诅咒破除者：圣武士 6 级失去移除疾病及之后所有相关强化。6 级获得移除诅咒，每周一次，之后每三级每周多一次（9 级 2 次、12 级 3 次）；12 级起可消耗两次每周使用次数产生破除结界效果（类法术能力）。需知识（奥秘）1 级。',
    'The_weekly_Remove_Curse_and_Break_Enchantment', 6, ['REMOVE_DISEASE'], [('curse_breaker', 6)])
miss('CM#35', 'curse_breaker', 'SCRIPT', '每周次数（不是每日）的移除诅咒与破除结界，需 UsesPerWeek 机制与法术行号。')
add('ArcaneHunter', 'Arcane_Hunter', '奥法猎人：游侠 1 级没有宿敌，之后如常选择，改得到宿敌（奥术师）：将奥术施法者和邪术使用者视为宿敌，但不包括有其他类法术能力的生物。需知识（奥秘）1 级。',
    'The_arcane_caster_favored_enemy', 7, ['FAVORED_ENEMY_1'], [('arcane_hunter', 1)])
miss('CM#36', 'arcane_hunter', 'fork_foe', '宿敌是“奥术施法者与邪术使用者”，不是 racialtypes 的种族，FoeTypes／FoeBoost 无法表达，需脚本判定。')
add('StalwartSorcerer', 'Stalwart_Sorcerer', '健壮术士：术士 1 级最高环可知法术数量减 1（至少为 1），每术士等级额外 +2 生命。另得到一件所选近战军用武器及其武器擅长与武器专攻。需知识（奥秘）1 级。',
    'The_known_spell_penalty_and_the_weapon_feats', 9, [], [('stalwart', 1)])
miss('CM#37', 'stalwart', 'SCRIPT', '武器擅长与武器专攻需选一件近战军用武器（选择类，可用 PickTable／PickFree），最高环少一个已知法术需脚本；+2 生命/术士等级已用 fork_feat_hp。')
add('FocusedSpecialist', 'Focused_Specialist', '专攻专精法师：专精法师 1 级每环失去一个法术位，并多选一门对立学派（不能是预言系）；每环每天可多准备两个专精学派法术（与专精法师本来的一个额外法术叠加），对非法师职业无效。',
    'The_extra_specialist_spells_and_the_extra_opposition_school', 10, [], [('focused_spec', 1)])
miss('CM#38', 'focused_spec', 'SCRIPT', '每环 -1 法术位、多一门禁止学派、专精学派每环多 2 个准备位（fork_extraslot 无负数与学派限制），需脚本。')

# ---- DotU 幽域卓尔（Races＝卓尔男女）
add('DrowBardDeadlyKnowledge', 'Drow_Bard:_Deadly_Knowledge', '致死学识：卓尔吟游诗人 1 级不获得诗人知识，且每日吟游音乐次数比其他诗人少一次（至少一次）。受过用毒训练，对武器淬毒时不会毒到自己。',
    'The_poison_use_training_and_the_one_fewer_daily_music_use', 1, ['BARDIC_KNOWLEDGE'], [('poison_use', 1)], races=DROW)
add('DrowRoguePoisonUse', 'Drow_Rogue:_Poison_Use', '用毒：卓尔游荡者 1 级不获得寻找陷阱能力。受过用毒训练，对武器淬毒时不会毒到自己。',
    'The_poison_use_training', 8, ['TRAPFINDING'], [('poison_use', 1)], races=DROW)
miss('DotU#118,123', 'poison_use', 'SCRIPT', '用毒训练（淬毒不会毒到自己）：引擎没有淬毒自伤判定；诗人版另有“每日吟游音乐少一次”也未做。')
add('DrowClericMasterOfSpiders', 'Drow_Cleric:_Master_of_Spiders', '蜘蛛大师：卓尔牧师 1 级不获得驱散和斥喝不死生物。可如邪恶牧师斥喝或命令不死生物一般，斥喝或命令虫类；命令蜘蛛时有效驱散等级 +4；可代替驱散或斥喝不死生物来满足神力专长的前提。',
    'The_+4_turning_level_against_spiders_and_the_feat_prerequisite_substitution', 2, ['TURN_UNDEAD'], [('master_spiders', 1)], races=DROW)
miss('DotU#119', 'master_spiders', 'SCRIPT', '对蜘蛛有效驱散等级 +4（只对蜘蛛），以及代替驱散不死生物满足神力专长前提；虫类已用 fork_turnkind（Race 25 虫类，取代不死）。')
add('DrowDruidSpiderShape', 'Drow_Druid:_Spider_Shape', '蜘蛛形态：卓尔德鲁伊 5 级不获得变形成动物的野性变身。5 级起可变成小型或中型变种蜘蛛，8 级大型，11 级超小型，15 级超大型；其他方面同野性变身，仍有心智，不影响植物与元素变身。（艾伯伦设定可改为变种蝎子。）',
    'The_spider_forms', 3, ['WILD_SHAPE_ANIMAL'], [('spider_shape', 5)], races=DROW)
miss('DotU#120', 'spider_shape', 'fork_form', '变种蜘蛛（小/中/大/超小/超大）变身形态：fork_form 表不交付（占位），需变身形态与外观；艾伯伦版可换成蝎子。')
add('FavouredSoulSensePrey', 'Favoured_Soul:_Sense_Prey', '感知之祷：天佑者 5 级不获得 5、10、15 级的闪电抗力。每日三次，标准动作获得 5 尺颤动感知，持续 1 轮/职业等级；10 级扩大至 20 尺，15 级至 30 尺。超自然能力。',
    'The_tremorsense_and_the_loss_of_electricity_resistance', 225, ['RESIST_ELECTRICITY'], [('sense_prey', 5)])
miss('DotU#121', 'sense_prey', 'fork_resist', '颤动感知（5/20/30 尺随等级）与每日三次，需脚本；闪电抗力 5/10/15 的“拿掉”用标记槽 RESIST_ELECTRICITY，没有引擎效果。')
add('DrowFighterHitAndRun', 'Drow_Fighter:_Hit-and-Run_Tactics', '麻雀战术：卓尔战士 1 级放弃重甲与塔盾擅长（即使从其他职业获得）。先攻检定 +2；攻击措手不及的 30 尺内对手时，可将敏捷加值作为表现加值加到伤害上。',
    'The_Dexterity_damage_bonus_against_flat-footed_foes_and_the_loss_of_tower_shield_proficiency', 4, ['HEAVY_ARMOR'], [('hit_run', 1)], races=DROW)
miss('DotU#122', 'hit_run', 'SCRIPT', '对措手不及的 30 尺内目标伤害加敏捷（条件性）与塔盾擅长（SHIELD 槽只管盾牌擅长）；先攻 +2 已用 fork_feat_grant。')
add('DrowWizardSpecialization', 'Drow_Wizard:_Drow_Specialization', '卓尔专精：卓尔法师 1 级不能做学派专精法师，须选一个禁止学派（不能是预言系）；被视为专精法师，专精的不是某一学派，而是属于混乱、胁迫、黑暗、邪恶、恐惧学派和/或描述符的法术。',
    'The_descriptor-based_specialization_and_the_prohibited_school', 10, [], [('drow_wizard', 1)], races=DROW)
miss('DotU#126', 'drow_wizard', 'fork_magic', '按描述符（混乱、胁迫、黑暗、邪恶、恐惧）的专精：专精法师的额外位、禁止学派需脚本；fork_magic 的 DC／DURATION 只给 DC 与持续时间加值，不是专精位。')

# ---- DrM 龙之魔力
add('DragonAspect', 'Aspect_of_the_Dragon', '龙之仪态：德鲁伊 5 级不获得自然变身（元素变身除外）。迅捷动作把身体某部分变成龙的样子，持续一小时：龙之喷吐（30 尺锥形火焰，每两级 1d6）、龙之爪（力量 +4，爪抓）、龙之心脏（体质 +4，免疫麻痹）、龙之大脑（感知 +4，黑暗视觉，免疫睡眠）、龙之翼（飞行）。5 级一次一个部位，8/11/15 级可同时 2/3/4 个；使用次数同自然变身。',
    'The_dragon_body_parts', 3, ['WILD_SHAPE_ANIMAL'], [('dragon_aspect', 5)])
miss('DrM#150', 'dragon_aspect', 'fork_form', '分部位变龙（喷吐、爪、心脏、大脑、翼，可同时多个，成长）：fork_form 是整体变身，不能分部位，需脚本。')
add('DraconicFist', 'Draconic_Fist', '龙拳：武僧 1 级失去 1 级额外专长。迅捷动作从酸、冷、电、火选一种能量，该回合下次徒手攻击额外造成 1d6 该能量伤害；5 级 2d6，此后每 5 级 +1d6；每日使用次数等于武僧等级。',
    'The_energy_damage_to_unarmed_strikes', 5, ['MONK_BONUS_1'], [('draconic_fist', 1)])
miss('DrM#152', 'draconic_fist', 'SCRIPT', '选能量、下次徒手攻击加能量伤害（每日次数＝武僧等级），无对应表，需 UsesPerDay 与脚本。')
for lab, nm, cls, lv in (('DrakkenFamiliarDuskblade', 'Duskblade', 62, 4), ('DrakkenFamiliarSorcerer', 'Sorcerer', 9, 1), ('DrakkenFamiliarWizard', 'Wizard', 10, 1)):
    add(lab, 'Drakken_Familiar_(%s)' % nm, '龙化魔宠：魔宠是龙化外表的普通动物，获得龙血亚种与魔宠的所有好处，但失去正常魔宠的好处；传递接触法术改为喷吐武器（15 尺锥形火焰，每小时一次，1d6+2×职业等级，反射减半），与同类交谈改为与龙类交谈。',
        'The_dragon_traits,_breath_weapon_and_the_loss_of_normal_familiar_benefits', cls, ['FAMILIAR'], [('drakken_fam', lv)])
miss('DrM#154', 'drakken_fam', 'SCRIPT', '龙化魔宠：龙血亚种外观、喷吐武器（每小时一次）、与龙类交谈；fork_familiar 只改等级／种族／体型／外观，没有喷吐，需脚本。魔剑客用 PRC 职业行 62（Duskblade）。')
add('FavoredOfDragonGod', 'Favored_of_Bahamut/Tiamat', '巴哈姆特/提亚马特的宠爱：天佑者 3 级（须献身于巴哈姆特或提亚马特）不获得 3 级武器专攻与 12 级武器专精。获得爪抓（中型 1d6、小型 1d4、大型 1d8，视为魔法武器），选一个术士法术当作牧师职业法术，额外获得龙裔专长；12 级再学一个术士法术；17 级龙翼；20 级伤害减免 10/传奇。',
    'The_claws,_the_sorcerer_spells,_the_dragonborn_feat,_the_wings_and_the_changed_damage_reduction', 225, [], [('favored_dragon', 3)])
miss('DrM#156', 'favored_dragon', 'SCRIPT', '爪抓、选术士法术入牧师表（PickTable）、龙裔专长、17 级龙翼、20 级伤害减免 10/传奇；失去的武器专攻／专精是按所属神明而定，无槽可对应。fork_feat_grant（天武）只能做固定天然武器，未写。')
add('InspireAwe', 'Inspire_Awe', '四面楚歌：吟游诗人 1 级无法获得提振士气。表演 3 级以上可用诗歌使 30 尺内听得到的敌人战栗（效果在听不到后多持续一回合），意志豁免 DC 等于表演检定结果；24 小时内对同一生物只能用一次。8 级范围 60 尺，14 级听不到后多持续 5 回合，20 级豁免失败者惊惧一回合后战栗。心灵影响、恐惧效果。',
    'The_inspire_awe_fear_effect', 1, ['INSPIRE_COURAGE'], [('inspire_awe', 1)])
miss('DrM#157', 'inspire_awe', 'SCRIPT', '令敌战栗的范围表演效果（DC＝表演检定、24 小时单目标限一次、随等级成长）；fork_onhit 是击中后触发，不适用，需脚本。')
add('PhynxkinCompanionDruid', 'Phynxkin_Companion_(Druid)', '猫龙搭档：德鲁伊 1 级放弃正常的动物伙伴，得到猫龙作为动物伙伴，视为动物。忠诚特性改为你和猫龙彼此 30 尺内免疫恐惧；有效德鲁伊等级达 7 级时可换成凶暴猫龙，用于确定能力的有效德鲁伊等级减六级。',
    'The_phynxkin_companion_row_and_the_mutual_fear_immunity', 3, ['ANIMAL_COMPANION'], [('phynxkin', 1)])
add('PhynxkinCompanionRanger', 'Phynxkin_Companion_(Ranger)', '猫龙搭档：游侠 4 级放弃正常的动物伙伴，得到猫龙作为动物伙伴，视为动物。忠诚特性改为你和猫龙彼此 30 尺内免疫恐惧；有效德鲁伊等级达 7 级时可换成凶暴猫龙，用于确定能力的有效德鲁伊等级减六级。',
    'The_phynxkin_companion_row_and_the_mutual_fear_immunity', 7, ['ANIMAL_COMPANION'], [('phynxkin', 4)])
miss('DrM#158', 'phynxkin', 'fork_companion', '猫龙（及凶暴猫龙，MM 外的 DrM 117 页）不在 fork_companion 动物伙伴表里，CompanionRow／CompanionList 没有可指的行；恐惧免疫（30 尺内互相）也需脚本。')

# 没编号可用而未写的行（专长编号 29050–29099 共 50 个已用完）；只记进待补，等分到新编号再写
for rid, what in (('CC#17', '古物收藏 Antiquarian（游荡者 1 级，失去寻找陷阱；估价神圣物品加感知调整值，宗教知识鉴定神圣魔法物品）'),
                  ('CM#28', '破法曲 Spellbreak Song（吟游诗人 1 级，失去破咒曲；30 尺内敌人施展有语言成分的法术 20% 失败率，至多 3 轮）'),
                  ('CM#39', '奥术特技 Arcane Stunt（游荡剑客 1 级，失去优雅；朦胧术/脚底抹油/羽落术/跳跃术/蛛行术之一迅捷动作类法术，11/20 级再选，每日 1+智力调整次）'),
                  ('DotU#124', '致命迅捷 Swift and Deadly（卓尔游荡剑客 7 级，失去杂技冲锋；双武器各命中一次后迅捷动作五尺快步）'),
                  ('DotU#125', '虫族之血 Venomous Blood（邪术师 8/13/18 级，失去 fiendish resilience；毒豁免 +5、血毒、手心淬毒）'),
                  ('DrM#151', '喷吐小偷 Breathstealer（游荡者 10/13/16/19 级之一；偷袭龙时牺牲偷袭骰推迟其下次喷吐）')):
    MISS.append((rid, '****', 'UNWRITTEN', '本批 50 个专长编号已用完，未写变体：' + what))

# ---------------------------------------------------------------- 效果表
SK = [('st_eagle', 14, 4), ('st_eagle', 17, 4), ('st_fox', 5, 4), ('st_fox', 8, 4)]   # Search 14, Spot 17, Hide 5, Move Silently 8
HP = [('tm_bear', 1, 0), ('stalwart', 2, 9)]
GRANT = [('tm_fox', 'AC', 'dodge', 1, '****'), ('tm_fox', 'AC', 'dodge', 1, 'Class:0:10'), ('tm_fox', 'AC', 'dodge', 1, 'Class:0:13'),
         ('tm_fox', 'AC', 'dodge', 1, 'Class:0:16'), ('tm_fox', 'AC', 'dodge', 1, 'Class:0:19'), ('hit_run', 'Initiative', '****', 2, '****')]
GIFT = [('underdark_knight', 10)]
TURNK = [('master_spiders', 25, 1, 0)]   # racialtypes 25 = Vermin；Only 1＝取代不死（本变体不再驱散不死）；Flee 0（同 manual 的呵斥龙类）


def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)]
    for i, r in enumerate(rows):
        out.append('%d %s' % (i, ' '.join(str(c) if str(c) != '' else '****' for c in r)))
    return '\r\n'.join(out) + '\r\n'


def wr(name, text):
    open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='').write(text)


HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System Align'.split()
wr('fork_variant.2da', two_da(HDR, [[v[c] for c in HDR] for v in V]))
wr('fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), [[c, s, s, k, f, l] for c, s, k, f, l in SLOTS]))
wr('fork_feat_skill.2da', two_da(['Feat', 'Skill', 'Amount'], [[fid(f), s, a] for f, s, a in SK]))
wr('fork_feat_hp.2da', two_da(['Feat', 'PerLevel', 'Class'], [[fid(f), p, c] for f, p, c in HP]))
wr('fork_feat_grant.2da', two_da(['Feat', 'Item', 'Type', 'Amount', 'Cond'], [[fid(f), i, t, a, c] for f, i, t, a, c in GRANT]))
wr('fork_feat_gift.2da', two_da('Feat Land Fly Swim Climb DR Run RunCheck GrantFly GrantClimb GrantSwim GrantBurrow Regen'.split(),
                                 [[fid(f), l, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] for f, l in GIFT]))
wr('fork_turnkind.2da', two_da(['Feat', 'Race', 'Only', 'Flee'], [[fid(f), r, o, fl] for f, r, o, fl in TURNK]))
wr('feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % (FID[k], e, c, p, kd) for k, e, c, p, kd in F))
wr('待補.tsv', 'ID\tFeat\tNeedKind\tDescription\r\n' + ''.join('%s\t%s\t%s\t%s\r\n' % m for m in MISS))

# ---------------------------------------------------------------- 自检
labels = [v['Label'] for v in V]
assert len(set(labels)) == len(labels), '标签重复'
used = set()
for v in V:
    for g in v['Gives'].split(';'):
        used.add(int(g.split('@')[0]))
for k in FID:
    assert FID[k] in used, ('专长没被任何变体给出：', k)
for v in V:
    for e in v['Excludes'].split(';'):
        assert e == '****' or e in labels or e in UA_TOTEMS, ('Excludes 不存在：', v['Label'], e)
print(len(V), 'variants;', len(F), 'feats', FIRST, '-', FIRST + len(F) - 1, ';', len(SLOTS), 'slots;', len(MISS), 'missing')
