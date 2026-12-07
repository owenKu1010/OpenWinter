"""G11 第 5 批手写变体：UA-41..80 里 TODO／TODO-新機制 的法师专精变体、战士化法师、宿敌偏好环境、进阶职业标记、猎手圣武士等。
专长号 28970–29009。输出到 g11_variants/manual5/。python -X utf8 -I -B newsys_g11_batch5.py
读：PRC8 的 cls_feat_fight.2da、cls_feat_wiz.2da（做自选专长表）。"""
import os, re
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'g11_variants', 'manual5'); os.makedirs(OUT, exist_ok=True)
PRC = r'E:/Claude/Openwinter/專案資料/prc8-src/nwn/nwnprc/trunk/2das/'
BARD, PAL, RANGER, WIZ = 1, 6, 7, 10
NL = chr(10)

# ---------- 专长 ----------
FEATS = []          # (号, 英文, 简中, 先决, Kind)
_next = [28970]
def feat(en, zh, pre, kind='MARKER'):
    n = _next[0]; _next[0] += 1
    FEATS.append((n, en, zh, pre, kind)); return n

# ---------- 变体 ----------
V = []              # dict
def var(label, ua, cls, name, desc, replaces='', gives='', excludes='', **extra):
    V.append(dict(Label=label, UA=ua, Name=name, Desc=desc, Class=str(cls), Kind='ALT', Replaces=replaces, Gives=gives, Excludes=excludes, **extra))
def g(*pairs): return ';'.join('%d@%d' % p for p in pairs)
BON = 'BONUS_5;BONUS_10;BONUS_15;BONUS_20'
LATER = []          # 待补
def later(ua, ft, kind, text): LATER.append((ua, str(ft) if ft else '****', kind, text))

# UA-42 战士化法师（整表替换奖励专长）
var('WizardWarrior', 'UA-42', WIZ, '战士化法师', '放弃抄录卷轴与法师奖励专长列表；1级和每5级(5/10/15/20级)的奖励专长位改从战士奖励专长列表自选(先决条件照常)。',
    'WIZ_SCRIBE_SCROLL;' + BON, '', PickTable='ow_pick_wiz_ftr', PickGroup='WizWarriorBonus', PickCount='1')

# UA-45 自发解除
f45a = feat('Spontaneous Dispelling', '自发解除', '防护师变体：5级起放弃已准备法术(环数合计4以上，0环不算)自发施放解除魔法')
f45b = feat('Spontaneous Greater Dispelling', '自发高等解除', '防护师变体：11级起放弃已准备法术(环数合计7以上)自发施放高等解除魔法')
var('AbjurerSpontaneousDispelling', 'UA-45', WIZ, '防护师变体:自发解除', '5级起可放弃环数合计4以上的已准备法术(0环不算)自发施放解除魔法，11级起放弃合计7以上施放高等解除魔法，也可用准备动作反制法术；取代专精法师的额外专精法术位。(Spontaneous_dispelling_is_not_modelled;_fork_spont_cannot_sum_spell_levels.)',
    'WIZ_SPEC_SLOT', g((f45a, 5), (f45b, 11)))
later('UA-45', f45a, 'SCRIPT', '自发解除：放弃的法术环数“合计”≥4（任意组合，0环不算）才能施放解除魔法(41)；11级合计≥7施放高等解除魔法(67)。fork_spont 只能“一个同环或更高环的法术换一个指定法术”，不能累加环数；另外要能用准备动作反制。')
later('UA-45', f45b, 'SCRIPT', '同上，高等解除魔法(67)，合计 7 环。')

# UA-46 迅速召唤
f46 = feat('Rapid Summoning', '迅速召唤', '咒法师变体：召唤怪物术施法时间改为一个标准动作', 'SPELLACTION')
var('ConjurerRapidSummoning', 'UA-46', WIZ, '咒法师变体:迅速召唤', '施放召唤怪物术时施法时间改为一个标准动作(而非一轮)；取代召唤魔宠。(The_unchanged_Quicken_Spell_interaction_is_not_modelled.)',
    'WIZ_FAMILIAR', g((f46, 1)))
later('UA-46', f46, 'SCRIPT', '用 fork_spellaction（Summon Creature I–IX 行 174–182，Cost Standard）；原文说“法术瞬发超魔召唤怪物术的效果不变”，表里迅捷取代标准动作的互动未核对。召出的生物当回合只能做一个标准动作也未做。')

