"""G11 第 6 批手写变体：PHB2 / DScape / City / Sand / Storm / Frost 的 TODO 行。
专长号 29010-29049（共 40 个）；放不下的变体连同专长号（临时 29950 起，需改号）写到 manual6/overflow/。
python -X utf8 -I -B newsys_g11_batch6.py  →  g11_variants/manual6/（回報.md 手写）"""
import os, re

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'g11_variants', 'manual6')
OVF = os.path.join(OUT, 'overflow')
os.makedirs(OUT, exist_ok=True); os.makedirs(OVF, exist_ok=True)
FIRST, LAST, OVF_FIRST = 29010, 29049, 29950

# 职业行
BARB, BARD, CLER, DRU, FIG, MONK, PAL, RANG, ROG, SOR, WIZ = 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10
MARSH, SWASH, HEXB, DUSK, SCOUT, WARLOCK, FAVSOUL = 59, 60, 61, 62, 63, 112, 225

# ---------------------------------------------------------------- 新槽（fork_vslot）：Class Slot Kind Feats Levels
SLOTS = [
    (BARB, 'FAST_MOVE', 'FEAT', '194', '1'), (BARB, 'TRAP_SENSE', 'SCRIPT', '****', '3;6;9;12;15;18'),
    (BARB, 'INDOMITABLE_WILL', 'SCRIPT', '****', '14'), (BARB, 'RAGE_USE_8', 'SCRIPT', '****', '8'),
    (BARD, 'BARDIC_KNOWLEDGE', 'FEAT', '197', '1'), (BARD, 'COUNTERSONG', 'SCRIPT', '****', '1'),
    (CLER, 'SPONT_CURE', 'SCRIPT', '****', '1'), (CLER, 'DOMAIN_POWER', 'SCRIPT', '****', '1'),
    (DRU, 'SPONT_SUMMON', 'FEAT', '2372', '1'), (DRU, 'ANIMAL_COMPANION', 'FEAT', '199', '1'),
    (DRU, 'WOODLAND_STRIDE', 'FEAT', '200', '2'), (DRU, 'NATURE_SENSE', 'FEAT', '198', '1'),
    (DRU, 'WILD_EMPATHY', 'SCRIPT', '****', '1'),
    (DRU, 'WILD_SHAPE', 'FEAT', '305;335;336;337;338;339', '5;6;7;10;14;18'),
    (DRU, 'ELEMENTAL_SHAPE', 'FEAT', '304;340;341;342', '16;17;19;20'), (DRU, 'WILD_SHAPE_USE_10', 'SCRIPT', '****', '10'),
    (FIG, 'BONUS_6', 'BONUSFEAT', '****', '6'), (FIG, 'BONUS_12', 'BONUSFEAT', '****', '12'), (FIG, 'BONUS_16', 'BONUSFEAT', '****', '16'),
    (MONK, 'FLURRY', 'FEAT', '204', '1'), (MONK, 'FAST_MOVE', 'FEAT', '207', '3'),
    (MONK, 'SLOW_FALL', 'SCRIPT', '****', '4;6;8;10;12;14;16;18;20'),
    (PAL, 'MOUNT', 'SCRIPT', '****', '5'),
    (RANG, 'ANIMAL_COMPANION', 'FEAT', '199', '4'), (RANG, 'TRACK', 'SCRIPT', '****', '1;8'),
    (RANG, 'FAVORED_ENEMY', 'SCRIPT', '****', '1;5;10;15;20'), (RANG, 'FOE_10', 'SCRIPT', '****', '10'),
    (RANG, 'WOODLAND_STRIDE', 'FEAT', '200', '7'), (RANG, 'HIDE_IN_PLAIN_SIGHT', 'SCRIPT', '****', '17'),
    (RANG, 'WILD_EMPATHY', 'SCRIPT', '****', '1'),
    (ROG, 'TRAP_SENSE', 'SCRIPT', '****', '3;6;9;12;15;18'), (ROG, 'TRAP_SENSE_3', 'SCRIPT', '****', '3'),
    (ROG, 'BONUS_10', 'BONUSFEAT', '****', '10'),
    (SOR, 'FAMILIAR', 'FEAT', '303', '1'), (WIZ, 'FAMILIAR', 'FEAT', '303', '1'),
    (MARSH, 'GRANT_MOVE', 'SCRIPT', '****', '4'),
    (SWASH, 'SWASH_DODGE', 'FEAT', '1906;1907;1908;1909', '5;10;15;20'),
    (HEXB, 'HEXBLADE_COMPANION', 'FEAT', '3687', '4'),
    (DUSK, 'ADVANCED_LEARNING', 'SCRIPT', '****', '3;6;11;16'),
    (SCOUT, 'FAST_MOVE', 'FEAT', '3739;3740', '3;11'), (SCOUT, 'EVASION', 'FEAT', '206', '5'),
    (SCOUT, 'TRACKLESS', 'FEAT', '201', '3'), (SCOUT, 'HIDE_IN_PLAIN_SIGHT', 'FEAT', '433', '14'),
    (SCOUT, 'SKIRMISH', 'FEAT', '3714;3715;3716;3717;3718;3719;3720;3721;3722;3723', '1;3;5;7;9;11;13;15;17;19'),
    (WARLOCK, 'FIENDISH_RESILIENCE', 'SCRIPT', '****', '8;13;18'),
    (FAVSOUL, 'DEITY_WEAPON', 'SCRIPT', '****', '1;12'),
]

