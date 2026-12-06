"""G11 职业变体真实资料：RotD 狗头人战士的 1／2／4 级与狗头人游荡者的 1／3／8 级替换等级（遊俠、法鱗吟遊詩人等要选宿敌／伙伴／施法的，还没做）。
输出 fork_vslot.2da、fork_variant.2da、fork_feat_ability.2da、fork_feat_hit.2da、fork_feat_skill.2da、fork_feat_speed.2da 与 g11_feats.tsv（给建包用：号、英文名、简中名、先决条件、Kind）。
专长号 28480–28559（工作流 §4）。用法：python newsys_g11_variants.py [输出目录]"""
import os
import sys

FIRST = 28480
FIGHTER = 4          # classes.2da 战士
ROGUE = 8            # classes.2da 游荡者
SKILL_SEARCH, SKILL_TRAP = 14, 2   # skills.2da 搜索、解除陷阱
KOBOLD = 215         # racialtypes.2da 狗头人
SHORTSPEAR = 58      # baseitems.2da 短矛
ARM_HEAVY, ARM_LIGHT, ARM_MED, DODGE = 2, 3, 4, 10

# 新专长：(英文名, 简中名, 先决条件, Kind)
FEATS = [('Kobold Spear Focus', '狗头人矛专攻', '狗头人战士替换等级', 'HIT'),
         ('Kobold Constitution Improvement', '狗头人体质提升', '狗头人战士替换等级', 'ABILITY'),
         ('Kobold Strength Improvement', '狗头人力量提升', '狗头人战士替换等级', 'ABILITY'),
         ('Kobold Quick Retreat', '狗头人快速撤退', '狗头人游荡者替换等级', 'SPEED'),
         ('Kobold Trap Insight I', '狗头人灵机寻阱 I', '狗头人游荡者替换等级', 'SKILL'),
         ('Kobold Trap Insight II', '狗头人灵机寻阱 II', '狗头人游荡者替换等级', 'SKILL'),
         ('Kobold Trap Insight III', '狗头人灵机寻阱 III', '狗头人游荡者替换等级', 'SKILL')]

# 采自 DeepSeek 草稿（ds_out，Claude 审过）的专长，用它草稿里的编号：{号: (英文名, 简中名, 先决条件, Kind)}
EXTRA_FEATS = {28498: ('Axe Focus', '斧头专攻', '石之族裔矮人战士替换等级', 'HIT'),
               28500: ('Blade Focus', '剑刃专攻', '天命族裔半精灵战士替换等级', 'HIT'),
               28504: ('Stone Foe', '石之宿敌', '石之族裔矮人战士替换等级', 'FOE'),
               28558: ('Underfoot Stride', '地下步伐', '龙之族裔狗头人游侠替换等级', 'TERRAIN')}
DWARF, HALFELF = 0, 4                       # racialtypes.2da
ORC, GIANT = 14, 18                         # Humanoid_Orc、Giant
BATTLEAXE, GREATAXE, HANDAXE, DWARVEN_WARAXE, LONGSWORD, RAPIER = 2, 18, 38, 108, 1, 51   # baseitems.2da（已对 PRC8 的 baseitems）

# 槽：(职业, 槽名, Kind, 专长, 等级)
SLOTS = [(FIGHTER, 'BONUS_1', 'BONUSFEAT', '', '1'), (FIGHTER, 'BONUS_2', 'BONUSFEAT', '', '2'), (FIGHTER, 'BONUS_4', 'BONUSFEAT', '', '4'),
         (FIGHTER, 'MEDIUM_ARMOR', 'PROF', str(ARM_MED), '1'), (FIGHTER, 'HEAVY_ARMOR', 'PROF', str(ARM_HEAVY), '1')]

# 变体：(标签, 英文名, 简中名, 英文说明, 简中说明, 职业, 取代的槽, 给的专长, 取代的职业等级, 生命骰, 额外栏)
V = []


def add(*a, extra=None, races=None):
    V.append(a + ({'Races': str(KOBOLD if races is None else races), **(extra or {})},))


add('KoboldFighter1', 'Kobold Fighter (level 1)', '狗头人战士（第 1 级）',
    'Replaces the first-level fighter bonus feat and the medium and heavy armor proficiencies with Kobold Spear Focus (+1 to hit with spears) and Dodge.',
    '取代战士第 1 级的额外专长与中甲、重甲擅长，换成狗头人矛专攻（矛类命中 +1）和闪避。',
    FIGHTER, 'BONUS_1;MEDIUM_ARMOR;HEAVY_ARMOR', '%d@1;%d@1' % (FIRST, DODGE), 1, 0)