# UA-47 进阶召唤（强效召唤取代抄录卷轴；DC＋；召唤物属性）
f47a = feat('Enhanced Summoning: Dispel DC +2', '进阶召唤：解除难度+2', '咒法师变体5级：别人解除你召唤的生物，解除检定 DC +2')
f47b = feat('Enhanced Summoning: Stats +2', '进阶召唤：属性+2', '咒法师变体10级：召唤的生物力量与体质 +2（强效召唤之外另加）', 'SUMMON')
f47c = feat('Enhanced Summoning: Dispel DC +4', '进阶召唤：解除难度+4', '咒法师变体15级：解除检定 DC 再 +2（合计 +4）')
f47d = feat('Enhanced Summoning: Stats +4', '进阶召唤：属性+4', '咒法师变体20级：召唤的生物力量与体质再 +2（合计 +4）', 'SUMMON')
var('ConjurerEnhancedSummoning', 'UA-47', WIZ, '咒法师变体:进阶召唤', '1级获得强效召唤专长(取代抄录卷轴)；5级起别人解除你召唤的生物的检定 DC +2(15级+4)；10级起召唤的生物力量与体质 +2(20级+4，与强效召唤叠加)；失去法师奖励专长。(The_dispel_DC_bonus_is_not_modelled.)',
    'WIZ_SCRIBE_SCROLL;' + BON, g((2510, 1), (f47a, 5), (f47b, 10), (f47c, 15), (f47d, 20)))
later('UA-47', f47a, 'SCRIPT', '解除召唤物的检定 DC +2（15级 +4）：没有“被解除的难度”表，只有标记。')
later('UA-47', f47c, 'SCRIPT', '同上，+4 的第二段。')

# UA-48 自发召唤
f48 = feat('Spontaneous Summoning', '自发召唤', '咒法师变体：失去一个已准备法术，施放低一环的召唤怪物术', 'SPONT')
var('ConjurerSpontaneousSummoning', 'UA-48', WIZ, '咒法师变体:自发召唤', '可失去一个已准备的法术，施放任何低一环的召唤怪物术(例：4环法术换一至三环召唤怪物术)；取代专精法师的额外专精法术位。(Summon_Creature_IX_needs_a_10th-level_slot_and_is_not_covered.)',
    'WIZ_SPEC_SLOT', g((f48, 1)))
later('UA-48', f48, 'SCRIPT', '用 fork_spont：To＝Summon Creature I–VIII(174,175,176,177,179,180,181,182)，Level＝召唤环数+1。原文要求“低一环”，用 From 空＝同环或更高环的任一已准备法术，对 N 环召唤怪物术要求被牺牲法术≥N+1 环；九环召唤怪物术(178)需要 10 环位不做。')

# UA-49 提升警觉
f49 = feat('Enhanced Awareness', '提升警觉', '预言师变体：预言系法术 DC +1，察言观色成为本职技能', 'DC')
var('DiviningEnhancedAwareness', 'UA-49', WIZ, '预言师变体:提升警觉', '察言观色成为本职技能；预言系法术的豁免 DC +1(与法术专攻叠加)；鉴定术只需研究物品10分钟。取代召唤魔宠。(The_10-minute_Identify_study_time_is_not_modelled.)',
    'WIZ_FAMILIAR;WIZ_SK_SENSE', g((f49, 1)), SkillAdd='30')
later('UA-49', f49, 'SCRIPT', '鉴定术研究物品 10 分钟（原 1 小时）：fork_casttime 只有法术／专长的施法时间，鉴定物品的研究时间没有入口。')

# UA-50 预言师奖励专长列表
var('DiviningBonusFeatList', 'UA-50', WIZ, '预言师变体:奖励专长列表', '法师奖励专长(5/10/15/20级)不能选超魔专长，但可选警觉、盲斗、精通先攻、闪电反射和技能专攻(仅限侦察、聆听、察言观色)。',
    BON, '', PickTable='ow_pick_wiz_div', PickGroup='WizDiviningBonus', PickCount='1')

# UA-52 部属
f52 = feat('Cohort', '部属', '惑控师变体：6级起得到一名部属(领导力等级算法，惑控师等级-2)')
var('EnchanterCohort', 'UA-52', WIZ, '惑控师变体:部属', '6级起得到一名忠实部属(DM同意下)；部属初为4级，之后依领导力专长以惑控师等级-2计算；不额外得到追随者。取代召唤魔宠。(The_cohort_is_not_modelled.)',
    'WIZ_FAMILIAR', g((f52, 6)))