# ---------------------------------------------------------------- 专长 key -> (English, 简中, 先决/说明, Kind)
FD = {
 'BARDIC_KNACK': ('Bardic Knack', '百变花招', '吟游诗人变体：百变花招（PHB2）', 'SKILL'),
 'CHARGING_SMITE': ('Charging Smite', '冲锋痛击', '圣武士变体：冲锋痛击（PHB2），5 级', 'MARKER'),
 'DISTRACT_RANGER': ('Distracting Attack (Ranger)', '扰乱攻击（游侠）', '游侠变体：扰乱攻击（PHB2），4 级', 'MARKER'),
 'SPONT_REJUV': ('Spontaneous Rejuvenation', '自发回春', '德鲁伊变体：自发回春（PHB2）', 'MARKER'),
 'SHAPESHIFT': ('Shapeshift', '自然化身', '德鲁伊变体：自然化身（PHB2），五种形态', 'MARKER'),
 'ELUSIVE': ('Elusive Attack', '躲闪攻击', '战士变体：躲闪攻击（PHB2），6 级', 'MARKER'),
 'COUNTERATTACK': ('Counterattack', '反击（战士）', '战士变体：反击（PHB2），12 级', 'MARKER'),
 'OVERPOWER': ('Overpowering Attack', '会心一击', '战士变体：会心一击（PHB2），16 级', 'MARKER'),
 'ADRENALINE': ('Adrenaline Boost', '底力爆发', '元戎变体：底力爆发（PHB2），4 级', 'MARKER'),
 'ECLECTIC': ('Eclectic Learning', '学无定式', '战法师变体：学无定式（PHB2），3/6/11/16 级', 'MARKER'),
 'DS_CLIMB1': ('Dungeon Specialist Climb Speed', '地城专家攀爬速度', '斥候变体：地城专家（PHB2），3 级：攀爬速度＝陆地速度一半', 'SPEED'),
 'DS_CLIMB2': ('Dungeon Specialist Climb Speed (full)', '地城专家攀爬速度（11 级）', '斥候变体：地城专家（PHB2），11 级：攀爬速度＝陆地速度', 'SPEED'),
 'DS_WALL': ('Dungeon Specialist Cornered', '地城专家贴墙', '斥候变体：地城专家（PHB2），5 级：贴墙 AC +2、免受夹击', 'MARKER'),
 'DECISIVE': ('Decisive Strike', '乾坤一击', '武僧变体：乾坤一击（PHB2），1 级', 'MARKER'),
 'SHIELD_BLADES': ('Shield of Blades', '剑刃之盾', '游荡剑客变体：剑刃之盾（PHB2），5 级', 'MARKER'),
 'SPONT_DOMAIN': ('Spontaneous Domain Casting', '自发领域法术', '牧师变体：自发领域法术（PHB2）', 'MARKER'),
 'FLAMEWREATH': ('Fiendish Flamewreath', '炼狱火环', '邪术师变体：炼狱火环（PHB2），8 级', 'MARKER'),
 'DARK_COMP': ('Dark Companion', '黑暗伙伴', '魔剑客变体：黑暗伙伴（PHB2），4 级', 'MARKER'),
 'DEITY_FAVOR': ("Deity's Favor", '神之惠', '天佑者变体：神之惠（PHB2），3 级', 'MARKER'),
 'TRAP_KILLER': ('Trap Killer', '陷阱杀手', '野蛮人变体：陷阱杀手（DScape），3 级', 'MARKER'),
 'MIMICRY': ('Mimicry Song', '拟声歌曲', '吟游诗人变体：拟声歌曲（DScape）', 'MARKER'),
 'DIV_RESTORE': ('Divine Restoration', '神圣复苏', '牧师变体：神圣复苏（DScape），3 级', 'MARKER'),
 'UNDERDARK': ('Underdark Walker', '地底行者', '德鲁伊变体：地底行者（DScape）', 'MARKER'),
 'DUNGEON_CRASH': ('Dungeon Crasher', '地城横行者', '战士变体：地城横行者（DScape），2 级', 'MARKER'),
 'STAND_LEAP': ('Standing Leap', '旱地拔葱', '武僧变体：旱地拔葱（DScape），3 级', 'MARKER'),
 'WALL_RUN': ('Wall Runner', '飞檐走壁', '武僧变体：飞檐走壁（DScape），4 级', 'MARKER'),
 'SPIRIT_PAL': ('Spirits of the Paladin', '圣魂', '圣武士变体：圣魂（DScape），5 级', 'MARKER'),
 'NIMBLE': ('Nimble Fingers', '巧指', '游荡者变体：巧指（DScape），3 级', 'MARKER'),
 'SPELL_SHIELD': ('Spell Shield', '法术护盾', '术士变体：法术护盾（DScape）', 'MARKER'),
 'SUN_MOON': ('Sun and Moon Slots', '日月法术位', '法师变体：日月法师（DScape）', 'MARKER'),
 'HAZARD_SENSE': ('Hazard Trap Sense', '灾害陷阱感知', '野蛮人变体：陷阱感知用于自然灾害（Sand、Frost），3 级', 'MARKER'),
 'WASTE_DR': ('Wasteland Damage Reduction', '废土伤害减免', '野蛮人变体：废土伤害减免（Sand），8 级', 'MARKER'),
 'WASTE_SHAPE': ('Wild Shape (Wasteland Vermin)', '自然变身（废土害虫）', '德鲁伊变体：废土害虫形态（Sand），10 级', 'MARKER'),
 'WASTE_HUNTER': ('Wasteland Hunter', '废土猎人', '游侠变体：废土猎人（Sand），10 级', 'MARKER'),
 'COMP_LIST': ('Alternate Companion or Mount List', '替代伙伴／坐骑选单', '标记：动物伙伴或特殊坐骑改从环境专用名单选取', 'MARKER'),
 'CITY_SHAPE': ('City Shape', '城市化身', '德鲁伊变体：城市化身（City），5 级', 'MARKER'),
 'CROWD_WALKER': ('Crowd-Walker', '拥挤穿梭', '德鲁伊 2 级／游侠 7 级变体：拥挤穿梭（City）', 'MARKER'),
 'FEROCITY': ('Ferocity', '凶暴', '野蛮人变体：凶暴（City），1 级', 'MARKER'),
 'GO_GROUND': ('Go to Ground', '低调立场', '德鲁伊／斥候变体：低调立场（City），3 级', 'MARKER'),
 'HIDDEN_STALKER': ('Hidden Stalker', '潜伏者', '游侠 13 级／斥候 8 级变体：潜伏者（City）', 'MARKER'),
 'IRON_CON': ('Iron Constitution', '刚硬体力', '德鲁伊变体：刚硬体力（City），4 级：对疾病的豁免 +2', 'SAVE'),
 'RIPOSTE': ('Riposte', '反击（斥候）', '斥候变体：反击（City），1 级', 'MARKER'),
 'RIVAL_ORG': ('Rival Organization', '敌对组织', '游侠变体：敌对组织（City），1 级', 'MARKER'),
 'ROOF_DWELLER': ('Roof-Dweller', '顶上居民', '野蛮人变体：顶上居民（City），1 级', 'MARKER'),
 'STAND_FAST': ('Stand Fast', '坚守', '圣武士变体：坚守（City），5 级', 'MARKER'),
 'STREET_FIGHTER': ('Street Fighter', '街头战士', '野蛮人变体：街头战士（City），7 级', 'MARKER'),
 'URBAN_SENSE': ('Urban Sense', '城市感知', '德鲁伊变体：城市感知（City）：察言观色 +2', 'SKILL'),
 'VOICE_CITY': ('Voice of the City', '城市之声', '德鲁伊／游侠变体：城市之声（City），1 级', 'MARKER'),
 'AQUA1': ('Aquatic Speed I', '水生速度 I', '水生快速移动：游泳速度 +10 尺', 'SPEED'),
 'AQUA2': ('Aquatic Speed II', '水生速度 II', '水生快速移动：游泳速度再 +10 尺', 'SPEED'),
 'AQUA3': ('Aquatic Speed III', '水生速度 III', '水生快速移动：游泳速度再 +10 尺', 'SPEED'),
 'AQUA4': ('Aquatic Speed IV', '水生速度 IV', '水生快速移动：游泳速度再 +10 尺', 'SPEED'),
 'AQUA5': ('Aquatic Speed V', '水生速度 V', '水生快速移动：游泳速度再 +10 尺', 'SPEED'),
 'AQUA6': ('Aquatic Speed VI', '水生速度 VI', '水生快速移动：游泳速度再 +10 尺', 'SPEED'),
 'AQUA_STRIDE': ('Aquatic Woodland Stride', '水域穿林', '德鲁伊／游侠变体：水域穿林（Storm）', 'MARKER'),
 'WATER_WALK': ('Water Walking', '水上漂', '武僧变体：水上漂（Storm），4 级', 'MARKER'),
 'FROST_TERRAIN': ('Frostfell Terrain Mastery', '霜落地形掌握', '游荡者变体：霜落地形掌握（Frost），10 级：寒冷地形先攻 +2、速度 +10 尺', 'SPEED'),
}
# 新增专长的实际引用：Gives 里写 key 或已有专长号（数字字符串）

# ---------------------------------------------------------------- 变体
# (优先级组, ID, Label, Name, Desc, Class, Replaces, Gives[(key|num, level)], Excludes, extra)
NM = ' is not modelled.)'
V = []
def add(grp, rid, lab, name, desc, cls, rep, gives, excl='', extra=None):
    V.append(dict(grp=grp, rid=rid, label=lab, name=name, desc=desc, cls=cls, rep=rep, gives=gives, excl=excl, extra=extra or {}))

# ===== 组 0：有效果表的 =====
add(0, 'PHB2-01', 'BardicKnack', '吟游诗人变体：百变花招',
    '放弃逸闻知识。进行技能检定时，可用一半的吟游诗人等级代替技能等级。(The requirement of at least one rank in trained skills and the ban on taking 10 are not modelled.)',
    BARD, 'BARDIC_KNOWLEDGE', [('BARDIC_KNACK', 1)])
add(0, 'PHB2-14', 'DungeonSpecialist', '斥候变体：地城专家',
    '放弃快速移动与反射闪避。3 级起获得攀爬速度（陆地速度的一半），11 级起等于陆地速度；攀爬检定 +8（种族加值）；5 级起脚踏实地并紧贴墙壁时 AC +2、不被夹击。(The climb speeds assume a 30 ft. land speed. The light-weapon attack while climbing, the +2 AC next to a wall, and the loss of these abilities in medium or heavy armor or load are not modelled.)',
    SCOUT, 'FAST_MOVE;EVASION', [('DS_CLIMB1', 3), ('DS_WALL', 5), ('DS_CLIMB2', 11)])
add(0, 'CITY-07', 'IronConstitution', '德鲁伊变体：刚硬体力',
    '放弃抵抗自然诱惑。4 级起获得健胃专长，并且对疾病的强韧豁免 +2。',
    DRU, 'RESIST_NATURE', [('IRON_CON', 4), ('5329', 4)])
add(0, 'CITY-15', 'UrbanSense', '德鲁伊变体：城市感知',
    '放弃自然感知。察言观色检定 +2。(The +2 on Knowledge (local) checks is not modelled: that skill does not exist in this game.)',
    DRU, 'NATURE_SENSE', [('URBAN_SENSE', 1)])