add('KoboldFighter2', 'Kobold Fighter (level 2)', '狗头人战士（第 2 级）',
    'Replaces the second-level fighter bonus feat with Kobold Constitution Improvement (+2 Constitution).',
    '取代战士第 2 级的额外专长，换成狗头人体质提升（体质 +2）。',
    FIGHTER, 'BONUS_2', '%d@2' % (FIRST + 1), 2, 0)
add('KoboldFighter4', 'Kobold Fighter (level 4)', '狗头人战士（第 4 级）',
    'Replaces the fourth-level fighter bonus feat with Kobold Strength Improvement (+2 Strength).',
    '取代战士第 4 级的额外专长，换成狗头人力量提升（力量 +2）。',
    FIGHTER, 'BONUS_4', '%d@4' % (FIRST + 2), 4, 0)
# 游荡者：生命骰 d4（职业 d6）；基础攻击与豁免同标准游荡者，不需增减。第 3 级的「精通陷阱感知」只加一点（疊在职业的陷阱感知上，+1 变 +2）。
add('KoboldRogue1', 'Kobold Rogue (level 1)', '狗头人游荡者（第 1 级）',
    'Hit die d4. Withdraw action gains 5 feet of speed, and +2 on Search checks to find traps and Disable Device checks to disable them.',
    '生命骰 d4。撤退动作速度 +5 尺；寻找陷阱的搜索检定与解除陷阱的解除装置检定 +2。',
    ROGUE, '', '%d@1;%d@1' % (FIRST + 3, FIRST + 4), 1, 4)
add('KoboldRogue3', 'Kobold Rogue (level 3)', '狗头人游荡者（第 3 级）',
    'Hit die d4. Trap Insight rises to +4, and Trap Sense is one point better (+2 instead of +1).',
    '生命骰 d4。灵机寻阱升到 +4，陷阱感知再 +1（+2，而非 +1）。',
    ROGUE, '', '%d@3' % (FIRST + 5), 3, 4, extra={'TrapSense': '1'})
add('KoboldRogue8', 'Kobold Rogue (level 8)', '狗头人游荡者（第 8 级）',
    'Hit die d4. Trap Insight rises to +6. After a successful Reflex save against a spell or effect, you may leave its area.',
    '生命骰 d4。灵机寻阱升到 +6；通过对抗法术或效果的反射豁免后可以离开其范围。',
    ROGUE, '', '%d@8' % (FIRST + 6), 8, 4, extra={'LeaveOnSave': '1'})


# 石之族裔（RoS）矮人战士 1／2／8 级（8 级重甲训练是 AC +1 的条件性加值，不做）：生命骰 d12，其余同标准战士。
add('StoneAxeFocus', 'Dwarf Fighter: Axe Focus (level 1)', '矮人战士：斧头专攻（第 1 级）',
    'Hit die d12. Replaces the first-level fighter bonus feat with Axe Focus: +1 to hit with axes, which counts as Weapon Focus for them without stacking.',
    '生命骰 d12。取代战士第 1 级的额外专长，换成斧头专攻：斧类武器命中 +1，视同该武器的武器专攻（不叠加）。',
    FIGHTER, 'BONUS_1', '28498@1', 1, 12, races=DWARF)
add('StoneFoe', 'Dwarf Fighter: Racial Foe (level 2)', '矮人战士：种族宿敌（第 2 级）',
    'Hit die d12. Replaces the second-level fighter bonus feat with Stone Foe: +2 damage against orcs, kobolds and giants.',
    '生命骰 d12。取代战士第 2 级的额外专长，换成石之宿敌：对兽人、狗头人、巨人的伤害 +2。',
    FIGHTER, 'BONUS_2', '28504@2', 2, 12, races=DWARF)
# 天命族裔（RoD）半精灵战士 1／2／6 级（2 级短刃、6 级困惑嘲弄是条件性效果，不做）：生命骰 d8。
add('HalfElfBladeFocus', 'Half-elf Fighter: Blade Focus (level 1)', '半精灵战士：剑刃专攻（第 1 级）',
    'Hit die d8. Replaces the first-level fighter bonus feat with Blade Focus: +1 to hit with longswords and rapiers, which counts as Weapon Focus for them without stacking.',
    '生命骰 d8。取代战士第 1 级的额外专长，换成剑刃专攻：长剑、细剑命中 +1，视同该武器的武器专攻（不叠加）。',
    FIGHTER, 'BONUS_1', '28500@1', 1, 8, races=HALFELF)


def us(s):
    return s.replace(' ', '_')


def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + head]
    for i, r in enumerate(rows):
        out.append('%d %s' % (i, ' '.join(c if c != '' else '****' for c in r)))
    return '\r\n'.join(out) + '\n'


def vslot_text():
    return two_da('Class Slot Name Kind Feats Levels', [(str(c), s, s, k, f, l) for c, s, k, f, l in SLOTS])


