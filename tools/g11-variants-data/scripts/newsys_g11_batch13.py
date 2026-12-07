"""G11 批次 13（12-07 夜）：接口 603／609／610／613 引擎做好后的资料表。输出到 g11_variants/manual13/。
python -X utf8 -I -B newsys_g11_batch13.py
只写效果表（不新增专长、不新增变体）：专长号都是已有的。
"""
import os
import sys
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'g11_variants', 'manual13')
os.makedirs(OUT, exist_ok=True)

def wr(name, head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)]
    for i, r in enumerate(rows):
        assert len(r) == len(head), (name, r)
        out.append(' '.join([str(i)] + [str(x) if str(x) != '' else '****' for x in r]))
    open(os.path.join(OUT, name + '.2da'), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')

# ---- 613 fork_feat_move（J2 ApiLevel 315）：Feat Kind Feet Cond ----
# 水生快速移动（Storm 变体.txt）：野蛮人 不穿甲／轻甲／中甲、不重负；武僧 不穿甲、不中负／重负；斥候 不穿甲或轻甲、不中负／重负。
# 29016 三个职业共用一个专长，只能取最宽的（野蛮人）armor:medium；武僧／斥候的第二档起（29017、29111～29114）用 armor:light;load:light。
# 须种族本来就有游泳速度 → swimmer。引擎只有 load:light（Normal 以内），野蛮人的「重负才失效」没法单列，不写负重条件。
SW_LIGHT = 'armor:light;load:light;swimmer'
wr('fork_feat_move', ['Feat', 'Kind', 'Feet', 'Cond'], [
    (29016, 'Swim', 10, 'armor:medium;swimmer'),
    (29017, 'Swim', 10, SW_LIGHT), (29111, 'Swim', 10, SW_LIGHT), (29112, 'Swim', 10, SW_LIGHT),
    (29113, 'Swim', 10, SW_LIGHT), (29114, 'Swim', 10, SW_LIGHT),
    # 地城专家（PHB2）：攀爬速度＝陆地一半（3 级）、＝陆地（11 级）；中甲、重甲或负重失去
    (29011, 'Climb', 'half', 'armor:light;load:light'), (29013, 'Climb', 'land', 'armor:light;load:light'),
    # 霜落地形掌握 29018 的寒冷地面先攻 +2／速度 +10 早已在 fork_feat_terrain（别处），这里不再给，免得速度加两次
    # 地底骑士（CC）：基础速度 +10
    (29066, 'Land', 10, ''),
    # 需求 613 剩余（ApiLevel 325）：水上行走（距离上限未做，Feet 只能写 1）、飞檐走壁 4 级 20 尺（6 级起每两级 +10 尺没有对应专长，未做）
    (29116, 'WaterWalk', 1, ''), (29040, 'WallRun', 20, ''),
    # 德鲁伊复仇者健步如飞（UA）：同野蛮人，重甲时没有（重负也没有，引擎写不出「只有重负」）
    (28937, 'Land', 10, 'armor:medium'),
    (28854, 'Land', 10, 'armor:light;load:light'),   # 半身人图腾师 8 级（MoI）
])

# 拥挤穿梭（City）：无视拥挤与轻度碎片（重度视为轻度这一点无法单列，Rubble 整个无视）
wr('fork_feat_terrain', ['Feat', 'Terrain', 'Kind', 'Amount'], [(29101, 'Crowd', 'Ignore', ''), (29101, 'Rubble', 'Ignore', '')])

# ---- 609 ----
wr('fork_feat_conceal', ['Feat', 'Percent', 'Light', 'MinHD'], [
    (28860, 20, 'Dim', ''),    # 提夫林魂能师 3 级：魂能光辉期间 A12 的 RADIANCE_ITEM 给标记专长 28860（LABEL TieflingRadianceShroud），非明亮处隐蔽 20%
    (28993, 50, 'Dim', ''),    # 阴影塑造者 20 级：照明通常给予隐蔽之处获得全隐蔽（50%）
])
wr('fork_hide_rule', ['Feat', 'Place', 'MinHD'], [
    (28992, 'Any', ''),        # 阴影塑造者 15 级：视线躲藏无需自然环境
    (29104, 'Urban', ''),      # 潜伏者：城市里直接获得视线躲藏
    (28603, 'Natural', ''),    # 半身人德鲁伊 13 级：任何自然环境躲藏
])
wr('fork_visionhd', ['Feat', 'MinHD', 'DarkVision', 'LowLightMult', 'BlindSense'], [
    (28852, 0, 0, 2, 0),       # 半身人图腾师 1 级：昏暗视觉
    (28855, 0, 60, 0, 0),      # 提夫林魂能师 1 级：黑暗视觉 60 尺
])
wr('fork_feat_gift', ['Feat', 'GrantTelepathy'], [(28857, 100)])   # 提夫林魂能师 7 级：100 尺心灵感应

# ---- 603 fork_companion_mod：Variant Assoc Row Stat Value Param（Variant＝fork_variant 的 Label）----
rows = []
for v, typ in (('EarthCompanion', None), ('SubGoliathDruidL6', 'Elemental')):
    rows += [(v, 'Companion', '', 'Str', 2, ''), (v, 'Companion', '', 'Dex', -2, ''), (v, 'Companion', '', 'NatAC', 3, ''),
             (v, 'Companion', '', 'Burrow', 10, ''), (v, 'Companion', '', 'DR', 5, 'magic')]
    if typ: rows.append((v, 'Companion', '', 'Type', 0, typ))
rows.append(('EarthCompanion', 'Companion', '', 'Level', -3, ''))
rows.append(('SubHalfOrcDruidL1', 'Companion', '', 'Feat', 40, ''))   # 健壮 Toughness＝feat.2da 行 40
wr('fork_companion_mod', ['Variant', 'Assoc', 'Row', 'Stat', 'Value', 'Param'], rows)

# ---- 610 fork_auraeffect（Variant 栏，ApiLevel 314）----
H = ['Label', 'Feat', 'Template', 'Radius', 'Target', 'Save', 'SaveType', 'DC', 'Effect', 'Param', 'Period', 'Variant']
wr('fork_auraeffect', H, [
    ('PaladinOfFreedomResolve', '', '', 10, 'ally;self', '', '', '', 'save:mind', 4, 'round', 'PaladinOfFreedom'),
    ('PaladinOfLibertyAura', '', '', 10, 'ally;self', '', '', '', 'save:mind', 4, 'round', 'PaladinOfLiberty'),
    # 友伴之反射闪避（CC，需求 610 ApiLevel 329）：5 尺内同伴得到闪避专长（feat.2da 206）
    ('FriendsEvasionAura', 29071, '', 5, 'ally', '', '', '', 'feat:206', '', 'round', ''),
])
# ---- 607 fork_rage（J3 盘点：fork_rage 各列是在标准狂暴 +4 Con／+2 Will／−2 AC 之上的增减）----
wr('fork_rage', ['Feat', 'Str', 'Con', 'Will', 'AC', 'Fatigue', 'Duration', 'Trigger', 'Ref', 'AttackPenalty', 'ExtraAttack', 'Evasion'], [
    (28501, 2, 0, 0, -1, 0, 0, '', 0, -1, 0, 0),
    (28861, 0, 0, 0, 0, 0, 2, 'Class:0:3', 0, 0, 0, 0),   # 野猪图腾（UA）：3 级起狂暴多 2 轮   # 歌利亚野蛮人 1 级：狂暴时变大型：力量额外 +2、AC 与命中 −1（体型本身没变）
])
# ---- 606 第一批（J3 bcdccb10）----
wr('fork_precision', ['Feat', 'Dice', 'Cond', 'Energy'], [
    (29105, '1d6', 'VsAttacker', ''),        # 还击：对上一轮打过自己的敌人 +1d6（每四级 +1d6 与 AC 加值没做）
    (28521, '1d6', 'Unarmed,Align:Evil', ''),  # 神圣打击：徒手对邪恶 +1d6（算善良破 DR 没做）
])
wr('fork_charge', ['Feat', 'Need', 'LevelClass', 'EachLevelFlat'], [
    (29019, 5, 6, 2),                         # 冲锋破邪斩：带着破邪斩冲锋，圣武士每级 +2 伤害（未命中保留破邪斩没做）
])
# ---- 608（J3 盘点：专长给的减免＝fork_reduction Kind=feat）----
wr('fork_reduction', ['Kind', 'Id', 'Amount', 'Bypass', 'Check'], [
    ('feat', 28522, 1, 'adamantine', ''),   # 奥术地缚（矮人术士）：DR 1/精金
    ('feat', 28523, 2, 'adamantine', ''),
    # 野猪图腾：野蛮人减免比正常高 1（7 级 2/-，之后每 3 级 +1）；引擎取最大值，所以逐档写总值
    ('feat', 28517, 2, '-', ''), ('feat', 28862, 3, '-', ''), ('feat', 28863, 4, '-', ''), ('feat', 28864, 5, '-', ''), ('feat', 28865, 6, '-', ''),
      # 岩肤（歌利亚野蛮人）：DR 2/精金（10／13／16／19 级各 +2 没做）
])
# ---- 604（J2 说明：fork_spont 一列一个 To 法术）----
# ---- 611／615 现有表可填的（J2：fork_magic Kind DC；fork_spellac）----
# fork_magic：DivAwareDC（28978 预言 DC +1）早已有，不重复
wr('fork_spellac', ['Feat', 'Bonus', 'Class', 'Start', 'Every'], [(29077, 1, 0, 3, 3), (29077, 1, 8, 3, 3)])   # 法术感知（J2 966a3649）：野蛮人／游荡者 3 级 +1，之后每 3 级 +1，两职业相加
# ---- 605 技能精纯挑选窗（J6 zh-api-beholder 21423be7，ApiLevel 488）----
wr('fork_skillmastery', ['Feat', 'Count', 'AddInt', 'ClassOnly', 'Prefix'], [
    (28586, 3, 1, 1, ''),                    # 半精灵游侠 13 级：技能精纯，挑 3＋智力调整值个本职技能取 10
    (27319, '', '', '', 'OW_MASTER_SKILL_'), # 掘探者技能精纯（别线的专长，J6 要求这里一并填）
])
# ---- 617 医疗之池（J6 92affa99，ApiLevel 490）：每日点数＝Mult×(Plus＋等级)，Classes＝牧师（职业行 2）----
wr('fork_healpool', ['Feat', 'Mult', 'Plus', 'Classes'], [(29062, 5, 1, 2)])
wr('fork_spont', ['Feat', 'Class', 'From', 'To', 'Level', 'ToSchool', 'ToDescriptor', 'ToList'], [
    (29036, 2, '', 97, '', '', '', ''), (29036, 2, '', 152, '', '', '', ''), (29036, 2, '', 70, '', '', '', ''),
    (29074, 10, '', '', '', 'D', '', 'Wiz_Sorc'),   # 自发预言（法师）：法术位转成同级或更低的法师／术士表预言系法术
])
print('manual13 完成')
# ---- 607 狂战士之力（PHB2；J3 5defb86f 的 HPBelow）：现有生命低于 5×野蛮人等级时力量 +4、豁免 +2、AC -2；11、20 级力量再 +2、豁免再 +1。减免 2/- 与狂暴期间的行动限制没做 ----
_HP = 'HPBelow:0:5'
FEAT_GRANT = [
    # 606 剑刃之盾（PHB2；J3 603e0179）：两手各持轻型武器时 AC 盾牌加值 +2，之后每 5 级 +1（同类型只取最高）；原书要先用两把攻击过，这里持着就算
    (29029, 'AC', 'shield', 2, 'TwoLight'), (29029, 'AC', 'shield', 3, 'TwoLight;Class:60:10'),
    (29029, 'AC', 'shield', 4, 'TwoLight;Class:60:15'), (29029, 'AC', 'shield', 5, 'TwoLight;Class:60:20'),
    (28519, 'Str', '', 4, _HP), (28519, 'AllSaves', '', 2, _HP), (28519, 'AC', '', -2, _HP),
    (28519, 'Str', '', 2, _HP + ';Class:0:11'), (28519, 'AllSaves', '', 1, _HP + ';Class:0:11'),
    (28519, 'Str', '', 2, _HP + ';Class:0:20'), (28519, 'AllSaves', '', 1, _HP + ';Class:0:20'),
]
# 614（J3）：图腾显现·狼（CC）生存检定 +2（技能行 39）
# 额外已知法术（S 线同名表，A 併表）：精灵通才魔法每级多一个、战法师学无定式 3 级一个（视为高一环）
wr('fork_spellpick', ['Class', 'Level', 'Feat', 'Count', 'Lists', 'LevelAdd'], [(10, '', 28496, 1, 'OWN', ''), (62, 3, 29027, 1, 'Wiz_Sorc', 1)])

# 复仇者德鲁伊的狂暴次数（Feat Class Level MinLevel Uses；德鲁伊＝职业行 3）
wr('fork_featlevel', ['Feat', 'Class', 'Level', 'MinLevel', 'Uses'], [(29102, 0, 0, 4, 1), (29102, 0, 0, 8, 1), (29102, 0, 0, 12, 1), (29102, 0, 0, 16, 1), (29102, 0, 0, 20, 1), (28936, 3, 0, 6, 1), (28936, 3, 0, 11, 1), (28936, 3, 0, 16, 1), (29026, 59, 0, 8, 1), (29026, 59, 0, 12, 1), (29026, 59, 0, 16, 1), (29026, 59, 0, 20, 1), (29057, 0, 0, 10, 1), (29057, 0, 0, 13, 1), (29057, 0, 0, 16, 1), (29057, 0, 0, 19, 1), (29108, 6, 0, 11, 1), (29108, 6, 0, 18, 1), (28537, 10, 0, 10, 1), (28537, 10, 0, 15, 1), (28537, 10, 0, 20, 1), (28537, 10, 0, 25, 1), (28537, 10, 0, 30, 1), (28537, 10, 0, 35, 1), (28537, 10, 0, 40, 1), (29095, 5, 0, 2, 1), (29095, 5, 0, 3, 1), (29095, 5, 0, 4, 1), (29095, 5, 0, 5, 1), (29095, 5, 0, 6, 1), (29095, 5, 0, 7, 1), (29095, 5, 0, 8, 1), (29095, 5, 0, 9, 1), (29095, 5, 0, 10, 1), (29095, 5, 0, 11, 1), (29095, 5, 0, 12, 1), (29095, 5, 0, 13, 1), (29095, 5, 0, 14, 1), (29095, 5, 0, 15, 1), (29095, 5, 0, 16, 1), (29095, 5, 0, 17, 1), (29095, 5, 0, 18, 1), (29095, 5, 0, 19, 1), (29095, 5, 0, 20, 1), (29095, 5, 0, 21, 1), (29095, 5, 0, 22, 1), (29095, 5, 0, 23, 1), (29095, 5, 0, 24, 1), (29095, 5, 0, 25, 1), (29095, 5, 0, 26, 1), (29095, 5, 0, 27, 1), (29095, 5, 0, 28, 1), (29095, 5, 0, 29, 1), (29095, 5, 0, 30, 1), (29095, 5, 0, 31, 1), (29095, 5, 0, 32, 1), (29095, 5, 0, 33, 1), (29095, 5, 0, 34, 1), (29095, 5, 0, 35, 1), (29095, 5, 0, 36, 1), (29095, 5, 0, 37, 1), (29095, 5, 0, 38, 1), (29095, 5, 0, 39, 1), (29095, 5, 0, 40, 1), (29082, 5, 0, 2, 1), (29082, 5, 0, 3, 1), (29082, 5, 0, 4, 1), (29082, 5, 0, 5, 1), (29082, 5, 0, 6, 1), (29082, 5, 0, 7, 1), (29082, 5, 0, 8, 1), (29082, 5, 0, 9, 1), (29082, 5, 0, 10, 1), (29082, 5, 0, 11, 1), (29082, 5, 0, 12, 1), (29082, 5, 0, 13, 1), (29082, 5, 0, 14, 1), (29082, 5, 0, 15, 1), (29082, 5, 0, 16, 1), (29082, 5, 0, 17, 1), (29082, 5, 0, 18, 1), (29082, 5, 0, 19, 1), (29082, 5, 0, 20, 1), (29082, 5, 0, 21, 1), (29082, 5, 0, 22, 1), (29082, 5, 0, 23, 1), (29082, 5, 0, 24, 1), (29082, 5, 0, 25, 1), (29082, 5, 0, 26, 1), (29082, 5, 0, 27, 1), (29082, 5, 0, 28, 1), (29082, 5, 0, 29, 1), (29082, 5, 0, 30, 1), (29082, 5, 0, 31, 1), (29082, 5, 0, 32, 1), (29082, 5, 0, 33, 1), (29082, 5, 0, 34, 1), (29082, 5, 0, 35, 1), (29082, 5, 0, 36, 1), (29082, 5, 0, 37, 1), (29082, 5, 0, 38, 1), (29082, 5, 0, 39, 1), (29082, 5, 0, 40, 1), (28534, 10, 0, 10, 1), (28534, 10, 0, 15, 1), (28534, 10, 0, 20, 1), (28534, 10, 0, 25, 1), (28534, 10, 0, 30, 1), (28534, 10, 0, 35, 1), (28534, 10, 0, 40, 1)])

# ---- UA 偏好自然环境（巡林客）：每种环境一个标记专长，站在该地形时 躲藏5 聆听6 潜行8 侦察17 生存39 与知识自然51（地下用知识地城52）+2 ----
# 引擎地形没有森林／沙漠的亚种之分：寒带沙漠（冻原）用 Frozen，温带与热带沙漠用 Desert，森林合成一个。Terrain 条件要 zh-api-combat。
ENV = [(28866, 'Aquatic', '水生'), (28867, 'Frozen', '寒带沙漠(冻原)'), (28868, 'Desert', '温带与热带沙漠'), (28869, 'Forest', '森林'),
       (28870, 'Hills', '丘陵'), (28871, 'Marsh', '湿地'), (28872, 'Mountain', '山地'), (28873, 'Plains', '平原'), (28874, 'Underground', '地下')]
wr('fork_feat_skill', ['Feat', 'Skill', 'Amount', 'Cond'], [(29058, 39, 2, '')])
# 加值放 fork_feat_grant：需求 699 只有这张表按「同一专长挑了几次」相乘（接在上面 fork_feat_grant 的行后面）
ENV_GRANT = [(f, 'Skill:%d' % sk, '', 2, 'Terrain:' + t) for f, t, _ in ENV for sk in (5, 6, 8, 17, 39, 52 if t == 'Underground' else 51)]
wr('fork_feat_grant', ['Feat', 'Item', 'Type', 'Amount', 'Cond'], FEAT_GRANT + ENV_GRANT)
wr('ow_pick_ran_env', ['FeatIndex'], [(f,) for f, _, _ in ENV])
# 巡林客的宿敌是 1／5／10／15／20 级的职业奖励专长名额：另开 BONUSFEAT 槽收走，名额改给环境自选
wr('fork_vslot', ['Class', 'Slot', 'Name', 'Kind', 'Feats', 'Levels'], [(7, 'FE_BONUS', 'FE_BONUS', 'BONUSFEAT', '', '1;5;10;15;20')])
_fp = os.path.join(OUT, 'feats.tsv')
_ft = open(_fp, encoding='utf-8').read().splitlines()
for f, t, zh in ENV:
    if not any(l.split(chr(9))[0] == str(f) for l in _ft):
        _ft.append(chr(9).join([str(f), 'Favored Environment ' + t, '偏好环境：' + zh, '偏好自然环境巡林客：身处%s时躲藏、聆听、潜行、侦察、生存与知识(%s)检定+2' % (zh, '地城' if t == 'Underground' else '自然'), 'MARKER', '', '']))
open(_fp, 'w', encoding='utf-8', newline=chr(10)).write(chr(10).join(_ft) + chr(10))

# ---- 奥术特技（CM／PHB2 游荡剑客；需求 733 的 Rounds）：五个自选标记专长，各给一个迅捷类法术 ----
STUNT = [(28890, 'Blur', '朦胧术', 3208), (28891, 'Expeditious Retreat', '脚底抹油', 456), (28892, 'Feather Fall', '羽落术', 20278),
         (28893, 'Jump', '跳跃术', 2070), (28894, 'Spider Climb', '蛛行术', 20473)]
wr('ow_pick_swb_stunt', ['FeatIndex'], [(f,) for f, _, _, _ in STUNT])
_fp = os.path.join(OUT, 'feats.tsv')
_ft = open(_fp, encoding='utf-8').read().splitlines()
for f, en, zh, _ in STUNT:
    if not any(l.split(chr(9))[0] == str(f) for l in _ft):
        _ft.append(chr(9).join([str(f), 'Arcane Stunt: ' + en, '奥术特技：' + zh,
                                '奥术特技：以迅捷动作施放%s，持续1轮（11级2轮，20级3轮）。所有特技合计每日1＋智力调整值次。' % zh, 'MARKER', '', '']))
open(_fp, 'w', encoding='utf-8', newline=chr(10)).write(chr(10).join(_ft) + chr(10))

# ---- 617 fork_spelllike（J6 ApiLevel 474）：诅咒破除者（CM 完美巫师）移除诅咒每周 1 次，6 级起每三级多 1 次；一级一行，次数相加 ----
import sys as _s
_s.path.insert(0, os.path.join(HERE, 'g11_variants', 'spells'))
import gen_forms as _gf
import pool_spells as _ps
wr('fork_spelllike', ['Spell', 'AtWill', 'Uses', 'CL', 'Swift', 'Variant', 'Req', 'Per', 'Pool', 'Feat', 'Rounds'],
   [(146, '****', 1, 'Paladin', '****', 'CurseBreaker', 'Paladin:%d' % n, 'week', '****', '****', '****') for n in (6, 9, 12, 15, 18)] +
   [(sp, a, '****', '****', sw, v, req, '****', '****', '****', '****') for sp, a, sw, v, req in _gf.spelllike_rows()] +
   [(sp, '****', uses, cl, '****', v, req, '****', pool, '****', '****') for sp, uses, cl, v, req, pool in _ps.spelllike_rows() + _ps.BORROW] +
   [(sp, '****', '1+INT', '60', 1, 'ArcaneStunt', '****', '****', 'g11_stunt', f, '1;60:11=2;60:20=3') for f, _, _, sp in STUNT])

# ---- 变体主动能力（spells/，法术行 21753 起）：动作种类 ----
wr('fork_spellaction', ['Feat', 'Spell', 'School', 'Cost', 'Uses', 'Local'], [('', 21753, '', 'Standard', '', ''), ('', 21754, '', 'Free', '', ''), ('', 21755, '', 'Free', '', ''), ('', 21756, '', 'FullRound', '', ''), ('', 21757, '', 'FullRound', '', ''), ('', 21758, '', 'FullRound', '', ''), ('', 21759, '', 'Standard', '', ''), ('', 21760, '', 'Standard', '', ''), ('', 21761, '', 'Free', '', ''), ('', 21762, '', 'Free', '', ''), ('', 21763, '', 'Standard', '', ''), ('', 21764, '', 'Immediate', '', ''), ('', 21765, '', 'Immediate', '', ''), ('', 21766, '', 'Standard', '', ''), ('', 21767, '', 'Swift', '', ''), ('', 21768, '', 'Standard', '', ''), ('', 21769, '', 'Immediate', '', ''), ('', 21770, '', 'Immediate', '', ''), ('', 21771, '', 'Immediate', '', ''), ('', 21772, '', 'Immediate', '', ''), ('****', 21773, '****', 'Swift', '****', '****'), ('****', 21774, '****', 'Swift', '****', '****'), ('****', 21775, '****', 'Swift', '****', '****'), ('****', 21776, '****', 'Swift', '****', '****'), ('****', 21777, '****', 'Swift', '****', '****'), ('****', 21778, '****', 'Swift', '****', '****'), ('****', 21779, '****', 'Swift', '****', '****'), ('****', 21780, '****', 'Swift', '****', '****'), ('****', 21781, '****', 'Swift', '****', '****'), ('****', 21782, '****', 'Standard', '****', '****'), ('****', 21783, '****', 'Standard', '****', '****'), ('****', 21784, '****', 'Standard', '****', '****'), ('****', 21785, '****', 'Standard', '****', '****'), ('****', 21786, '****', 'Standard', '****', '****'), ('****', 21787, '****', 'Standard', '****', '****'), ('****', 21788, '****', 'Standard', '****', '****'), ('****', 21789, '****', 'Standard', '****', '****'), ('****', 21790, '****', 'Standard', '****', '****'), ('****', 21791, '****', 'Standard', '****', '****'), ('****', 21792, '****', 'Standard', '****', '****'), ('****', 21813, '****', 'Swift', '****', '****'), ('****', 21814, '****', 'Swift', '****', '****'), ('****', 21815, '****', 'Swift', '****', '****'), ('****', 21816, '****', 'Swift', '****', '****'), ('****', 21817, '****', 'Swift', '****', '****'), ('****', 21818, '****', 'Swift', '****', '****'), ('****', 21819, '****', 'Free', '****', '****'), ('****', 21820, '****', 'Immediate', '****', '****'), ('****', 21821, '****', 'Immediate', '****', '****'), ('****', 21822, '****', 'FullRound', '****', '****'), ('****', 21823, '****', 'Standard', '****', '****'), ('****', 21824, '****', 'Free', '****', '****'), ('****', 21825, '****', 'Free', '****', '****'), ('****', 21826, '****', 'Free', '****', '****'), ('****', 21827, '****', 'Free', '****', '****'), ('****', 21828, '****', 'Free', '****', '****'), ('****', 21829, '****', 'Free', '****', '****'), ('****', 21830, '****', 'Free', '****', '****'), ('****', 21831, '****', 'Free', '****', '****'), ('****', 21832, '****', 'Free', '****', '****'), ('****', 21833, '****', 'Swift', '****', '****'), ('****', 21834, '****', 'Swift', '****', '****'), ('****', 21835, '****', 'Swift', '****', '****'), ('****', 21836, '****', 'Swift', '****', '****'), ('****', 21837, '****', 'Swift', '****', '****'), ('****', 21838, '****', 'Free', '****', '****'), ('****', 21839, '****', 'Free', '****', '****'), ('****', 21840, '****', 'Standard', '****', '****')])
# 直觉动作的能力：让引擎在别人的回合也问得到
wr('fork_reaction', ['Event', 'Kind', 'Id', 'Cost'], [('Any', 'Feat', 29063, 'Immediate'), ('Any', 'Feat', 29064, 'Immediate'), ('Any', 'Feat', 29108, 'Immediate'), ('Any', 'Feat', 29102, 'Immediate')])   # Kind Feat：专长发动的能力不在法术位里，填 Spell 引擎列不出来
# 超魔专家（PHB2，需求 733）
wr('fork_metafast', ['Feat', 'Uses'], [(28542, '3+INT')])
# 变体歌曲（需求 740-1：一套 fork_song，按 Label 起唱）
wr('fork_song', ['Label', 'Pool', 'Feat', 'Level', 'Perform', 'Concentrate', 'Rounds', 'Linger', 'Range', 'Refrain', 'Script'],
   [('zh_g11_awe', '****', 29098, 1, 3, 0, 0, 0, 60, 0, 'zh_g11_sawe'), ('zh_g11_mimic', '****', 29035, 1, 3, 0, 0, 0, 30, 0, 'zh_g11_smimic'),
    ('zh_g11_fortify', '****', 29061, 3, 6, 1, 20, 0, 30, 0, 'zh_g11_sfort'),
    ('zh_g11_spbreak', '****', 29118, 1, 0, 0, 3, 0, 30, 0, 'zh_g11_sbreak')])
# 神之惠：施法后脚本（需求 740-9）
wr('fork_aftercast', ['Feat', 'Script'], [(29033, 'zh_g11_favor')])
# 自然化身（PHB2）：形态、天生武器、随意的类法术
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'g11_variants', 'spells'))
import gen_forms
wr('fork_form', gen_forms.FORM_COLS, gen_forms.form_rows())
wr('fork_natural', gen_forms.NATURAL_COLS, gen_forms.natural_rows())