add(0, 'STORM-01', 'AquaticFastMovementBarbarian', '野蛮人变体：水生快速移动',
    '放弃健步如飞，速度加值改加在游泳速度上：游泳速度 +10 尺（须有种族游泳速度）。(The requirement of a racial swim speed and the armor and load restriction are not modelled.)',
    BARB, 'FAST_MOVE', [('AQUA1', 1)])
add(0, 'STORM-03', 'AquaticFastMovementScout', '斥候变体：水生快速移动',
    '放弃快速移动，速度加值改加在游泳速度上：3 级游泳速度 +10 尺，11 级再 +10 尺（须有种族游泳速度）。(The requirement of a racial swim speed and the armor and load restriction are not modelled.)',
    SCOUT, 'FAST_MOVE', [('AQUA1', 3), ('AQUA2', 11)])
add(0, 'FROST-02', 'FrostfellTerrainMastery', '游荡者变体：霜落地形掌握',
    '10 级起可选的游荡者特殊能力：在寒冷地面上先攻 +2、陆地速度 +10 尺。(Frostfell regions that are not frozen ground, and the loss of the bonus in medium or heavy armor or load, are not modelled. Taking it uses up the rogue special ability choice of that level.)',
    ROG, 'BONUS_10', [('FROST_TERRAIN', 10)])
add(0, 'SAN-02', 'WastelandBarbarianFeat', '野蛮人变体：额外专长（废土）',
    '放弃精通直觉闪避。5 级获得一个额外专长，从以下名单选取：耐力、强韧加强、顽强、高温耐力、沙行者。(Burning Rage, Greater Heat Endurance, Resolve of Aretholl, Scorpion Focus and Self-Sufficient are not modelled.)',
    BARB, 'UNCANNY_DODGE2', [], '', {'PickTable': 'cls_pick_wasteland', 'PickGroup': 'WastelandBarbarian', 'PickCount': '1', 'PickFree': '0'})
for lab, cid, nm in [('Barbarian', BARB, '野蛮人'), ('Druid', DRU, '德鲁伊'), ('Fighter', FIG, '战士'), ('Paladin', PAL, '圣武士'), ('Ranger', RANG, '游侠')]:
    add(0, 'CITY-11', 'CityDweller' + lab, nm + '变体：在地的城市居民（翻滚）',
        '本职技能四换一：失去骑术，改以翻滚为本职技能。(The other three swaps are not modelled: Gather Information, Handle Animal, Knowledge (local), Knowledge (nature) and Survival do not exist in this game.)',
        cid, '', [], '', {'SkillAdd': '21', 'SkillDrop': '27'})
add(0, 'DS-10', 'TrapSpecialist', '游侠变体：陷阱专家',
    '放弃追踪与快速追踪。获得游荡者的寻找陷阱能力（可找出并解除高于 20 的陷阱，也能解除魔法陷阱），解除装置成为本职技能。',
    RANG, 'TRACK', [], '', {'SkillAdd': '2', 'TrapFind': '1', 'DisarmMagic': '1'})
add(0, 'CITY-16', 'UrbanTracker', '游侠变体：城市追踪者',
    '放弃追踪与快速追踪，改得城市追踪专长。(The tracking rules of the Urban Tracking feat are not modelled.)',
    RANG, 'TRACK', [('28555', 1)])

# ===== 组 1：PHB2 其余 =====
add(1, 'PHB2-02', 'ChargingSmite', '圣武士变体：冲锋痛击',
    '放弃特殊坐骑。5 级起，冲锋时用破邪斩命中邪恶目标，额外造成 2 乘圣武士等级点伤害；未命中则不消耗破邪斩。(The extra damage and the unspent smite on a miss are not modelled.)',
    PAL, 'MOUNT', [('CHARGING_SMITE', 5)])
add(1, 'PHB2-03', 'DistractingAttackRanger', '游侠变体：扰乱攻击',
    '放弃动物伙伴。4 级起，被你近战或远程击中的敌人，在你的盟友攻击它时视为被夹击，持续到你下一轮开始或它被盟友攻击；对免疫夹击者无效。(The flanking effect is not modelled.)',
    RANG, 'ANIMAL_COMPANION', [('DISTRACT_RANGER', 4)])
add(1, 'PHB2-04', 'SpontaneousRejuvenation', '德鲁伊变体：自发回春',
    '放弃自发转化召唤自然盟友。消耗一个已准备法术，标准动作：30 码内所有盟友（含自己）获得 3 轮快速恢复，每轮恢复等于该法术环数的生命，不叠加。(The healing aura is not modelled.)',
    DRU, 'SPONT_SUMMON', [('SPONT_REJUV', 1)])
add(1, 'PHB2-05', 'Shapeshift', '德鲁伊变体：自然化身',
    '放弃动物伙伴与之后所有变身能力。迅捷动作化为掠食者（1 级）、天空（5 级）、猛兽（8 级）、森林复仇者（12 级）、元素复仇者（16 级）形态，无次数限制。(The five forms are not modelled.)',
    DRU, 'ANIMAL_COMPANION;WILD_SHAPE;ELEMENTAL_SHAPE', [('SHAPESHIFT', 1)])
add(1, 'PHB2-07', 'ElusiveAttack', '战士变体：躲闪攻击',
    '放弃 6 级的战士奖励专长。6 级起可用全回合动作以最高攻击加值攻击一次，到下一轮行动前获得 +2 闪避 AC（11 级 +4，16 级 +6）。(The single full-round attack and the dodge bonus are not modelled.)',
    FIG, 'BONUS_6', [('ELUSIVE', 6)])
add(1, 'PHB2-08', 'Counterattack', '战士变体：反击',
    '放弃 12 级的战士奖励专长。12 级起可用全回合动作以最高攻击加值与敌人近战，到下一次行动前可直接反击一次。(The counterattack is not modelled.)',
    FIG, 'BONUS_12', [('COUNTERATTACK', 12)])
add(1, 'PHB2-09', 'OverpoweringAttack', '战士变体：会心一击',
    '放弃 16 级的战士奖励专长。16 级起可用全回合动作以最高攻击加值攻击，这次与下一次行动前其它攻击造成双倍伤害。(The double damage is not modelled.)',
    FIG, 'BONUS_16', [('OVERPOWER', 16)])
add(1, 'PHB2-10', 'AdrenalineBoost', '元戎变体：底力爆发',
    '放弃授意即动。4 级起每日一次，标准动作给予 30 尺内盟友相当于元戎等级的临时生命（低于一半生命者加倍），8/12/16/20 级每日次数 +1。(The temporary hit points and the uses per day are not modelled.)',
    MARSH, 'GRANT_MOVE', [('ADRENALINE', 4)])
add(1, 'PHB2-11', 'EclecticLearning', '战法师变体：学无定式',
    '放弃 3、6、11、16 级中某级的进阶学习。该级可将一个术士／法师法术（视为高一环）加入已知法术。(The extra known spell is not modelled.)',
    DUSK, 'ADVANCED_LEARNING', [('ECLECTIC', 3)])
add(1, 'PHB2-16', 'DecisiveStrike', '武僧变体：乾坤一击',
    '放弃疾风连击。全回合动作攻击一次，攻击 −2，命中则造成双倍伤害，到下轮开始前所有伤害也一样；震慑击 DC +2；5 级减值 −1，9 级无减值，11 级可攻击两次。(The double damage and the stunning fist bonus are not modelled.)',
    MONK, 'FLURRY', [('DECISIVE', 1)])
add(1, 'PHB2-18', 'ShieldOfBlades', '游荡剑客变体：剑刃之盾',
    '放弃闪避加值。5 级起，一回合内用至少两把轻武器攻击后，AC +2 盾牌加值到下回合开始，之后每 5 级 +1。(The shield bonus is not modelled.)',
    SWASH, 'SWASH_DODGE', [('SHIELD_BLADES', 5)])
add(1, 'PHB2-20', 'SpontaneousDomainCasting', '牧师变体：自发领域法术',
    '放弃自发转化治疗／伤害法术。可把已准备的法术转化为同级或更低的领域法术；准备法术时可把领域法术转化为同级治疗／伤害法术（只能择一）。(The spell conversion is not modelled.)',
    CLER, 'SPONT_CURE', [('SPONT_DOMAIN', 1)])
add(1, 'PHB2-21', 'FiendishFlamewreath', '邪术师变体：炼狱火环',
    '放弃炼狱活力。8 级起每日一次，自由动作点燃火环 2 分钟，用手持武器或肢体击中你的生物受到 1d6 火焰伤害（13 级 2d6，18 级 5d6）。(The fire aura is not modelled.)',
    WARLOCK, 'FIENDISH_RESILIENCE', [('FLAMEWREATH', 8)])
