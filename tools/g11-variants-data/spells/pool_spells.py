"""变体的“无专长”主动能力：由 fork_spelllike 给（同组共用次数 Pool）。法术行固定编号（A 配的段）。
每组：(起始行, 脚本, 射程, 目标, 动作, 职业等级要求, 变体, Pool, 每日次数公式, [(Label 后缀, 名称, 说明)])。"""
ABIL = {'STR': '力量', 'DEX': '敏捷', 'CON': '体质', 'INT': '智力', 'WIS': '感知', 'CHA': '魅力'}


def _boost(who, cn, keys):
    return [('BOOST_%s_%s' % (who, k), '%s：%s' % (cn, ABIL[k]), '每日一次：%s+4，持续每职业等级1分钟。' % ABIL[k]) for k in keys]


GROUPS = [
    (21782, 'zh_g11_boost', 'P', '0x01', 'Standard', 'Paladin:11', 'VariantPaladin', 'g11_divinemight', '1', _boost('PAL', '神圣力量', ('STR', 'WIS', 'CHA'))),
    (21785, 'zh_g11_boost', 'P', '0x01', 'Standard', 'Ranger:11', 'VariantRanger', 'g11_natureblessing', '1', _boost('RAN', '自然祝福', ('CON', 'DEX', 'WIS'))),
    (21788, 'zh_g11_eward', 'T', '0x03', 'Standard', 'Wizard:1', 'AbjurerEnergyWard', 'g11_energyward', '1',
     [('EWARD_' + k, '抵抗能量：' + n, '超自然能力，标准动作接触：1小时内获得%s抗力（5＋防护师等级×1.5），不与法术叠加。每日一次。' % n)
      for k, n in (('ACID', '强酸'), ('COLD', '寒冷'), ('ELEC', '电击'), ('FIRE', '火焰'), ('SONI', '音波'))]),
    # 延长段 21813–21872（A 配）
    (21813, 'zh_g11_boost', 'P', '0x01', 'Swift', 'Wizard:1', 'TransmuterAugmentAttribute', 'g11_augment', '1+Wizard/5',
     [('BOOST_TRA_' + k, '提升属性：' + ABIL[k], '特异能力，迅捷动作：%s+2增强加值，持续每变化师等级1分钟。每日1次，每5级再加1次。' % ABIL[k])
      for k in ('STR', 'DEX', 'CON', 'INT', 'WIS', 'CHA')]),
    (21819, 'zh_g11_presci', 'P', '0x01', 'Free', 'Wizard:1', 'DivinerForeknowledge', 'g11_prescience', '1+Wizard/5',
     [('PRESCIENCE', '预知', '特异能力，自由动作（掷骰前决定）：下一次攻击、豁免、技能或属性检定加智力调整值的洞察加值。每日1次，每5级再加1次。')]),
    (21820, 'zh_g11_standdef', 'P', '0x01', 'Immediate', 'Paladin:5', 'StandFast', 'g11_standdef', '1+Paladin/11+Paladin/18',
     [('STANDDEF', '坚守：抵抗', '直觉动作：到下个回合前，你抵抗冲撞、卸武、擒抱、破武、绊摔的对抗检定加上魅力调整值（神恩）。每日1次，11级2次，18级3次（与豁免那半分开算）。')]),
]


def spell_rows():
    """(行号, 脚本, 射程, 目标, 动作, Label 后缀, 名称, 说明)"""
    return [(start + i, sc, rng, tt, act, suf, name, desc) for start, sc, rng, tt, act, _, _, _, _, subs in GROUPS for i, (suf, name, desc) in enumerate(subs)]


def spelllike_rows():
    """(Spell, Uses, CL, Variant, Req, Pool)"""
    return [(start + i, uses, req.split(':')[0], var, req, pool) for start, _, _, _, _, req, var, pool, uses, subs in GROUPS for i in range(len(subs))]


# 现成法术直接给（不占新行）：(Spell, Uses, CL, Variant, Req, Pool)
BORROW = [
    (538, '1', 'Paladin/2', 'VariantPaladin', 'Paladin:16', '****'),           # 圣剑术
    (126, '1', 'Ranger/2', 'VariantRanger', 'Ranger:13', 'g11_healtouch'),     # 医疗之触：中和毒素
    (147, '1', 'Ranger/2', 'VariantRanger', 'Ranger:13', 'g11_healtouch'),     # 或移除疾病
    (62, '1', 'Ranger/2', 'VariantRanger', 'Ranger:16', '****'),               # 行动自如
]