later('UA-52', f52, 'SCRIPT', '部属：fork_familiar/CompanionList 是魔宠与动物伙伴，不是领导力部属；需要部属系统（按领导力表、惑控师等级-2 取部属等级，初始 4 级）。')

# UA-53 社交娴熟
p53 = [feat('Social Proficiency: Bluff', '社交娴熟：唬骗', '惑控师变体5/10/15/20级自选：唬骗 +2', 'SKILL'),
       feat('Social Proficiency: Diplomacy', '社交娴熟：交涉', '惑控师变体5/10/15/20级自选：交涉 +2', 'SKILL'),
       feat('Social Proficiency: Intimidate', '社交娴熟：威吓', '惑控师变体5/10/15/20级自选：威吓 +2', 'SKILL'),
       feat('Social Proficiency: Sense Motive', '社交娴熟：察言观色', '惑控师变体5/10/15/20级自选：察言观色 +2', 'SKILL')]
var('EnchanterSocialProficiency', 'UA-53', WIZ, '惑控师变体:社交娴熟', '唬骗、交涉、威吓、察言观色成为本职技能(收集信息无对应技能)；5/10/15/20级各选一项技能+2(每项只能选一次)；失去法师奖励专长。(Gather_Information_has_no_skill_row_and_is_not_modelled.)',
    'WIZ_SK_SOCIAL;' + BON, '', SkillAdd='23;12;24;30', PickTable='ow_pick_wiz_soc', PickGroup='WizSocialSkill', PickCount='1')
later('UA-53', 0, 'SCRIPT', '收集信息：没有对应的技能行（NWN 由交涉承担），本职技能里没加。')

# UA-55 偏好能量（每种能量一个专长）
NRG = [('Acid', '强酸', 0x1), ('Cold', '寒冷', 0x8), ('Electricity', '电击', 0x80), ('Fire', '火焰', 0x400), ('Sonic', '音波', 0x20000)]
p55 = [(feat('Energy Affinity: ' + e, '偏好能量：' + z, '塑能师变体：施放%s塑能系法术时施法者等级 +1' % z, 'CL'), e, d) for e, z, d in NRG]
var('EvokerEnergyAffinity', 'UA-55', WIZ, '塑能师变体:偏好能量', '1级选定一种能量(强酸、寒冷、电击、火焰、音波，不可更改)；施放该能量的塑能系法术时施法者等级 +1；取代召唤魔宠。',
    'WIZ_FAMILIAR', '', PickTable='ow_pick_wiz_nrg', PickGroup='WizEnergyAffinity', PickCount='1')

# UA-58 连环质疑
f58 = feat('Chains of Disbelief', '连环质疑', '幻术师变体：幻术识破规则改动（别人沟通细节不再得 +4；识破后仍需意志豁免）')
var('IllusionistChainsOfDisbelief', 'UA-58', WIZ, '幻术师变体:连环质疑', '即使有人识破了幻术并与他人交流细节，其他生物也不得通过则不相信检定的+4加值；即便有无可辩驳的证据，生物仍须经意志豁免(+10)才能看穿幻象。取代召唤魔宠。(Disbelief_rules_are_not_modelled.)',
    'WIZ_FAMILIAR', g((f58, 1)))
later('UA-58', f58, 'SCRIPT', '识破幻术的规则（交流细节的 +4 取消、无可辩驳证据仍需意志豁免 +10）：fork_magic 的 DC 管法术难度，没有“识破检定”的加值规则表，需要脚本。')

# UA-59 阴影塑造者
f59a = feat('Shadow Shaper: Hide Intelligence', '阴影塑造者：躲藏加智力', '幻术师变体5级：躲藏检定另加智力调整值')
f59b = feat('Shadow Shaper: Illusion DC', '阴影塑造者：幻术难度', '幻术师变体10级：幻术法术豁免 DC +1', 'DC')
f59c = feat('Shadow Shaper: Hide in Plain Sight', '阴影塑造者：视线躲藏', '幻术师变体15级：无需自然环境即可视线躲藏')
f59d = feat('Shadow Shaper: Shadow Blend', '阴影塑造者：融入阴影', '幻术师变体20级：任何照明给予隐蔽的情形下获得全隐蔽')
var('IllusionistShadowShaper', 'UA-59', WIZ, '幻术师变体:阴影塑造者', '躲藏成为本职技能；5级躲藏检定另加智力调整值；10级幻术法术 DC +1(与法术专攻叠加)；15级视线躲藏(无需自然环境)；20级在照明通常给予隐蔽之处获得全隐蔽；失去法师奖励专长。(Hide_Intelligence_bonus,_Hide_in_Plain_Sight_and_Shadow_Blend_are_not_modelled.)',
    'WIZ_SK_HIDE;' + BON, g((f59a, 5), (f59b, 10), (f59c, 15), (f59d, 20)), SkillAdd='5')