add(1, 'PHB2-22', 'DarkCompanion', '魔剑客变体：黑暗伙伴',
    '放弃魔宠。4 级起召唤一个无实体的黑豹幻影伙伴，与它相邻的敌人豁免与 AC −2。(The phantom companion is not modelled.)',
    HEXB, 'HEXBLADE_COMPANION', [('DARK_COMP', 4)])
add(1, 'PHB2-23', 'DeitysFavor', '天佑者变体：神之惠',
    '放弃神明武器的专精与特异。3 级起，施放天佑者法术时可让一名受影响盟友（含自己）获得环数三倍的临时生命，12 级起可给所有受影响盟友。(The temporary hit points are not modelled.)',
    FAVSOUL, 'DEITY_WEAPON', [('DEITY_FAVOR', 3)])

# ===== 组 2：DScape =====
add(2, 'DS-01', 'TrapKiller', '野蛮人变体：陷阱杀手',
    '放弃陷阱感知。3 级起可用生存（−5）寻找陷阱，找到后可用近战攻击检定解除含活动部件的陷阱，失败则触发。(The trap finding with Survival and the attack-roll disarming are not modelled: Survival does not exist in this game.)',
    BARB, 'TRAP_SENSE', [('TRAP_KILLER', 3)])
add(2, 'DS-03', 'MimicrySong', '吟游诗人变体：拟声歌曲',
    '放弃破咒曲。消耗一次吟唱，让 30 尺内盟友潜行检定 +2（每 5 级再 +2，20 级 +10），表演期间有效；需某项表演技能 3 级。(The bardic song is not modelled.)',
    BARD, 'COUNTERSONG', [('MIMICRY', 1)])
add(2, 'DS-04', 'DivineRestoration', '牧师变体：神圣复苏',
    '放弃一个领域的神赋力量（该领域法术仍可用）。3 级起可牺牲同级或更高的法术位，自发施放次级复原术、复原术与高等复原术。(The spontaneous casting is not modelled.)',
    CLER, 'DOMAIN_POWER', [('DIV_RESTORE', 3)])
add(2, 'DS-05', 'UnderdarkWalker', '德鲁伊变体：地底行者',
    '放弃荒野认同、穿林与抗自然诱惑。1 级虫类认同；2 级可全速穿过自然岩石土块；4 级对异怪类法术能力的豁免 +4。(The vermin empathy, the earth passage and the saving throw bonus against aberration spell-like abilities are not modelled.)',
    DRU, 'WILD_EMPATHY;WOODLAND_STRIDE;RESIST_NATURE', [('UNDERDARK', 1)])
add(2, 'DS-06', 'DungeonCrasher', '战士变体：地城横行者',
    '放弃 2 级与 6 级的战士奖励专长。2 级起对陷阱的攻击 AC 与豁免 +2、破门破墙力量检定 +5，冲撞将人撞入墙造成 4d6 加力量调整值二倍伤害；6 级加值 +4／+10，伤害 8d6 加力量调整值三倍。(The bonuses and the slam damage are not modelled.)',
    FIG, 'BONUS_2;BONUS_6', [('DUNGEON_CRASH', 2)])
add(2, 'DS-07', 'StandingLeap', '武僧变体：旱地拔葱',
    '3 级起立定跳远不需助跑、DC 不加倍（6 级起跳高也是）。(The standing jump rules and the delayed fast movement progression (+10 ft. at 12th, +20 ft. at 18th) are not modelled.)',
    MONK, '', [('STAND_LEAP', 3)])
add(2, 'DS-08', 'WallRunner', '武僧变体：飞檐走壁',
    '放弃轻身坠。4 级起移动动作可跑上或冲下垂直表面至多 20 尺（6 级起每两级 +10 尺）。(The wall running is not modelled.)',
    MONK, 'SLOW_FALL', [('WALL_RUN', 4)])
add(2, 'DS-09', 'SpiritPaladin', '圣武士变体：圣魂',
    '放弃特殊坐骑。5 级起可召唤治愈之魂、战斗之魂（11 级）、英勇之魂（16 级）、逝者之魂（20 级）协助，每种每日一次。(The summoned spirits are not modelled.)',
    PAL, 'MOUNT', [('SPIRIT_PAL', 5)])
add(2, 'DS-11', 'NimbleFingers', '游荡者变体：巧指',
    '放弃 3 级的陷阱感知 +1，改在 6 级获得陷阱感知 +1，之后每四级 +1；解除装置所需时间缩短。(The shortened disable device times are not modelled.)',
    ROG, 'TRAP_SENSE_3', [('NIMBLE', 3)])
add(2, 'DS-13', 'SpellShield', '术士变体：法术护盾',
    '放弃魔宠。受到伤害时可直觉动作牺牲一个法术位，专注检定 DC 15 加法术环数，成功则避免等于环数五倍的伤害。(The damage absorption is not modelled.)',
    SOR, 'FAMILIAR', [('SPELL_SHIELD', 1)], 'MetamagicSpecialist;DivineCompanion')
add(2, 'DS-14', 'SunMoonWizard', '法师变体：日月法师',
    '放弃魔宠。每级一个法术位可准备两个法术，分日、月：月法术只能在地下或夜间地表施放，日法术只能在地表昼间施放。(The sun and moon spell slots are not modelled.)',
    WIZ, 'FAMILIAR', [('SUN_MOON', 1)], 'IntuitiveMagic')

# ===== 组 3：Sand =====
add(3, 'SAN-01', 'WastelandTrapSense', '野蛮人变体：废土陷阱感知',
    '放弃陷阱感知的普通加值：3 级起，陷阱感知的加值改用于对抗废土自然灾害（熔岩池、滑沙、软土等）的反射豁免与 AC。(The hazard saving throw and AC bonuses are not modelled.)',
    BARB, 'TRAP_SENSE', [('HAZARD_SENSE', 3)], 'FrostfellHazardSense')
add(3, 'SAN-03', 'WastelandDamageReduction', '野蛮人变体：废土伤害减免',
    '放弃 8 级的第三次每日狂暴（之后每日狂暴次数少一次）。8 级起对废土生物与险境的伤害减免 1/−，与野蛮人一般减免叠加。(The damage reduction against wasteland creatures and hazards is not modelled.)',
    BARB, 'RAGE_USE_8', [('WASTE_DR', 8)])
add(3, 'SAN-06', 'WastelandWildShape', '德鲁伊变体：自然变身（废土害虫）',
    '放弃 10 级时第四次每日自然变身（之后每日少一次）。10 级起可变成小型至大型的废土害虫（盐水游者、巨型蚁狮、巨型白蚁、巨蝎、巨型蜘蛛）。(The vermin forms are not modelled.)',
    DRU, 'WILD_SHAPE_USE_10', [('WASTE_SHAPE', 10)])
add(3, 'SAN-07', 'WastelandCompanions', '德鲁伊变体：废土动物伙伴表',
    '动物伙伴改从废土名单选取（1 级：蝙蝠、骆驼、飞鼬蜥、郊狼、驴、猎鹰、角蜥、鬣狗、月枭、薮猫、蛇、翼猫、秃鹫；高等级有更多）。(The wasteland companion list is not modelled.)',
    DRU, '', [('COMP_LIST', 1)], 'AquaticCompanions;PolarCompanionsDruid;UrbanCompanionDruid')
add(3, 'SAN-10', 'WastelandHunter', '游侠变体：废土猎人',
    '放弃 10 级的新宿敌。10 级起选一种废土原生的已有宿敌类型：对其武器伤害骰、唬骗、聆听、察言观色、侦察、生存检定 +2，对其特殊能力的豁免 +2，物理攻击有 2/− 的伤害减免。(The hunter bonuses are not modelled.)',
    RANG, 'FOE_10', [('WASTE_HUNTER', 10)], 'RivalOrganization')
add(3, 'SAN-11', 'WastelandMount', '圣武士变体：废土特殊坐骑选单',
    '特殊坐骑可选双门齿兽或战争骆驼。(The special mount list is not modelled.)',
    PAL, '', [('COMP_LIST', 5)], 'AquaticMount;WarMegalocerosMount')

# ===== 组 4：City =====
add(4, 'CITY-01', 'CityShape', '德鲁伊变体：城市化身',
    '5 级起，自然变身改为：8 级中型或小型昆虫（取代大型动物），11 级超小型昆虫或动物，12 级昆虫或动物群集（取代植物），15 级大型昆虫或动物（取代巨型动物）。(The insect and swarm forms are not modelled.)',
    DRU, '', [('CITY_SHAPE', 5)])