EXTRA = ['TrapSense', 'LeaveOnSave']


def variant_text():
    rows = [(lab, us(en), us(den), str(cls), 'SUBLEVEL', rep, gives, x['Races'], '', '', str(lv), str(hd), '0', '0', '0', '0') + tuple(x.get(k, '') for k in EXTRA)
            for lab, en, cn, den, dcn, cls, rep, gives, lv, hd, x in V]
    return two_da('Label Name Desc Class Kind Replaces Gives Races Excludes System Level Hd Bab Fort Ref Will ' + ' '.join(EXTRA), rows)


def ability_text():
    return two_da('Feat Ability Amount', [(str(FIRST + 1), 'Con', '2'), (str(FIRST + 2), 'Str', '2')])


def hit_text():
    return two_da('Feat BaseItems Bonus Focus', [(str(FIRST), str(SHORTSPEAR), '1', '1'),
                                                 ('28498', ';'.join(map(str, (BATTLEAXE, GREATAXE, HANDAXE, DWARVEN_WARAXE))), '1', '1'),
                                                 ('28500', '%d;%d' % (LONGSWORD, RAPIER), '1', '1')])


def foe_text():
    # 石之宿敌：对兽人、狗头人、巨人的伤害 +2（Damage 1＝也加武器伤害；同组取最高）。每个种族一列。
    return two_da('Feat Group Race Appearance Bonus Skills Damage RangedFeet SpellPen GoodEvil LawChaos Attack',
                  [('28504', 'STONE_FOE', str(r), '', '2', '', '1', '', '0', '', '', '0') for r in (ORC, KOBOLD, GIANT)])


def skill_text():
    rows = []
    for k in (4, 5, 6):
        rows += [(str(FIRST + k), str(SKILL_SEARCH), '2'), (str(FIRST + k), str(SKILL_TRAP), '2')]
    return two_da('Feat Skill Amount', rows)


def speed_text():
    return two_da('Feat Kind Feet', [(str(FIRST + 3), 'Withdraw', '5')])

# 龙之族裔（RotD）狗头人游侠 1／4／7 级：7 级地下步伐（取代穿林；本模组游侠没有穿林专长，不取代槽）。生命骰 d8。
# 效果＝fork_feat_terrain 一列（Terrain=Rubble，碎石区由 G1 约定：区域或触发区 OW_DIFFICULT=1 加 OW_GROUND_KIND='Rubble'）。
add('KoboldRangerUnderfoot', 'Kobold Ranger: Underfoot Stride (level 7)', '狗头人游侠：地下步伐（第 7 级）',
    'Hit die d8. Rubble and other difficult underground ground does not slow you.',
    '生命骰 d8。碎石等地下难行地面不会减慢你的速度。',
    7, '', '28558@7', 7, 8)


def terrain_text():
    return two_da('Feat Terrain Kind Amount', [['28558', 'Rubble', 'Ignore', '****']])


def list_text():
    out = ['Feat	English	Chinese	Prerequisite	Kind']
    allf = [(FIRST + i,) + t for i, t in enumerate(FEATS)] + [(k,) + v for k, v in sorted(EXTRA_FEATS.items())]
    for fid, en, cn, pre, kind in allf:
        out.append('%d	%s	%s	%s	%s' % (fid, en, cn, pre, kind))
    return '\r\n'.join(out) + '\n'


def variant_list():
    out = ['Label	English	Chinese	DescEnglish	DescChinese']
    for lab, en, cn, den, dcn, *_ in V:
        out.append('	'.join([lab, en, cn, den, dcn]))
    return '\r\n'.join(out) + '\n'


if __name__ == '__main__':
    d = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), 'g11_variants')
    os.makedirs(d, exist_ok=True)
    assert FIRST + len(FEATS) - 1 <= 28559
    for name, text in [('fork_vslot.2da', vslot_text()), ('fork_variant.2da', variant_text()), ('fork_feat_ability.2da', ability_text()),
                       ('fork_feat_hit.2da', hit_text()), ('fork_feat_skill.2da', skill_text()), ('fork_feat_speed.2da', speed_text()), ('fork_foe.2da', foe_text()), ('fork_feat_terrain.2da', terrain_text())]:
        open(os.path.join(d, name), 'w', newline='').write(text)
    open(os.path.join(d, 'g11_feats.tsv'), 'w', encoding='utf-8', newline='').write(list_text())
    open(os.path.join(d, 'g11_variants.tsv'), 'w', encoding='utf-8', newline='').write(variant_list())
    print(len(FEATS) + len(EXTRA_FEATS), 'feats', FIRST, '-', FIRST + len(FEATS) - 1, ';', len(V), 'variants')