later('UA-59', f59a, 'SCRIPT', '躲藏检定加智力调整值（与敏捷调整值并用）：fork_skillsub 是“用另一技能的调整值代替”，不是加属性调整值，需要脚本。')
later('UA-59', f59c, 'SCRIPT', '无需自然环境的视线躲藏：没有对应的专长表。')
later('UA-59', f59d, 'SCRIPT', '照明提供隐蔽时获得全隐蔽（像隐形）：需要脚本。')

# UA-60 幻术掌控
f60 = feat('Illusion Mastery', '幻术掌控', '幻术师变体：新学的幻术法术视同已应用法术熟稔')
var('IllusionistIllusionMastery', 'UA-60', WIZ, '幻术师变体:幻术掌控', '每次开始能施放新的一环法术时，自动把两个幻术系法术加入法术书；新学的幻术法术视为已应用法术熟稔；取代专精法师的额外专精法术位。(The_Spell_Mastery_treatment_of_new_illusion_spells_is_not_modelled.)',
    'WIZ_SPEC_SLOT', g((f60, 1)), BookFree='I:2')
later('UA-60', f60, 'SCRIPT', '每新学一个幻术法术视同已应用法术熟稔（免书准备）：没有逐法术的“免书”表。自动入书用的是 fork_variant 的 BookFree=I:2。')

# UA-61 骷髅仆从
f61 = feat('Skeletal Minion', '骷髅仆从', '死灵师变体：1级起得到一个骷髅仆从(生命骰、护甲、力量、敏捷随等级成长)')
var('NecromancerSkeletalMinion', 'UA-61', WIZ, '死灵师变体:骷髅仆从', '1级得到一个人类武者骷髅仆从(耗时24小时、材料100gp，被毁可重做)；其生命骰数等于死灵师等级，天生护甲加死灵师等级一半，力量与敏捷加死灵师等级三分之一；取代召唤魔宠。(The_skeletal_minion_is_not_modelled.)',
    'WIZ_FAMILIAR', g((f61, 1)))
later('UA-61', f61, 'SCRIPT', '自订仆从：fork_summon 只给“召唤术召出的生物”加值，这是仪式制造的常驻仆从（人类武者骷髅，生命骰＝死灵师等级、AC＝等级/2、力量敏捷＝等级/3），需要仆从系统与怪物蓝图。')

# UA-62 亡灵转化
f62a = feat('Undead Apotheosis I', '亡灵转化 I', '死灵师变体5级：对抗睡眠、震慑、变形、毒素、疾病的豁免 +2', 'SAVE')
f62b = feat('Undead Apotheosis II', '亡灵转化 II', '死灵师变体10级：对抗属性伤害、属性吸取、能量吸取的豁免 +4')
f62c = feat('Undead Apotheosis III', '亡灵转化 III', '死灵师变体15级：对抗睡眠、震慑、变形、毒素、疾病的豁免提升到 +4', 'SAVE')
f62d = feat('Undead Apotheosis IV', '亡灵转化 IV', '死灵师变体20级：对重击有25%抗力(次级护命盔甲)')
var('NecromancerUndeadApotheosis', 'UA-62', WIZ, '死灵师变体:亡灵转化', '5级对抗睡眠、震慑、变形、毒素、疾病的豁免+2(15级+4)；10级对抗属性伤害、属性吸取、能量吸取的豁免+4；20级对重击有25%抗力；失去法师奖励专长。(Only_the_poison_and_disease_saves_are_modelled;_sleep,_stun,_polymorph,_ability_damage/drain,_energy_drain_and_the_critical_resistance_are_not_modelled.)',
    BON, g((f62a, 5), (f62b, 10), (f62c, 15), (f62d, 20)))