add(4, 'CITY-03', 'CrowdWalkerDruid', '德鲁伊变体：拥挤穿梭',
    '放弃穿林。穿过拥挤之处不必多花一格移动，并且无视轻度碎片地形，重度碎片地形视为轻度。(The crowded and debris terrain rules are not modelled.)',
    DRU, 'WOODLAND_STRIDE', [('CROWD_WALKER', 2)], 'DruidSandwalker;AquaticWoodlandStrideDruid')
add(4, 'CITY-03', 'CrowdWalkerRanger', '游侠变体：拥挤穿梭',
    '放弃穿林。穿过拥挤之处不必多花一格移动，并且无视轻度碎片地形，重度碎片地形视为轻度。(The crowded and debris terrain rules are not modelled.)',
    RANG, 'WOODLAND_STRIDE', [('CROWD_WALKER', 7)], 'RangerSandwalker;AquaticWoodlandStrideRanger')
add(4, 'CITY-04', 'Ferocity', '野蛮人变体：凶暴',
    '放弃狂暴与 14 级不屈意志等。每日一次迅捷启动凶暴：力量与敏捷 +4（11 级 +6，20 级 +8），持续 4 加体质调整值轮，结束后恶心；30 尺内远程攻击 −2。(The ferocity bonuses, the sickened condition at the end and the later improvements are not modelled.)',
    BARB, 'RAGE;INDOMITABLE_WILL', [('FEROCITY', 1)], 'WhirlwindRage;BoarTotemRage')
add(4, 'CITY-05', 'GoToGroundDruid', '德鲁伊变体：低调立场',
    '放弃无痕步。藏身在城市里时，除非用魔法否则找不出来（连城市追踪也自动失败）。(The hiding rules are not modelled.)',
    DRU, 'TRACKLESS', [('GO_GROUND', 3)], 'DruidSandwalker')
add(4, 'CITY-05', 'GoToGroundScout', '斥候变体：低调立场',
    '放弃无痕步。藏身在城市里时，除非用魔法否则找不出来（连城市追踪也自动失败）。(The hiding rules are not modelled.)',
    SCOUT, 'TRACKLESS', [('GO_GROUND', 3)])
add(4, 'CITY-06', 'HiddenStalkerRanger', '游侠变体：潜伏者',
    '放弃视线躲藏。移动速度超过一半时躲藏不受 −5，对方刚移开注意力再躲藏也不受 −10，可借 5 尺内的人当掩蔽；之后的强化改为只在城市里直接获得视线躲藏。(The hiding rules are not modelled.)',
    RANG, 'HIDE_IN_PLAIN_SIGHT', [('HIDDEN_STALKER', 13)])
add(4, 'CITY-06', 'HiddenStalkerScout', '斥候变体：潜伏者',
    '放弃视线躲藏。移动速度超过一半时躲藏不受 −5，对方刚移开注意力再躲藏也不受 −10，可借 5 尺内的人当掩蔽；之后的强化改为只在城市里直接获得视线躲藏。(The hiding rules are not modelled.)',
    SCOUT, 'HIDE_IN_PLAIN_SIGHT', [('HIDDEN_STALKER', 8)])
add(4, 'CITY-08', 'Riposte', '斥候变体：反击',
    '放弃突袭及其后续能力。被某对手攻击后的下一轮，对其额外造成 1d6 伤害（每四级 +1d6）；3 级起造成反击伤害后对该对手 AC +1 表现加值（每四级 +1）。(The riposte damage and AC bonus are not modelled.)',
    SCOUT, 'SKIRMISH', [('RIPOSTE', 1)])
add(4, 'CITY-09', 'RivalOrganization', '游侠变体：敌对组织',
    '放弃宿敌。宿敌对象改为组织（公会、秘密结社、皇室等）：对其唬骗、威吓、收集信息、知识（本地）、察言观色 +2，对成员 AC +2；5 级起每五级可再选一个组织。(The rival organizations are not modelled.)',
    RANG, 'FAVORED_ENEMY', [('RIVAL_ORG', 1)], 'WastelandHunter')
add(4, 'CITY-10', 'RoofDweller', '野蛮人变体：顶上居民',
    '放弃快速移动。获得顶上步行者专长；6 级起额外专长可选顶上跃者且无需先决条件。(The Roofwalker and Roof-Jumper feats are not modelled.)',
    BARB, 'FAST_MOVE', [('ROOF_DWELLER', 1)])
add(4, 'CITY-12', 'StandFast', '圣武士变体：坚守',
    '放弃特殊坐骑。5 级起每日两项能力各一次（11 级两次、18 级三次）：让 20 尺内盟友的一种豁免加你的神恩加值；或把神恩加值加到抵抗冲撞、卸武、擒抱、破武、绊摔的对抗上。(The grace sharing is not modelled.)',
    PAL, 'MOUNT', [('STAND_FAST', 5)], 'ChargingSmite;SpiritPaladin')
add(4, 'CITY-13', 'StreetFighter', '野蛮人变体：街头战士',
    '放弃伤害减免。7 级冲锋或攻击迟滞对手时重击范围 +1，10 级可转 90 度冲锋，13 级可冲锋穿过盟友，16 级冲锋可移动四倍速度，19 级冲锋顺势斩。(The charge rules are not modelled.)',
    BARB, 'DAMAGE_REDUCTION', [('STREET_FIGHTER', 7)])
add(4, 'CITY-14', 'UrbanCompanionDruid', '德鲁伊变体：城市伙伴',
    '放弃动物伙伴。改得一个更小更聪明的类魔宠伙伴：有效等级同德鲁伊等级，最大生命为主人的 3/4，1 级起可与同类动物交谈，7 级主人也可。(The familiar-like urban companion is not modelled.)',
    DRU, 'ANIMAL_COMPANION', [('COMP_LIST', 1)], 'WastelandCompanions;AquaticCompanions;PolarCompanionsDruid')
add(4, 'CITY-14', 'UrbanCompanionRanger', '游侠变体：城市伙伴',
    '放弃动物伙伴。改得一个更小更聪明的类魔宠伙伴：有效等级为游侠等级一半，最大生命为主人的 3/4，1 级起可与同类动物交谈，7 级主人也可。(The familiar-like urban companion is not modelled.)',
    RANG, 'ANIMAL_COMPANION', [('COMP_LIST', 4)], 'PolarCompanionsRanger')
add(4, 'CITY-17', 'VoiceOfTheCityDruid', '德鲁伊变体：城市之声',
    '放弃荒野认同。凭肢体语言与语调，不懂语言也能沟通：简单词句自动转达，复杂内容需 d20 加有效职业等级加感知（理解）或魅力（表达）；语言成为本职技能。(The communication checks are not modelled.)',
    DRU, 'WILD_EMPATHY', [('VOICE_CITY', 1)])
add(4, 'CITY-17', 'VoiceOfTheCityRanger', '游侠变体：城市之声',
    '放弃荒野认同。凭肢体语言与语调，不懂语言也能沟通：简单词句自动转达，复杂内容需 d20 加有效职业等级加感知（理解）或魅力（表达）；语言成为本职技能。(The communication checks are not modelled.)',
    RANG, 'WILD_EMPATHY', [('VOICE_CITY', 1)])

# ===== 组 5：Storm / Frost =====
add(5, 'STORM-02', 'AquaticFastMovementMonk', '武僧变体：水生快速移动',
    '放弃快速移动，速度加值改加在游泳速度上：3 级起每三级游泳速度 +10 尺，至 18 级 +60 尺（须有种族游泳速度）。(The requirement of a racial swim speed and the armor and load restriction are not modelled.)',
    MONK, 'FAST_MOVE', [('AQUA1', 3), ('AQUA2', 6), ('AQUA3', 9), ('AQUA4', 12), ('AQUA5', 15), ('AQUA6', 18)])
add(5, 'STORM-04', 'AquaticWoodlandStrideDruid', '德鲁伊变体：穿林（水域）',
    '放弃穿林：改为穿过困难水中地形（浅水珊瑚、海藻床、冰水混合水域）不受阻（须有种族游泳速度）。(The difficult water terrain rules are not modelled.)',
    DRU, 'WOODLAND_STRIDE', [('AQUA_STRIDE', 2)], 'DruidSandwalker;CrowdWalkerDruid')
