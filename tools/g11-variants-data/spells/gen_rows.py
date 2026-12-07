"""G11 变体主动能力的法术行（格式照 p_spells/batch28）。用法：python -X utf8 -I -B gen_rows.py <起始行号>
产生：rows.json、tlk_zh.tsv、feat_cols_add.tsv（专长的 SPELLID 等）、spellaction_add.tsv（动作种类）。行号要先跟 A 要，不要猜。"""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, r'E:/Claude/Openwinter/專案資料/p_spells/new')
from gen_rows import read_2da, SRC, CLASS_COLS, CLEAR  # noqa: E402

BASE = int(sys.argv[1])
# 专长, 脚本, 射程, 目标, 敌对, 动作, 每日次数（0＝不限）, 名称, 说明
S = [
    (29062, 'zh_g11_healpool', 'T', '0x03', 0, 'Standard', 0, '医疗之池', '类法术能力：接触治疗，从医疗之池扣点（活物只扣缺的生命值；对不死生物是正能量伤害）。'),
    (29031, 'zh_g11_flame', 'P', '0x01', 0, 'Free', 1, '炼狱火环', '超自然能力，自由动作：2分钟内，近战击中你的生物受1d6火焰伤害（13级2d6，18级5d6）。持续中再用一次可熄灭。长触及武器打你的不受伤。'),
    (28520, 'zh_g11_aligned', 'P', '0x01', 0, 'Free', 0, '阵营打击', '超自然能力，自由动作：武器在穿透伤害减免时视为你的一种阵营。每用一次换到下一种，最后一次关闭。'),
    (29023, 'zh_g11_elusive', 'T', '0x02', 1, 'FullRound', 0, '躲闪攻击', '整轮动作：以最高攻击加值攻击一次，到下一轮前闪避AC+2（11级+4，16级+6）。'),
    (29025, 'zh_g11_overpwr', 'T', '0x02', 1, 'FullRound', 0, '会心一击', '整轮动作：以最高攻击加值攻击一次；这一击与下一轮前的其他攻击伤害加倍。'),
    (29028, 'zh_g11_decisive', 'T', '0x02', 1, 'FullRound', 0, '乾坤一击', '整轮动作：徒手或用武僧武器攻击一次，攻击-2（5级-1，9级无减值）；命中则伤害加倍，下一轮前的其他伤害也加倍。震慑拳DC+2与11级的两次攻击尚未实作。'),
    (29026, 'zh_g11_adrenal', 'P', '0x01', 0, 'Standard', 1, '底力爆发', '标准动作：30尺内智力3以上的盟友获得等于元戎等级的临时生命值（生命不到一半者加倍），持续每级1分钟。'),
    (29068, 'zh_g11_natspeak', 'M', '0x03', 0, 'Standard', 3, '智灵连结', '每日3次：与动物和植物交谈，持续每游侠等级1分钟；对着动物或植物使用会立刻问到它知道的事。'),
    (29122, 'zh_g11_breath', 'P', '0x01', 0, 'Free', 0, '喷吐小偷', '自由动作：设定偷袭龙时牺牲几个偷袭骰来推迟它的喷吐（每用一次多2个，最多10个，再用关闭）。'),
    (29044, 'zh_g11_sunmoon', 'P', '0x01', 0, 'Free', 0, '日月法术位', '设置日月法术位里的两个法术。'),
    (28540, 'zh_g11_transmem', 'P', '0x01', 0, 'Standard', 1, '转换记忆', '每日1次：放弃一部分已准备的法术，换成总环级不超过它们的其他法术。'),
    (29063, 'zh_g11_armorgod', 'P', '0x01', 0, 'Immediate', 0, '神之铠甲', '超自然能力，直觉动作：基础意志豁免降为+0，其数值改加到防护等级，到下一轮开始前。'),
    (29064, 'zh_g11_resolute', 'P', '0x01', 0, 'Immediate', 0, '坚定', '超自然能力，直觉动作：基本攻击加值减半，减去的数值加到意志豁免，到下一轮开始前。'),
    (29091, 'zh_g11_senseprey', 'P', '0x01', 0, 'Standard', 3, '感知之祷', '超自然能力，每日3次：颤动感知5尺（10级20尺，15级30尺），持续每职业等级1轮。'),
    (29059, 'zh_g11_spiritvw', 'P', '0x01', 0, 'Swift', 1, '看见灵魂世界', '超自然能力，每日1次，迅捷动作：持续野蛮人等级一半的轮数，获得黑暗视觉、看见隐形生物、搜索与侦察+2。'),
    (29057, 'zh_g11_lionroar', 'P', '0x01', 1, 'Standard', 1, '狮之咆哮', '超自然能力：30尺内生物意志豁免（DC 10+野蛮人等级一半+力量调整值），失败则战栗，持续野蛮人等级轮。'),
    (29108, 'zh_g11_standfst', 'P', '0x01', 0, 'Immediate', 1, '坚守', '直觉动作：20尺内盟友的一种豁免加上你的魅力调整值（神恩），持续1轮。选强韧、反射或意志。'),
]
# 子选单：专长号 -> [(Label 后缀, 名称)]
SUBS = {29108: [('Fort', '坚守：强韧'), ('Ref', '坚守：反射'), ('Will', '坚守：意志')]}