later('UA-62', f62a, 'SCRIPT', '睡眠、震慑、变形的豁免 +2/+4：没有这些豁免类型，fork_feat_save 只写了毒素(2)、疾病(3)。')
later('UA-62', f62b, 'SCRIPT', '对抗属性伤害、属性吸取、能量吸取的豁免 +4：没有对应豁免类型。')
later('UA-62', f62d, 'SCRIPT', '对重击 25% 抗力（免疫重击的 25% 概率）：没有表。')

# UA-63 增强亡灵
f63 = feat('Enhanced Undead', '增强亡灵', '死灵师变体：所造不死生物力量与敏捷 +4 增强加值，每生命骰多2点生命', 'SUMMON')
var('NecromancerEnhancedUndead', 'UA-63', WIZ, '死灵师变体:增强亡灵', '操控死尸、唤起死灵等造出的不死生物力量与敏捷+4(增强加值)，每生命骰额外2点生命；不影响可造或可控的生命骰总数；取代专精法师的额外专精法术位。(The_extra_2_hit_points_per_hit_die_is_not_modelled.)',
    'WIZ_SPEC_SLOT', g((f63, 1)))
later('UA-63', f63, 'SCRIPT', '每生命骰多 2 点生命：fork_summon 的 HP 是固定点数，不能按生命骰计；力量、敏捷 +4 已写（ForUndead=1）。')

# UA-65 万用法术
f65 = feat('Spell Versatility', '万用法术', '变化师变体5级起：每5级选一个已能施放的法术，永远视为变化系')
var('TransmuterSpellVersatility', 'UA-65', WIZ, '变化师变体:万用法术', '5级起每5级选一个能施放的法术(可来自禁学学派)，之后永远视为变化系法术；失去法师奖励专长。(The_chosen_spells_are_not_modelled.)',
    BON, g((f65, 5)))
later('UA-65', f65, 'SCRIPT', '用 fork_spellschool（Spell、School＝T、Feat＝本专长）：每 5 级让玩家任选一个法术，需要选择界面；表里没法预先写死。')

# UA-72 偏好自然环境
f72 = feat('Favored Environment', '偏好自然环境', '巡林客变体：以自然环境取代宿敌(1级及每5级选环境，该环境的躲藏、聆听、潜行、侦察、生存与知识 +2，可逐步提升)')
var('RangerFavoredEnvironment', 'UA-72', RANGER, '巡林客变体:偏好自然环境', '取代宿敌：1级及5/10/15/20级选一种自然环境(水生、沙漠、森林、丘陵、湿地、山地、平原、地下)，该环境中躲藏、聆听、潜行、侦察、生存与对应知识检定+2，之后可逐步把某环境加值再提高2。(Favored_environments_and_their_terrain-dependent_bonuses_are_not_modelled.)',
    'FAVORED_ENEMY', g((f72, 1)), 'GnomeFoe;ElfFoe;KoboldFoe')
later('UA-72', f72, 'SCRIPT', '环境加值是条件性的（只在选中的环境里）；fork_feat_terrain 只管难行地面（无视、先攻、速度），没有“在某地形技能加值”的表，也没有环境选择。书上要求森林、沙漠分亚种。')

# UA-73..75 进阶职业
f73 = feat('Prestige Paladin (class substitution)', '进阶圣武士(整职业替代)', '进阶圣武士：整个职业替换为15级进阶职业（要有守序善良、基本攻击+4等进入条件）')
f74 = feat('Prestige Ranger (class substitution)', '进阶巡林客(整职业替代)', '进阶巡林客：整个职业替换为15级进阶职业')
f75 = feat('Prestige Bard (class substitution)', '进阶诗人(整职业替代)', '进阶诗人：整个职业替换为15级进阶职业')
var('PrestigePaladin', 'UA-73', PAL, '进阶圣武士(整职业替代)', '整个圣武士职业改成15级进阶职业：生命骰d10、满攻击加值、强韧优豁免、奇数级提升神术施法、移除疾病改为4级起每4级一次、圣疗总量(等级+3)x魅力调整值、特殊坐骑算高三级。(The_whole_class_replacement_needs_a_new_classes.2da_row_and_is_not_modelled.)',
    '', g((f73, 1)))