add(5, 'STORM-05', 'AquaticWoodlandStrideRanger', '游侠变体：穿林（水域）',
    '放弃穿林：改为穿过困难水中地形（浅水珊瑚、海藻床、冰水混合水域）不受阻（须有种族游泳速度）。(The difficult water terrain rules are not modelled.)',
    RANG, 'WOODLAND_STRIDE', [('AQUA_STRIDE', 7)], 'RangerSandwalker;CrowdWalkerRanger')
add(5, 'STORM-06', 'WaterWalking', '武僧变体：水上漂',
    '放弃轻身坠。4 级起可迅速走过一小段水面（4 级 20 尺，之后每两级 +10 尺，至 18 级 90 尺），距离可分摊两个连续回合。(The water walking is not modelled.)',
    MONK, 'SLOW_FALL', [('WATER_WALK', 4)], 'WallRunner')
add(5, 'STORM-07', 'AquaticMount', '圣武士变体：特殊坐骑（水生）',
    '水生圣武士的特殊坐骑可选海马（小型体型可选海豚）。(The seahorse and dolphin mounts are not modelled.)',
    PAL, '', [('COMP_LIST', 5)], 'WastelandMount;WarMegalocerosMount')
add(5, 'STORM-08', 'AquaticCompanions', '德鲁伊变体：水生动物伙伴表',
    '动物伙伴改从水生名单选取（1 级：梭鱼、鳗鱼、海豚、海蛇、海狮、海豹、鲨鱼、鳄龟、乌贼、黄貂鱼；高等级有更多）。(The aquatic companion list is not modelled.)',
    DRU, '', [('COMP_LIST', 1)], 'WastelandCompanions;PolarCompanionsDruid;UrbanCompanionDruid')
add(5, 'FROST-01', 'FrostfellHazardSense', '野蛮人变体：陷阱感知（霜落）',
    '3 级起陷阱感知的加值也适用于霜落自然灾害（雪崩、积雪裂隙等）的反射豁免与 AC。(The hazard saving throw and AC bonuses are not modelled.)',
    BARB, '', [('HAZARD_SENSE', 3)], 'WastelandTrapSense')
add(5, 'FROST-03', 'WarMegalocerosMount', '圣武士变体：战争角鹿坐骑',
    '铁冰骑士可召唤战争角鹿作特殊坐骑（骑术检定 +2 环境加值，聆听与侦察 +1）。(The war megaloceros mount is not modelled.)',
    PAL, '', [('COMP_LIST', 5)], 'WastelandMount;AquaticMount')
add(5, 'FROST-04', 'PolarCompanionsDruid', '德鲁伊变体：霜落动物伙伴表',
    '动物伙伴改从霜落名单选取（4 级：黑熊、叉角马、雪豹、狼獾等；高等级有北极熊、剑齿虎、猛犸等）。(The frostfell companion list is not modelled.)',
    DRU, '', [('COMP_LIST', 1)], 'WastelandCompanions;AquaticCompanions;UrbanCompanionDruid')
add(5, 'FROST-04', 'PolarCompanionsRanger', '游侠变体：霜落动物伙伴表',
    '动物伙伴改从霜落名单选取（4 级：黑熊、叉角马、雪豹、狼獾等；高等级有北极熊、剑齿虎、猛犸等）。(The frostfell companion list is not modelled.)',
    RANG, '', [('COMP_LIST', 4)], 'UrbanCompanionRanger')

# ---------------------------------------------------------------- 效果表（key -> 行）
# fork_feat_gift：Feat Land Fly Swim Climb DR Run RunCheck GrantFly GrantClimb GrantSwim GrantBurrow Regen
GIFT_H = 'Feat Land Fly Swim Climb DR Run RunCheck GrantFly GrantClimb GrantSwim GrantBurrow Regen'.split()
def gift(key, **kw):
    r = dict.fromkeys(GIFT_H[1:], '0'); r.update(kw); return (key, [r[c] for c in GIFT_H[1:]])
GIFT = [gift('DS_CLIMB1', GrantClimb='15'), gift('DS_CLIMB2', GrantClimb='30')] + [gift('AQUA%d' % i, Swim='10') for i in range(1, 7)]
EFFECTS = {
    'fork_feat_gift': (GIFT_H, GIFT),
    'fork_feat_skill': ('Feat Skill Amount'.split(), [('DS_CLIMB1', ['37', '8']), ('URBAN_SENSE', ['30', '2'])]),
    'fork_feat_save': ('Feat SaveType Bonus Pnp'.split(), [('IRON_CON', ['3', '2', '1'])]),
    'fork_feat_terrain': ('Feat Terrain Kind Amount'.split(), [('FROST_TERRAIN', ['Frozen', 'Initiative', '2']), ('FROST_TERRAIN', ['Frozen', 'Speed', '10'])]),
    'fork_skillsub': ('Feat Skill UseSkill Mode Class Div'.split(), [('BARDIC_KNACK', ['****', '****', 'Level', '1', '2'])]),
}