def main():
    cols, src = read_2da(SRC)
    out, tlk, feat, act = {}, [], [], []
    for i, (fid, script, rng, tt, hostile, cost, uses, name, desc) in enumerate(S):
        row = BASE + i
        r = dict(src[453])
        r.update(Label='ZH_G11_%d' % fid, Name=f'TLK:{row}:name', SpellDesc=f'TLK:{row}:desc', ImpactScript=script, School='G',
                 Innate='0', HostileSetting=str(hostile), UserType='3', Range=rng, TargetType=tt,
                 TargetShape='****', TargetSizeX='****', TargetSizeY='****', VS='****', MetaMagic='0x00', UseConcentration='0')
        for c in CLASS_COLS: r[c] = '****'
        for c in CLEAR: r[c] = '****'
        for c in cols[cols.index('Cultist'):]: r[c] = '****'
        r['FeatID'] = str(fid)
        r['IconResRef'] = 'ife_wild_talent'
        out[row] = r
        tlk += [(row, 'name', name), (row, 'desc', desc)]
        feat += [(fid, 'SPELLID', row), (fid, 'TARGETSELF', 1 if tt == '0x01' else 0), (fid, 'TOOLSCATEGORIES', 6)]
        if uses: feat.append((fid, 'USESPERDAY', uses))
        act.append(('****', row, '****', cost, '****', '****'))
    nxt = BASE + len(S)
    for fid, subs in SUBS.items():
        parent = next(k for k, v in out.items() if v['FeatID'] == str(fid))
        for j, (suffix, name) in enumerate(subs):
            c = dict(out[parent])
            c.update(Label='ZH_G11_%d_%s' % (fid, suffix), Name=f'TLK:{nxt}:name', SpellDesc=f'TLK:{nxt}:desc', Master=str(parent))
            out[parent]['SubRadSpell%d' % (j + 1)] = str(nxt)
            out[nxt] = c
            tlk += [(nxt, 'name', name), (nxt, 'desc', next(t for r, f, t in tlk if r == parent and f == 'desc'))]
            act.append(('****', nxt, '****', next(a[3] for a in act if a[1] == parent), '****', '****'))
            nxt += 1
    # 自然化身（无专长，由 fork_spelllike 给）：固定从 gen_forms.SPELL_BASE 起
    sys.path.insert(0, HERE)
    import gen_forms
    assert nxt == gen_forms.SPELL_BASE, (nxt, gen_forms.SPELL_BASE)
    shape = dict(out[BASE])
    for j, (suffix, name, desc, _) in enumerate(gen_forms.SPELLS):
        row = nxt + j
        c = dict(shape)
        c.update(Label='ZH_G11_SHAPE_' + suffix, Name=f'TLK:{row}:name', SpellDesc=f'TLK:{row}:desc', ImpactScript='zh_g11_shape',
                 HostileSetting='0', Range='P', TargetType='0x01', FeatID='****', School='T')
        out[row] = c
        tlk += [(row, 'name', name), (row, 'desc', desc)]
        act.append(('****', row, '****', 'Swift', '****', '****'))
    # 无专长、fork_spelllike 给的能力（pool_spells.py，行号固定）
    import pool_spells
    for row, script, rng, tt, cost, suffix, name, desc in pool_spells.spell_rows():
        assert row not in out, row
        c = dict(shape)
        c.update(Label='ZH_G11_' + suffix, Name=f'TLK:{row}:name', SpellDesc=f'TLK:{row}:desc', ImpactScript=script,
                 HostileSetting='0', Range=rng, TargetType=tt, FeatID='****', School='T')
        out[row] = c
        tlk += [(row, 'name', name), (row, 'desc', desc)]
        act.append(('****', row, '****', cost, '****', '****'))
    # 有专长、固定行号（pool_spells.FIXED）
    for row, fid, script, rng, tt, hostile, cost, uses, name, desc in pool_spells.FIXED:
        assert row not in out, row
        c = dict(out[BASE])
        c.update(Label='ZH_G11_%d' % fid, Name=f'TLK:{row}:name', SpellDesc=f'TLK:{row}:desc', ImpactScript=script,
                 HostileSetting=str(hostile), Range=rng, TargetType=tt, FeatID=str(fid), School='G')
        out[row] = c
        tlk += [(row, 'name', name), (row, 'desc', desc)]
        feat += [(fid, 'SPELLID', row), (fid, 'TARGETSELF', 1 if tt == '0x01' else 0), (fid, 'TOOLSCATEGORIES', 6)]
        if uses: feat.append((fid, 'USESPERDAY', uses))
        act.append(('****', row, '****', cost, '****', '****'))
    for parent, (first, subs) in pool_spells.FIXED_SUBS.items():
        desc = next(t for r, f, t in tlk if r == parent and f == 'desc')
        for j, (suffix, name) in enumerate(subs):
            row = first + j
            assert row not in out, row
            c = dict(out[parent])
            c.update(Label='%s_%s' % (out[parent]['Label'], suffix), Name=f'TLK:{row}:name', SpellDesc=f'TLK:{row}:desc', Master=str(parent))
            out[parent]['SubRadSpell%d' % (j + 1)] = str(row)
            out[row] = c
            tlk += [(row, 'name', name), (row, 'desc', desc)]
            act.append(('****', row, '****', next(a[3] for a in act if a[1] == parent), '****', '****'))
    json.dump(out, open(os.path.join(HERE, 'rows.json'), 'w', encoding='utf8'), ensure_ascii=False, indent=1)
    for fn, head, rows in (('tlk_zh.tsv', ('row', 'field', 'text'), tlk), ('feat_cols_add.tsv', ('Feat', 'Column', 'Value'), feat),
                           ('spellaction_add.tsv', ('Feat', 'Spell', 'School', 'Cost', 'Uses', 'Local'), act)):
        with open(os.path.join(HERE, fn), 'w', encoding='utf8', newline='\n') as f:
            for line in [head] + rows:
                f.write('\t'.join(str(x) for x in line) + '\n')
    print(len(out), 'rows from', BASE)


if __name__ == '__main__':
    main()