var('PrestigeRanger', 'UA-74', RANGER, '进阶巡林客(整职业替代)', '整个巡林客职业改成15级进阶职业：生命骰d8、满攻击加值、强韧反射优豁免、偶数级提升神术施法、宿敌只到第四个、2级与7级固定奖励专长(多重射击／精通双武器攻击与精准射击／高等双武器战斗，不需其他先决)。(The_whole_class_replacement_needs_a_new_classes.2da_row_and_is_not_modelled.)',
    '', g((f74, 1)))
var('PrestigeBard', 'UA-75', BARD, '进阶诗人(整职业替代)', '整个吟游诗人职业改成15级进阶职业：生命骰d6、3/4攻击加值、反射意志优豁免、吟唱晚于标准吟游诗人(表演等级门槛+5)、预言惑控幻术法术施法者等级+2、其他学派-2。(The_whole_class_replacement_needs_a_new_classes.2da_row_and_is_not_modelled.)',
    '', g((f75, 1)))
for ua, ft, nm in (('UA-73', f73, '进阶圣武士'), ('UA-74', f74, '进阶巡林客'), ('UA-75', f75, '进阶诗人')):
    later(ua, ft, 'NEWCLASS', '%s整职业替代：要在 classes.2da 新增一行与专属 cls_* 表（BAB、豁免、生命骰、技能、15级、施法进度、进入条件），变体只能挂一个标记。' % nm)

# UA-80 猎手圣武士
f80 = feat('Hunter Paladin: Favored Enemy', '猎手圣武士：宿敌', '猎手圣武士：如同游侠的宿敌，但只能选异怪、龙、巨人、人形怪物、邪恶异界生物或不死生物')
var('PaladinHunter', 'UA-80', PAL, '无名变体:猎手圣武士', '失去圣疗、驱散不死生物、移除疾病，获得宿敌(如同游侠，但只能选异怪、龙、巨人、人形怪物、邪恶异界生物或不死生物)。(The_favored_enemy_choices_and_bonuses_are_not_modelled.)',
    'LAY_ON_HANDS;TURN_UNDEAD;REMOVE_DISEASE', g((f80, 1)))
later('UA-80', f80, 'SCRIPT', '圣武士的宿敌：fork_variant 的 FoeEvery/FoeTypes 只作用在游侠的宿敌升级上；圣武士没有宿敌选择与成长（书上“如同游侠”），需要脚本或把圣武士等级算进宿敌表。')

# ---------- 自选专长表 ----------
def read_list(fn):
    out = []
    for l in open(PRC + fn, encoding='utf-8', errors='replace'):
        t = l.split()
        if len(t) >= 4 and t[0].isdigit() and t[3] == '1': out.append(int(t[2]))
    return out
FIGHT = sorted(set(read_list('cls_feat_fight.2da')))
META = {11, 12, 25, 29, 33, 37, 857, 858, 859, 860, 861, 862, 863, 864, 865}
WIZL = [x for x in read_list('cls_feat_wiz.2da') if x not in META]
DIV = sorted(set(WIZL + [0, 408, 377, 24, 190, 179, 3041]))