# ---------------------------------------------------------------- 待補（ID Feat NeedKind Description）
TODO = [
 ('PHB2-01', 'BARDIC_KNACK', 'RULE', '百变花招：须有至少 1 级技能才可代替（受训技能），且不可取 10；fork_skillsub 未带这两条限制'),
 ('PHB2-02', 'CHARGING_SMITE', 'SCRIPT', '冲锋时破邪斩命中额外 2×圣武士等级伤害，未命中不消耗破邪斩'),
 ('PHB2-03', 'DISTRACT_RANGER', 'SCRIPT', '命中后让目标对盟友视为被夹击（到下一轮开始或被盟友攻击）'),
 ('PHB2-04', 'SPONT_REJUV', 'SCRIPT', '消耗已准备法术：30 码内盟友 3 轮快速恢复（每轮回复法术环数）；fork_aura／fork_feat_gift.Regen 只能给自己'),
 ('PHB2-05', 'SHAPESHIFT', 'fork_form', '自然化身五种形态（掠食者 1、天空 5、猛兽 8、森林复仇者 12、元素复仇者 16）的 fork_form 行：外观、体型、属性、天生武器、飞行速度等，fork_form 表不交付；原书数值已在原文，逐形态资料待 J 引擎接口'),
 ('PHB2-07', 'ELUSIVE', 'SCRIPT', '全回合动作最高 BAB 单次攻击，到下轮前 +2 闪避 AC（11 级 +4、16 级 +6）'),
 ('PHB2-08', 'COUNTERATTACK', 'SCRIPT', '全回合动作近战，下次行动前可对敌人近战直接反击一次'),
 ('PHB2-09', 'OVERPOWER', 'SCRIPT', '全回合动作最高 BAB 攻击，该次与下次行动前其它攻击造成双倍伤害'),
 ('PHB2-10', 'ADRENALINE', 'SCRIPT', '标准动作：30 尺内盟友得元戎等级临时生命（低于半血加倍），每日 1/2/3/4/5 次（4/8/12/16/20 级），持续 1 分钟/级'),
 ('PHB2-11', 'ECLECTIC', 'SPELL', '3/6/11/16 级把一个术士／法师法术（视为高一环）加入已知法术，须由玩家选法术（fork_spelllist 需要具体法术行）'),
 ('PHB2-14', 'DS_WALL', 'SCRIPT', '5 级起脚踏实地且与墙相邻：AC +2、不因夹击给对手攻击加值；穿中重甲或中重载失去；也未做「攀爬中可用轻武器攻击」与攀爬 +8 之外的 MM 攀爬规则'),
 ('PHB2-14', 'DS_CLIMB1', 'RULE', '攀爬速度 15 尺是按 30 尺陆地速度写死；中重甲、中重载失去攀爬速度未做'),
 ('PHB2-16', 'DECISIVE', 'SCRIPT', '全回合动作最高 BAB 攻击（−2，5 级 −1，9 级 0），命中双倍伤害至下轮开始前，震慑击 DC +2，11 级可对不同目标攻击两次；同时放弃疾风连击'),
 ('PHB2-18', 'SHIELD_BLADES', 'SCRIPT', '回合内用至少两把轻武器攻击后 AC +2 盾牌加值（10/15/20 级 +3/+4/+5）到下回合开始；穿中重甲或中重载失去'),
 ('PHB2-20', 'SPONT_DOMAIN', 'SCRIPT', '已准备法术转化为同级或更低的领域法术；准备时领域法术可转为同级治疗／伤害法术（二选一）'),
 ('PHB2-21', 'FLAMEWREATH', 'fork_aura', '每日一次自由动作点燃火环 2 分钟：被手持武器或肢体击中时对攻击者 1d6 火焰（13 级 2d6、18 级 5d6），长武器无效；火炬亮度'),
 ('PHB2-22', 'DARK_COMP', 'SCRIPT', '4 级起 24 小时与 100gp 材料创造无实体黑豹幻影伙伴：相邻敌人豁免与 AC −2，速度同主人，不可造成夹击；视为法术（等级为魔剑客等级 1/4），被解除 24 小时后重现'),
 ('PHB2-23', 'DEITY_FAVOR', 'SCRIPT', '施放天佑者法术时让一名受影响盟友（含自己）得 3×法术环数临时生命，持续 1 分钟/环；12 级起可给全部受影响盟友；不叠加'),
 ('DS-01', 'TRAP_KILLER', 'SKILL', '3 级起用生存（−5）寻找陷阱、攻击检定近战解除含活动部件的陷阱（失败触发）；本作无生存技能。fork_variant 的 TrapFind／SearchSkill 需要生存那一行才能写'),
 ('DS-03', 'MIMICRY', 'fork_aura', '用吟唱次数让 30 尺内盟友潜行 +2（每 5 吟游诗人等级再 +2，20 级 +10），持续表演有效；需表演技能 3 级；破咒曲是 BardSongs(257) 的内建选项，无独立槽'),
 ('DS-04', 'DIV_RESTORE', 'SPELL', '3 级起牺牲同级或更高的法术位自发施放次级复原术、复原术（7 级）、高等复原术（13 级）；仍须消耗材料；需 spells.2da 行与自发规则'),
 ('DS-05', 'UNDERDARK', 'SCRIPT', '虫类认同（1 级）、全速穿过自然岩土（2 级）、对异怪类法术能力豁免 +4（4 级，条件性：fork_feat_save 只能按法术／学派指定）'),
 ('DS-06', 'DUNGEON_CRASH', 'SCRIPT', '对陷阱攻击 AC 与豁免 +2/+4、破门破墙力量检定 +5/+10、冲撞撞墙伤害 4d6+2×力量调整值（6 级 8d6+3×）'),
 ('DS-07', 'STAND_LEAP', 'RULE', '立定跳远无需助跑、DC 不加倍（6 级跳高同）；穿甲或中重载失去；同时快速移动改为 12 级 +10 尺、18 级 +20 尺（本变体未替换快速移动槽，也未做延后）'),
 ('DS-08', 'WALL_RUN', 'SCRIPT', '移动动作跑上或冲下垂直表面至多 20 尺（6 级起每两级 +10 尺，至多自己速度），每回合一次，不能在天花板'),
 ('DS-09', 'SPIRIT_PAL', 'fork_summon', '圣魂四种（治愈 5、战斗 11、英勇 16、逝者 20）：治愈之魂=2×圣疗点数的治疗池；战斗之魂=盟友攻击伤害 +1/4 级神圣加值；英勇之魂=DR 10/−、顽强、圣疗自由动作；逝者之魂=快速医疗 10 与复活'),
 ('DS-10', 'TRAP_SPECIALIST', 'NOTE', '已用 TrapFind／DisarmMagic／SkillAdd 写成：放弃的追踪槽 TRACK 为 SCRIPT 标记，快速追踪也一并算在内（本变体没有专长，无标记专长）'),
 ('DS-11', 'NIMBLE', 'SCRIPT', '解除装置所需时间：简单移动动作、棘手标准动作、困难一整轮、非常困难 1d4 轮；陷阱感知 6 级起改每四级 +1（最高 +4）；fork_variant.DisarmSeconds 只有单一秒数'),
 ('DS-13', 'SPELL_SHIELD', 'SCRIPT', '直觉动作牺牲法术位吸收伤害：专注 DC 15+法术环数，成功吸收 5×环数点伤害，每轮一次'),
 ('DS-14', 'SUN_MOON', 'SCRIPT', '每个 1 环以上法术位可准备日、月两个法术：月法术只能在地下或夜间地表，日法术只能在地表昼间；用了一个另一个划掉；fork_spellpick 不表达'),
 ('SAN-01', 'HAZARD_SENSE', 'SCRIPT', '陷阱感知加值用于废土自然灾害（熔岩池、滑沙、软土）的反射豁免与 AC，需要地形灾害来源标记'),
 ('SAN-02', 'PICK', 'FEAT', '额外专长名单里本作没有的：燃烧狂暴、精通高温耐力、阿瑞法尔的决断、蝎之专注、自救（Self-Sufficient 无专长行）；已放进名单的：耐力 2568、强韧加强 14、顽强 3297、高温耐力 28554、沙行者 28553'),
 ('SAN-03', 'WASTE_DR', 'fork_reduction', '对废土生物与险境的 DR 1/−，需要「废土生物」种族／外观清单；并且每日少一次狂暴'),
 ('SAN-06', 'WASTE_SHAPE', 'fork_form', '10 级起变成小到大型的废土害虫（盐水游者、巨型蚁狮、巨型白蚁、巨蝎、巨型蜘蛛）；fork_form 表不交付，也未做第四次每日变身的 −1'),
 ('SAN-07', 'COMP_LIST', 'COMPANION', '废土动物伙伴名单（1 级：蝙蝠、骆驼、飞鼬蜥、郊狼、驴、猎鹰、角蜥、鬣狗、月枭、薮猫、蛇、翼猫、秃鹫；4 级 鳄鱼等；7、10、13、15 级…）：fork_variant.CompanionList 要伙伴表行号，原版没有这些生物'),
 ('SAN-10', 'WASTE_HUNTER', 'fork_foe', '10 级对已选宿敌类型下的一种废土原生生物：武器伤害骰、唬骗、聆听、察言观色、侦察、生存 +2，其特殊能力豁免 +2，物理攻击 DR 2/−'),
 ('SAN-11', 'COMP_LIST', 'COMPANION', '特殊坐骑可选双门齿兽、战争骆驼（要坐骑蓝图与坐骑表行号）'),
 ('CITY-01', 'CITY_SHAPE', 'fork_form', '8 级中小型昆虫、11 级超小型昆虫或动物、12 级昆虫／动物群集、15 级大型昆虫／动物；取代大型动物、植物、巨型动物形态；fork_form 表不交付'),
 ('CITY-03', 'CROWD_WALKER', 'RULE', '拥挤地形移动、轻度碎片无视、重度碎片视为轻度；fork_feat_terrain 没有这种地形'),
 ('CITY-04', 'FEROCITY', 'fork_rage', '凶暴：力量与敏捷 +4（11 级 +6、20 级 +8），持续 4+体质（5/6+）轮，结束后恶心（有健胃只 −1），30 尺内远程命中 −2，迅捷启动可在先攻前启动并加敏捷到先攻；14 级迅捷位移（闪避 AC 与反射 +1，起身迅捷不引发借机）、17 级坚强凶暴；fork_rage 没有敏捷栏'),
 ('CITY-05', 'GO_GROUND', 'SCRIPT', '藏身（lay low）于城市时，除魔法外找不到；城市追踪自动失败'),
 ('CITY-06', 'HIDDEN_STALKER', 'SKILL', '移动超过半速不 −5 躲藏、对方刚移开注意力再躲藏不 −10、可借 5 尺内的人当掩蔽；强化后只在城市直接得视线躲藏'),
 ('CITY-08', 'RIPOSTE', 'fork_precision', '被某对手攻击后的下一轮对其额外 1d6（每四级 +1d6，同偷袭，30 尺内）；3 级起造成该伤害后对其 AC +1 表现加值（每四级 +1）；穿中重甲或中重载失去；fork_precision 的 Cond 没有「该对手上一轮攻击过我」'),
 ('CITY-09', 'RIVAL_ORG', 'SCRIPT', '宿敌对象为组织：对其唬骗、威吓、收集信息、知识（本地）、察言观色 +2，对成员 AC +2；5 级起每五级再选一个，所有加值再 +2'),
 ('CITY-10', 'ROOF_DWELLER', 'FEAT', '顶上步行者（Roofwalker）、顶上跃者（Roof-Jumper）两个 CS 专长在本作没有专长行；6 级起额外专长可选顶上跃者免先决'),
 ('CITY-11', 'SKILLS', 'SKILL', '另三对替换：收集资讯换驯养动物、知识（本地）换知识（自然）、察言观色换生存；本作没有收集资讯、驯养动物、知识（本地／自然）、生存技能行（只有察言观色 30）；现只写了翻滚换骑术'),
 ('CITY-12', 'STAND_FAST', 'SCRIPT', '每日各一次（11 级 2、18 级 3）：20 尺内盟友一项豁免加圣武士神恩加值，持续一轮；或神恩加值加到抵抗冲撞、卸武、擒抱、破武、绊摔的对抗上'),
 ('CITY-13', 'STREET_FIGHTER', 'SCRIPT', '冲锋或攻击迟滞对手重击范围 +1（7 级）、90 度转弯冲锋（10 级）、冲锋穿过盟友（13 级）、冲锋四倍速度（16 级）、冲锋顺势斩（19 级）；冲锋规则改写，非数据'),
 ('CITY-14', 'COMP_LIST', 'COMPANION', '城市伙伴：类魔宠伙伴（有效等级=德鲁伊等级或游侠等级一半，死亡不失经验、24 小时才可换，最大生命=主人 3/4，1 级可与同类动物说话，7 级主人可同类动物对话）；需蓝图'),
 ('CITY-15', 'URBAN_SENSE', 'SKILL', '知识（本地）+2：本作没有这个技能；察言观色 +2 已写成 fork_feat_skill'),
 ('CITY-16', '28555', 'SCRIPT', '用已有标记专长 28555（城市追踪）；城市环境追迹判定另见 ds_out/待补内容.tsv'),
 ('CITY-17', 'VOICE_CITY', 'fork_feat_lang', '城市之声：无共同语言也能沟通；简单词句自动，复杂需 d20+有效职业等级+感知（理解）／魅力（表达），DC 20（同字母系）或 30，精类、巨人、类人怪物 +5，元素 +10；语言成为本职技能（本作没有语言技能）；Spirit Shaman（灵魂巫医，PRC8 职业行 172 名称为 **SpiritShaman** 占位）没有写'),
 ('STORM-01', 'AQUA1', 'RULE', '须有种族游泳速度才可用；穿重甲或重载失去；fork_feat_gift.Swim 只加在已有的游泳速度上，所以没有游泳速度的角色选了会失去快速移动而没有补偿（需 Races 限制成有游泳速度的种族）'),
 ('STORM-02', 'AQUA1', 'RULE', '同 STORM-01；武僧每三级 +10 尺共 6 个专长 AQUA1-AQUA6'),
 ('STORM-03', 'AQUA1', 'RULE', '同 STORM-01；斥候 3 级、11 级各 +10 尺'),
 ('STORM-04', 'AQUA_STRIDE', 'RULE', '穿林用于困难水中地形（浅水珊瑚、海藻床、冰水混合水域、海藻垫），须有种族游泳速度；fork_feat_terrain 没有水中地形'),
 ('STORM-05', 'AQUA_STRIDE', 'RULE', '同 STORM-04'),
 ('STORM-06', 'WATER_WALK', 'SCRIPT', '4 级起以移动动作走过水面（4 级 20 尺，之后每两级 +10 尺至 18 级 90 尺），距离可分摊两回合；放弃轻身坠'),
 ('STORM-07', 'COMP_LIST', 'COMPANION', '水生圣武士特殊坐骑可选海马（Storm 第 153 页）；小体型可选海豚取代矮种马'),
 ('STORM-08', 'COMP_LIST', 'COMPANION', '水生动物伙伴名单（1 级：梭鱼、鳗鱼、海豚、海蛇、海狮、海豹、鲨鱼、鳄龟、乌贼、黄貂鱼；4、7、10、13、16、19 级…）'),
 ('FROST-01', 'HAZARD_SENSE', 'SCRIPT', '陷阱感知加值用于霜落自然灾害（雪崩、积雪裂隙）的反射豁免与 AC'),
 ('FROST-02', 'FROST_TERRAIN', 'RULE', '「寒冷地形」与「霜落地区」写成 fork_feat_terrain 的 Frozen 地形；穿中重甲或中重载失去未做；占用游荡者 10 级特殊能力名额用 BONUS_10 槽代替'),
 ('FROST-03', 'COMP_LIST', 'COMPANION', '战争角鹿坐骑（仅铁冰骑士）：大型动物，7d8+28，速度 50 尺，AC 14，抵撞 1d8+9，骑术 +2 环境加值；要坐骑蓝图'),
 ('FROST-04', 'COMP_LIST', 'COMPANION', '霜落动物伙伴名单（4 级起黑熊、叉角马、大型鲨…；7、10、13、16 级…）'),
]

