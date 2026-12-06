"""MoI 魂之魔法 4.3 种族替换等级（魂能系基础职业：Incarnate 76／Soulborn 77／Totemist 78，PRC8 职业行）。
只做标记专长＋替换等级的 Hd／阵营／种族；能力本身没有引擎效果（魂能新系统另有 G9），所以还原度为“仅标记”。
python -X utf8 -I -B newsys_g11_moi_race.py  →  g11_variants/manual3/"""
import os
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'g11_variants', 'manual3'); os.makedirs(OUT, exist_ok=True)
INC, SOUL, TOT = 76, 77, 78
FIRST = 28840
# (标签, 种族行, 职业行, 阵营, Hd, 技能加, 能力[(等级, 英文名, 中文名, 说明)])
R = [
 ('Aasimar', 198, INC, 'NG', 8, '12', 'Incarnate', [(1, 'Weapon Focus (Martial)', '武器擅长', '任意军用武器擅长与专攻'), (3, 'Incarnum Radiance (Su)', '魂能光辉(Su)', '武器视为善良'), (7, 'Shared Incarnum Radiance (Su)', '共享魂能光辉(Su)', '可共享给非邪恶盟友')]),
 ('Dwarf', 0, SOUL, 'LG', 12, '', 'Soulborn', [(1, 'Smite Heresy', '打击异端', '战锤 +1'), (3, 'Stone Insight', '岩石洞察', '洞察加值'), (9, 'Shared Incarnum Protection', '共享魂能防护', '共享魂能防护')]),
 ('Elf', 1, SOUL, 'CG', 10, '', 'Soulborn', [(1, 'Smite Heresy (Ranged)', '打击异端（远程）', '可远程用弓'), (2, 'Incarnum Protection', '魂能防护', '魂能防护'), (7, 'Ancestral Alertness (Ex)', '先祖警觉(Ex)', '昏暗视觉与洞察')]),
 ('Gnome', 2, INC, 'NG', 6, '', 'Incarnate', [(1, 'Racial Defense (Su)', '种族防御(Su)', '对地精、狗头人、巨人'), (2, 'Detect Thoughts (Sp)', '侦测思想(Sp)', '头冠脉轮 1 次/日'), (7, 'Shared Incarnum Radiance', '共享魂能光辉', '共享魂能光辉')]),
 ('Halfling', 3, TOT, '', 6, '', 'Totemist', [(1, 'Low-Light Vision (Su)', '昏暗视觉(Su)', '昏暗视觉'), (3, 'Wild Vigor (Su)', '野性精力(Su)', '野性精力'), (8, 'Fast Movement (Ex)', '快速移动(Ex)', '速度 +10 尺')]),
 ('Tiefling', 204, INC, 'NE', 0, '', 'Incarnate', [(1, 'Darkvision (Su)', '黑暗视觉(Su)', '黑暗视觉'), (3, 'Incarnum Radiance (Su)', '魂能光辉(Su)', '非明亮区域隐蔽 20%'), (7, 'Telepathy (Su)', '心灵感应(Su)', '100 尺心灵感应')]),
]
# 替换哪几级（取自 清點-B 各列的“1/3/7”等）
LV = {'Aasimar': (1, 3, 7), 'Dwarf': (1, 3, 9), 'Elf': (1, 2, 7), 'Gnome': (1, 2, 7), 'Halfling': (1, 3, 8), 'Tiefling': (1, 3, 7)}
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)] + ['%d %s' % (i, ' '.join(c if c != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
V, FE = [], []
feat = FIRST
for race, rrow, cls, al, hd, skill, cname, abil in R:
    for (lvl, en, zh, desc), L in zip(abil, LV[race]):
        assert lvl == L, (race, lvl, L)
        lab = 'Sub%s%sL%d' % (race, cname, lvl)
        V.append([lab, zh.replace(' ', '_'), desc.replace(' ', '_'), str(cls), 'SUBLEVEL', '****', '%d@%d' % (feat, lvl), str(rrow), '****', 'INCARNUM',
                  str(lvl), str(hd), '0', '0', '0', '0', al or '****', skill or '****'])
        FE.append((feat, '%s %s Substitution: %s' % (race, cname, en), '%s%s替换等级：%s' % ({'Aasimar': '阿斯莫', 'Dwarf': '矮人', 'Elf': '精灵', 'Gnome': '侏儒', 'Halfling': '半身人', 'Tiefling': '提夫林'}[race], {'Incarnate': '魂能师', 'Soulborn': '天魂者', 'Totemist': '图腾师'}[cname], zh), '魂之魔法种族替换等级（%s）' % desc, 'MARKER'))
        feat += 1
# DrM#160 萨满邪术：龙之萨满（PRC8 职业行 143）5 级放弃学新的龙之光环，改学一种龙火达人基础邪术（施法者等级＝萨满等级−4）。邪术本身没有引擎效果，只标记。
V.append(['ShamanicInvocation', '萨满邪术', '龙之萨满5级放弃新的龙之光环，改学一种龙火达人基础邪术（施法者等级=萨满等级-4）', '143', 'ALT', '****', '%d@5' % feat, '****', '****', '****'] + ['****'] * 9)
FE.append((feat, 'Shamanic Invocation', '萨满邪术', '龙之魔力职业特性：龙之萨满5级', 'MARKER')); feat += 1
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System Level Hd Bab Fort Ref Will Align SkillAdd SetLocal'.split()
# 需求 418：龙裔圣武士 5 级的龙驹坐骑，选了就给角色设字符串变量，让 Q 的龙驹召唤脚本取代一般坐骑
V = [list(r) + (['string:X3_PALMOUNT_SUMMONOVR=zh_dk_summon'] if r[0] == 'SubDragonbornPaladinL5' else ['****']) for r in V]
open(os.path.join(OUT, 'fork_variant.2da'), 'w', encoding='utf-8', newline='').write(two_da(HDR, V))
open(os.path.join(OUT, 'feats.tsv'), 'w', encoding='utf-8', newline='').write('Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % f for f in FE))
print(len(V), 'variants', len(FE), 'feats', FIRST, '-', feat - 1)
