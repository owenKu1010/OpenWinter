"""自然化身（PHB2）的 fork_form、fork_natural、fork_spelllike 列与 polymorph 新行说明。由 newsys_g11_batch13.py 读取。
polymorph 行号由 A 配（POLY_BASE）；法术行号照 gen_rows.py 的 FORMS（SPELL_BASE 起 9 行）。直接运行写 polymorph_rows.json。"""
import json, os

HERE = os.path.dirname(os.path.abspath(__file__))
POLY_BASE = 190      # 等 A 确认
SPELL_BASE = 21773   # pred air beast tree eair eearth efire ewater end

# 法术：(后缀, 名称, 说明, 德鲁伊等级)
SPELLS = [
    ('PRED', '自然化身：掠食者', '超自然能力，迅捷动作，随意使用。化为掠食者：力量+4、天生护甲+4、啮咬1d6、地面速度50尺；4级起得跳跃攻击。', 1),
    ('AIR', '自然化身：天空', '超自然能力，迅捷动作。化为飞禽：力量+2、反射+2、天生护甲+2、爪抓1d6、飞行40尺（良好）；7级起得飞掠攻击。', 5),
    ('BEAST', '自然化身：猛兽', '超自然能力，迅捷动作。化为猛兽：力量+8、强韧+4、天生护甲+8、啮咬1d8与两次次要爪击1d6、速度40尺；10级起天生武器精通重击。', 8),
    ('TREE', '自然化身：森林复仇者', '超自然能力，迅捷动作。力量+12、强韧与意志+4、天生护甲+12、两次猛击1d8、速度20尺、伤害减免5/挥砍。', 12),
    ('EAIR', '自然化身：气元素复仇者', '超自然能力，迅捷动作。力量+16、三种豁免+4、天生护甲+16、两次猛击2d6、免疫重击与电击；18级起得强力顺势斩。', 16),
    ('EEARTH', '自然化身：土元素复仇者', '超自然能力，迅捷动作。力量+16、三种豁免+4、天生护甲+16、两次猛击2d6、免疫重击与强酸；18级起得强力顺势斩。', 16),
    ('EFIRE', '自然化身：火元素复仇者', '超自然能力，迅捷动作。力量+16、三种豁免+4、天生护甲+16、两次猛击2d6、免疫重击与火焰；18级起得强力顺势斩。', 16),
    ('EWATER', '自然化身：水元素复仇者', '超自然能力，迅捷动作。力量+16、三种豁免+4、天生护甲+16、两次猛击2d6、免疫重击与寒冷；18级起得强力顺势斩。', 16),
    ('END', '自然化身：变回原形', '迅捷动作，结束自然化身。', 1),
]
CAST = 'OW_NO_VERBAL;OW_NO_SOMATIC;OW_NO_MATERIAL'

# polymorph 行：(键, 外观, 头像号, 头像)
POLY = [('PRED', 202, 560, 'po_Jaguar'), ('AIR', 144, 560, 'po_Jaguar'), ('BEAST', 13, 148, 'po_BearBrwn'), ('TREE', 56, 202, 'po_Earth'),
        ('EAIR', 53, 141, 'po_AirEld'), ('EEARTH', 57, 203, 'po_EarthEld'), ('EFIRE', 61, 209, 'po_FireEld'), ('EWATER', 68, 311, 'po_WaterEld')]


def poly_rows():
    end = SPELL_BASE + len(SPELLS) - 1
    return [dict(row=POLY_BASE + i, Name='ZH_G11_SHAPE_' + k, AppearanceType=a, RacialType=23, PortraitId=p, Portrait=pn,
                 CreatureWeapon1=None, CreatureWeapon2=None, CreatureWeapon3=None, HideItem='x2_it_emptyskin',
                 STR=None, CON=None, DEX=None, NATURALACBONUS=None, HPBONUS=None, SPELL1=end)
            for i, (k, a, p, pn) in enumerate(POLY)]


def table(raw):
    """polymorph.2da：接在最后一列后面加本组行（190–197），中间缺号补空列。要接在 race_lycan.table 之后（照它的写法）。"""
    lines = raw.decode('latin1').rstrip('\r\n').splitlines()
    head = next(l for l in lines[1:] if l.strip()).split()
    rows = poly_rows()
    last = int(lines[-1].split()[0])
    assert last < rows[0]['row'], f'polymorph.2da 已经有第 {last} 列，G11 的 {rows[0]["row"]} 起对不上'
    for n in range(last + 1, rows[0]['row']):
        lines.append('    '.join([str(n)] + ['****'] * len(head)))
    for r in rows:
        assert set(r) - {'row'} <= set(head), set(r) - {'row'} - set(head)
        lines.append('    '.join([str(r['row'])] + ['****' if r.get(c) is None else str(r[c]) for c in head]))
    return ('\r\n'.join(lines) + '\r\n').encode('latin1')