# 有专长、固定行号的能力：(行, 专长, 脚本, 射程, 目标, 敌对, 动作, 每日次数, 名称, 说明)
FIXED = [
    (21821, 29102, 'zh_g11_ferocity', 'P', '0x01', 0, 'Immediate', 1, '凶暴', '特异能力，直觉动作：力量与敏捷+4（11级+6，20级+8），30尺内远程攻击-2，持续4（11级5，17级6）＋体质调整值轮；结束后恶心到遭遇结束（17级起不会）。14级起另有+1闪避AC与反射（17级+2）。'),
    (21822, 29024, 'zh_g11_counter', 'T', '0x02', 1, 'FullRound', 0, '反击', '整轮动作：以最高攻击加值近战攻击一次；到下个回合前，近战攻击你的敌人会吃你一次免费反击。'),
    (21823, 29021, 'zh_g11_rejuv', 'P', '0x01', 0, 'Standard', 0, '自发回春', '超自然能力，标准动作：放弃一个已准备的法术，30尺内盟友（含自己）获得3轮快速回复，每轮回复等于该法术环数，不叠加。'),
    (21824, 29098, 'zh_g11_songgo', 'P', '0x01', 0, 'Free', 0, '四面楚歌', '吟唱（耗一次吟游诗人歌曲）：30尺（8级60尺）内听得到的敌人意志豁免（DC＝表演检定）否则战栗，听不到后再1轮（14级5轮）；每个生物一天只掷一次；20级豁免失败还会惊惧1轮。需表演3级。'),
    (21825, 29035, 'zh_g11_songgo', 'P', '0x01', 0, 'Free', 0, '拟声歌曲', '吟唱（耗一次吟游诗人歌曲）：演唱期间30尺内盟友潜行+2，每5级再+2，20级+10。需表演3级。'),
    (21826, 29061, 'zh_g11_songgo', 'P', '0x01', 0, 'Free', 0, '壁垒赞歌', '类法术能力，吟唱（耗一次）：自己与30尺内盟友如受防护邪恶（对邪恶AC与豁免+2、免疫心灵影响），专注至多2分钟。需表演6级。'),
    (21827, 28537, 'zh_g11_esub', 'P', '0x01', 0, 'Free', 1, '能量转化', '超自然能力，施法前的自由动作：下一个带能量描述语（强酸、寒冷、电击、火焰、音波）的法术改用所选能量（描述语与伤害一起改）。每日次数＝每5级1次。'),
    (21833, 29095, 'zh_g11_dfist', 'P', '0x01', 0, 'Swift', 1, '龙拳', '迅捷动作，选强酸、寒冷、电击或火焰：本轮下一次徒手攻击命中时额外造成1d6该能量伤害（5级2d6，之后每5级+1d6），打空就浪费。每日次数＝武僧等级。'),
    (21838, 29082, 'zh_g11_soul', 'P', '0x01', 0, 'Free', 1, '扭魂打击', '超自然能力，攻击前宣告（自由动作，每轮一次）：本轮下一次徒手攻击命中时，活物强韧豁免（DC 10＋角色等级一半＋感知调整值），失败恶心1轮，成功反胃1轮；打空就浪费。构装与不死不受影响。每日次数＝武僧等级。'),
    (21839, 29118, 'zh_g11_songgo', 'P', '0x01', 0, 'Free', 0, '破法曲', '标准动作吟唱（耗一次吟游诗人歌曲），至多3轮：30尺内听得到的敌人施展有语言成分的法术有20%失败率。'),
    (21840, 28534, 'zh_g11_pwaura', 'P', '0x01', 0, 'Standard', 1, '保护灵光', '标准动作：智力调整值的偏斜AC与同值的抗力豁免加值，持续1分钟，直到第一次被攻击或第一次掷豁免为止（那一次仍有加值）。每日1次，每高5级多1次。'),
]

# FIXED 的子选单：母法术行 -> (子行起点, [(Label 后缀, 名称)])
FIXED_SUBS = {21833: (21834, [('Acid', '龙拳：强酸'), ('Cold', '龙拳：寒冷'), ('Electricity', '龙拳：电击'), ('Fire', '龙拳：火焰')]), 21827: (21828, [('Acid', '能量转化：强酸'), ('Cold', '能量转化：寒冷'), ('Electricity', '能量转化：电击'), ('Fire', '能量转化：火焰'), ('Sonic', '能量转化：音波')])}