# ---------------------------------------------------------------- 分配专长号
V_ORDER = sorted(range(len(V)), key=lambda i: (V[i]['grp'], i))
alloc = {}; nxt = [FIRST]; ovf = [OVF_FIRST]
def fid(key):
    if key not in alloc:
        if nxt[0] <= LAST: alloc[key] = nxt[0]; nxt[0] += 1
        else: alloc[key] = ovf[0]; ovf[0] += 1
    return alloc[key]
for i in V_ORDER:
    for k, lv in V[i]['gives']:
        if not k.isdigit(): fid(k)
# 效果表里引用但没被任何变体引用的 key 不会出现
def gives_str(v):
    g = ['%s@%d' % (k if k.isdigit() else alloc[k], lv) for k, lv in v['gives']]
    return ';'.join(g) if g else '****'
def inmain(v):
    return all(k.isdigit() or alloc[k] <= LAST for k, lv in v['gives'])
# 共用专长：只要主目录的任一变体用到，号码就在主目录；溢出变体若引用主目录里的专长号，也算溢出（专长表重复写没关系）
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System SkillAdd SkillDrop PickTable PickGroup PickCount PickFree TrapFind DisarmMagic'.split()
def us(s): return s.replace(' ', '_')
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)] + ['%d %s' % (i, ' '.join(c if c != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
def w(d, name, text): open(os.path.join(d, name), 'w', encoding='utf-8', newline='').write(text)
MERGED = set(re.findall(r'^\d+ (\S+) ', open(os.path.join(HERE, 'g11_variants', 'merged', 'fork_variant.2da'), encoding='utf-8').read(), re.M))
def vrow(v, here):
    x = v['extra']
    ex = [e for e in v['excl'].split(';') if e and (e in here or e in MERGED)]
    return [v['label'], us(v['name']), us(v['desc']), str(v['cls']), 'ALT', v['rep'] or '****', gives_str(v), '****', ';'.join(ex) or '****', '****'] + [x.get(c, '****') for c in HDR[10:]]

for d, is_main in ((OUT, True), (OVF, False)):
    vs = [V[i] for i in V_ORDER if inmain(V[i]) == is_main]
    if not vs and not is_main:
        for f in os.listdir(OVF): os.remove(os.path.join(OVF, f))
        continue
    w(d, 'fork_variant.2da', two_da(HDR, [vrow(v, {u['label'] for u in vs}) for v in vs]))
    used = []
    for v in vs:
        for k, lv in v['gives']:
            if not k.isdigit() and k not in used and ((alloc[k] <= LAST) == is_main): used.append(k)
    w(d, 'feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % ((alloc[k],) + FD[k]) for k in sorted(used, key=lambda k: alloc[k])))
    for tname, (head, rows) in EFFECTS.items():
        rr = [[str(alloc[k])] + r for k, r in rows if k in used]
        if rr: w(d, tname + '.2da', two_da(head, rr))
    # 变体里的非专长可引用的 key 都在 used 里；表里不在 used 的 key 被略去
    if any(v['extra'].get('PickTable') for v in vs):
        w(d, 'cls_pick_wasteland.2da', two_da('FeatLabel FeatIndex List GrantedOnLevel OnMenu'.split(), [
            ['Endurance', '2568', '1', '-1', '0'], ['GreatFort', '14', '1', '-1', '0'], ['FEAT_DIEHARD', '3297', '1', '-1', '0'],
            ['HeatEndurance', '28554', '1', '-1', '0'], ['Sandwalker', '28553', '1', '-1', '0']]))
    if is_main:
        w(d, 'fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), [[str(c), s, s, k, f, l] for c, s, k, f, l in SLOTS]))
# 待補
def feat_label(k):
    return str(alloc[k]) if k in alloc else k
w(OUT, '待補.tsv', 'ID\tFeat\tNeedKind\tDescription\r\n' + ''.join('%s\t%s\t%s\t%s\r\n' % (rid, feat_label(k), nk, d) for rid, k, nk, d in TODO))
nm = sum(1 for v in V if inmain(v)); no = len(V) - nm
print('variants main %d overflow %d ; feats main %d (%d-%d) overflow %d' % (nm, no, nxt[0] - FIRST, FIRST, nxt[0] - 1, ovf[0] - OVF_FIRST))