def natural_rows():
    """fork_natural：Label BaseItem Count NumDice Die Secondary Armed SizeScale（Race 空，只由形态给）。"""
    return [('zh_shape_bite6', 70, 1, 1, 6, 0, 0, 1), ('zh_shape_talon6', 69, 1, 1, 6, 0, 0, 1), ('zh_shape_bite8', 70, 1, 1, 8, 0, 0, 1),
            ('zh_shape_claw6', 69, 2, 1, 6, 1, 0, 1), ('zh_shape_slam8', 71, 2, 1, 8, 0, 0, 1), ('zh_shape_slam12', 71, 2, 2, 6, 0, 0, 1)]


NATURAL_COLS = ['Label', 'BaseItem', 'Count', 'NumDice', 'Die', 'Secondary', 'Armed', 'SizeScale']
FORM_COLS = ['Label', 'Mode', 'Poly', 'Str', 'NatAC', 'DR', 'DRBypass', 'Feats', 'Natural', 'Specials', 'Cast', 'Gear', 'Rest', 'SpeedFeet', 'SizeStep', 'Spell', 'Variant', 'Req']


def form_rows():
    # 门牌列：永远不合格（HD:99），只为让这些法术能在变形中施用（需求 742）；引擎施法后按首个同 Spell 的列切换会得到“不合格”而不动作，
    # 真正的变化由 zh_g11_shape 做。必须排在所有形态列前面。
    out = [('zh_shape_gate%d' % i, 'keep') + ('****',) * 13 + (SPELL_BASE + i, 'Shapeshift', 'HD:99') for i in range(len(SPELLS))]

    def add(label, key, strength, ac, natural, level, speed='****', size='****', feats='****', specials='****', dr='****', bypass='****'):
        poly = POLY_BASE + [k for k, *_ in POLY].index(key)
        out.append((label, 'poly', poly, strength, ac, dr, bypass, feats, natural, specials, CAST, 'away', 'stay', speed, size, '****', 'Shapeshift', 'Druid:%d' % level))

    add('zh_shape_pred', 'PRED', 4, 4, 'zh_shape_bite6', 1, 50)
    add('zh_shape_pred4', 'PRED', 4, 4, 'zh_shape_bite6', 4, 50, feats=392)
    add('zh_shape_air', 'AIR', 2, 2, 'zh_shape_talon6', 5, specials='OW_FLY_SPEED=40;OW_FLY_MAN=4')
    add('zh_shape_air7', 'AIR', 2, 2, 'zh_shape_talon6', 7, specials='OW_FLY_SPEED=40;OW_FLY_MAN=4;OW_FLYBY=1')
    add('zh_shape_beast', 'BEAST', 8, 8, 'zh_shape_bite8;zh_shape_claw6', 8, 40, 1, specials='OW_REACH=5')
    add('zh_shape_beast10', 'BEAST', 8, 8, 'zh_shape_bite8;zh_shape_claw6', 10, 40, 1, feats=292, specials='OW_REACH=5')
    add('zh_shape_tree', 'TREE', 12, 12, 'zh_shape_slam8', 12, 20, 1, dr=5, bypass='slashing')
    add('zh_shape_tree14', 'TREE', 12, 12, 'zh_shape_slam8', 14, 20, 1, dr=5, bypass='slashing', specials='OW_HAS_ImprovedOverrun=1')
    for key, elem in (('EAIR', 'air'), ('EEARTH', 'earth'), ('EFIRE', 'fire'), ('EWATER', 'water')):
        add('zh_shape_' + elem, key, 16, 16, 'zh_shape_slam12', 16, size=2)
        add('zh_shape18_' + elem, key, 16, 16, 'zh_shape_slam12', 18, size=2, feats=391)
    assert all(len(r) == len(FORM_COLS) for r in out)
    return out


def spelllike_rows():
    """fork_spelllike：随意、迅捷。列 Spell AtWill Swift Variant Req。"""
    return [(SPELL_BASE + i, 1, 1, 'Shapeshift', 'Druid:%d' % lv) for i, (_, _, _, lv) in enumerate(SPELLS)]


if __name__ == '__main__':
    json.dump(poly_rows(), open(os.path.join(HERE, 'polymorph_rows.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(len(poly_rows()), 'polymorph rows,', len(form_rows()), 'forms')