def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)] + ['%d %s' % (i, ' '.join(str(c) if str(c) != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
def w(name, text): open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='').write(text)
def us(s): return s.replace(' ', '_')

w('ow_pick_wiz_ftr.2da', two_da(['FeatIndex'], [[x] for x in FIGHT]))
w('ow_pick_wiz_div.2da', two_da(['FeatIndex'], [[x] for x in DIV]))
w('ow_pick_wiz_soc.2da', two_da(['FeatIndex'], [[x] for x in p53]))
w('ow_pick_wiz_nrg.2da', two_da(['FeatIndex'], [[x[0]] for x in p55]))

# ---------- 效果表 ----------
w('fork_spellaction.2da', two_da(['Feat', 'Spell', 'School', 'Cost', 'Uses', 'Local'], [[f46, s, '****', 'Standard', '****', '****'] for s in (174, 175, 176, 177, 179, 180, 181, 182, 178)] + [[29272, 20807, '****', 'Standard', 1, 'ZH_EA_SCULPT']]))   # A11 星质导师快速创造（接口 471）
SPONT = [(1, 174), (2, 175), (3, 176), (4, 177), (5, 179), (6, 180), (7, 181), (8, 182)]
w('fork_spont.2da', two_da(['Feat', 'Class', 'From', 'To', 'Level'], [[f48, WIZ, '****', sp, n + 1] for n, sp in SPONT]))
w('fork_summon.2da', two_da('Feat Class MinLevel Spell Kind Value ForUndead'.split(), [
    [f47b, WIZ, 10, '****', 'STR', 2, 0], [f47b, WIZ, 10, '****', 'CON', 2, 0], [f47d, WIZ, 20, '****', 'STR', 2, 0], [f47d, WIZ, 20, '****', 'CON', 2, 0],
    [f63, WIZ, '****', '****', 'STR', 4, 1], [f63, WIZ, '****', '****', 'DEX', 4, 1]]))
w('fork_feat_skill.2da', two_da(['Feat', 'Skill', 'Amount'], [[p53[0], 23, 2], [p53[1], 12, 2], [p53[2], 24, 2], [p53[3], 30, 2]]))
w('fork_feat_save.2da', two_da(['Feat', 'SaveType', 'Bonus', 'Pnp'], [[f62a, 2, 2, 1], [f62a, 3, 2, 1], [f62c, 2, 2, 1], [f62c, 3, 2, 1]]))
MH = 'Label Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus Save PerLevels'.split()
mrows = [['AffinityCL_' + e, '****', n, '****', 'CL', '0x%X' % d, '****', 'V', '****', '****', '****', 1, '****', '****'] for n, e, d in p55]
mrows.append(['DivAwareDC', '****', f49, '****', 'DC', '****', '****', 'D', '****', '****', '****', 1, '****', '****'])
mrows.append(['ShadowShaperDC', '****', f59b, '****', 'DC', '****', '****', 'I', '****', '****', '****', 1, '****', '****'])
w('fork_magic.2da', two_da(MH, mrows))
VS = [[WIZ, 'WIZ_FAMILIAR', 'WIZ_FAMILIAR', 'SCRIPT', '****', 1], [WIZ, 'WIZ_SPEC_SLOT', 'WIZ_SPEC_SLOT', 'CASTING', '****', 1],
      [WIZ, 'WIZ_SCRIBE_SCROLL', 'WIZ_SCRIBE_SCROLL', 'FEAT', 945, 1],
      [WIZ, 'BONUS_10', 'BONUS_10', 'BONUSFEAT', '****', 10], [WIZ, 'BONUS_15', 'BONUS_15', 'BONUSFEAT', '****', 15], [WIZ, 'BONUS_20', 'BONUS_20', 'BONUSFEAT', '****', 20],
      [WIZ, 'WIZ_SK_SENSE', 'WIZ_SK_SENSE', 'SKILL', '****', 1], [WIZ, 'WIZ_SK_SOCIAL', 'WIZ_SK_SOCIAL', 'SKILL', '****', 1], [WIZ, 'WIZ_SK_HIDE', 'WIZ_SK_HIDE', 'SKILL', '****', 1],
      [RANGER, 'FAVORED_ENEMY', 'FAVORED_ENEMY', 'SCRIPT', '****', '1;5;10;15;20'],
      [PAL, 'LAY_ON_HANDS', 'LAY_ON_HANDS', 'FEAT', 299, 1], [PAL, 'REMOVE_DISEASE', 'REMOVE_DISEASE', 'FEAT', 302, 3]]
w('fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), VS))

# ---------- 变体表、专长表、待补、回报 ----------
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System SkillAdd PickTable PickGroup PickCount BookFree'.split()
rows = []
for v in V:
    rows.append([v['Label'], us(v['Name']), us(v['Desc']), v['Class'], v['Kind'], v['Replaces'] or '****', v['Gives'] or '****', '****', v['Excludes'] or '****', '****',
                 v.get('SkillAdd', '****'), v.get('PickTable', '****'), v.get('PickGroup', '****'), v.get('PickCount', '****'), v.get('BookFree', '****')])
w('fork_variant.2da', two_da(HDR, rows))
w('feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % f for f in FEATS))
w('待補.tsv', 'ID\tFeat\tNeedKind\tDescription\r\n' + ''.join('\t'.join(x) + '\r\n' for x in LATER))

# 校验
assert FEATS[-1][0] <= 29009, FEATS[-1][0]
labs = [v['Label'] for v in V]; assert len(labs) == len(set(labs))
fn = {f[0] for f in FEATS}
for v in V:
    for x in v['Gives'].split(';'):
        if x: assert int(x.split('@')[0]) in fn or x.startswith('2510@'), (v['Label'], x)
print(len(V), 'variants', len(FEATS), 'feats', FEATS[0][0], '-', FEATS[-1][0], 'fighter list', len(FIGHT), 'div list', len(DIV))
