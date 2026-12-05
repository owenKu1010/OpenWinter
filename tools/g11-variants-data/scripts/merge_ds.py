"""合并我的正式 2da 与审过的 DS 草稿 -> merged/ 。只读输入。python -X utf8 -I -B merge_ds.py"""
import os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
DS = os.path.join(HERE, 'ds_out'); OUT = os.path.join(HERE, 'merged')
os.makedirs(OUT, exist_ok=True)
FIX = {('SubAzurinClericL1', 'SpellAlign'): '1',   # 魂裔牧师：失去使用与自身阵营不符法术的能力
       ('ElementalCompanion', 'CompanionList'): '66;67;68;69',   # A11：fork_companion 风66 土67 水68 火69
       ('BoarTotemRage', 'Excludes'): 'TotemApe;TotemBear;TotemDragon;TotemEagle;TotemLion;TotemSerpent;TotemWolf',
       ('DraconicHeritage', 'SkillAdd'): '16',
       # 种族替换等级的生命骰以种族书为准（清点-B 第 8 栏），DS 填成了职业骰
       # DS 第五輪留空的种族行（空＝任何种族都能选，错）：法鳞、歌利亚、龙血
       ('DraconicLore', 'Races'): '265', ('MountainStoutness', 'Races'): '55', ('DraconicHeritage', 'Races'): '266',
       ('GnomeFoe', 'Hd'): '8', ('ElfFoe', 'Hd'): '6', ('KoboldFoe', 'Hd'): '8',
       ('HeavyArmorTrainingDeep', 'Hd'): '12', ('MountainStoutness', 'Hd'): '8', ('SmallStature', 'Hd'): '6'}   # 19 是 UseMagicDevice，法术学是 16

def rd(p):
    if not os.path.exists(p): return None, []
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    h = L[1].split(); rows = []
    for l in L[2:]:
        t = re.findall(r'"[^"]*"|\S+', l)
        rows.append(t[1:])
    return h, rows

def wr(name, h, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(h)]
    for i, r in enumerate(rows):
        out.append(' '.join([str(i)] + [x if x else '****' for x in r]))
    open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')

def merge(name, key):
    h1, r1 = rd(os.path.join(HERE, name + '.2da'))
    h2, r2 = rd(os.path.join(DS, name + '.draft.2da'))
    h3, r3 = rd(os.path.join(HERE, 'manual', name + '.2da'))
    h4, r4 = rd(os.path.join(HERE, 'manual2', name + '.2da'))
    h5, r5 = rd(os.path.join(HERE, 'manual3', name + '.2da'))
    EX = [rd(os.path.join(HERE, 'manual%d' % i, name + '.2da')) for i in range(4, 11)]
    h = list(h1 or h2 or h3 or h4)
    for c in (h2 or []) + (h3 or []) + (h4 or []) + (h5 or []) + [c for hx, _ in EX for c in (hx or [])]:
        if c not in h: h.append(c)
    rows, seen = [], {}
    for hh, rr in ((h1, r1), (h3, r3), (h4, r4), (h5, r5)) + tuple(EX) + ((h2, r2),):
        for r in rr:
            d = dict(zip(hh, r)); k = tuple(d.get(c) for c in key)
            if k in seen:
                if seen[k] != d: print('冲突', name, k)
                continue
            seen[k] = d
            rows.append([d.get(c, '****') for c in h])
    return h, rows

h, rows = merge('fork_vslot', ('Class', 'Slot'))
wr('fork_vslot.2da', h, rows)
h, rows = merge('fork_variant', ('Label',))
# 需求 418：龙裔圣武士 5 级龙驹坐骑选了就设字符串变量（Q 的 zh_dk_summon）
if 'SetLocal' not in h:
    h.append('SetLocal'); [r.append('****') for r in rows]
for r in rows:
    if r[0] == 'SubDragonbornPaladinL5': r[h.index('SetLocal')] = 'string:X3_PALMOUNT_SUMMONOVR=zh_dk_summon'
for r in rows:
    for (lab, c), v in FIX.items():
        if r[0] == lab: r[h.index(c)] = v
wr('fork_variant.2da', h, rows)
for n in ('fork_feat_hit', 'fork_feat_skill', 'fork_foe'):
    h, rows = merge(n, ('Feat', 'BaseItems') if n == 'fork_feat_hit' else ('Feat', 'Race') if n == 'fork_foe' else ('Feat', 'Skill', 'Cond', 'Versus'))
    wr(n + '.2da', h, rows)
for n in ('fork_feat_ability', 'fork_feat_speed', 'fork_feat_terrain'):
    h, r = rd(os.path.join(HERE, n + '.2da')); wr(n + '.2da', h, r)
for f in sorted(os.listdir(os.path.join(HERE, 'manual'))):
    n = f[:-4]
    if f.endswith('.2da') and not os.path.exists(os.path.join(OUT, f)):
        h, r = rd(os.path.join(HERE, 'manual', f)); wr(f, h, r)
for n in ('fork_extraslot', 'fork_spellcl'):
    h, r = rd(os.path.join(HERE, 'manual2', n + '.2da')); wr(n + '.2da', h, r)
# 其余 DS 表原样带过来（只有 DS 有）
for f in sorted(os.listdir(DS)):
    m = re.fullmatch(r'(fork_.+|cls_.+)\.draft\.2da', f)
    if m and m.group(1) not in ('fork_vslot', 'fork_variant', 'fork_feat_hit', 'fork_feat_skill', 'fork_foe', 'fork_grapplemod'):
        h, r = rd(os.path.join(DS, f)); wr(m.group(1) + '.2da', h, r)

h, rows = merge('fork_grapplemod', ('Feat', 'Check', 'HoldOnly')); wr('fork_grapplemod.2da', h, rows)
h, rows = merge('fork_spelllist', ('Feat', 'Spell', 'ToClass')); wr('fork_spelllist.2da', h, rows)
h, rows = merge('fork_feat_save', ('Feat', 'SaveType')); wr('fork_feat_save.2da', h, rows)
h, rows = merge('fork_featbonus', ('Feat', 'Kind')); wr('fork_featbonus.2da', h, rows)
# ---- 第二轮抽查后的处理（DS 其他表语义不符，不交付；见 打包需求-G11.md）----
BASEDIR = r'E:\Claude\Openwinter\專案資料\prc8-src\nwn\nwnprc\DocGen\trunk\base_nwn_files'
def norm(x): return re.sub(r'[^a-z0-9]', '', x.lower())
# fork_spelllist 的 Spell 必须是 spells.2da 行号，DS 写了标签：按标签查回行号
hs, rs = rd(os.path.join(BASEDIR, 'spells.2da')); li = hs.index('Label')
lab2row = {}
for i, r in enumerate(rs):
    lab2row.setdefault(norm(r[li]), i)
h, rows = rd(os.path.join(OUT, 'fork_spelllist.2da')); si = h.index('Spell'); out = []; miss = []
for r in rows:
    k = norm(r[si])
    if r[si].isdigit(): out.append(r)
    elif k in lab2row: r[si] = str(lab2row[k]); out.append(r)
    else: miss.append(r[si])
wr('fork_spelllist.2da', h, out)
print('spelllist 行', len(out), '查不到的法术标签', miss)
# 不交付：占位或语义不符（条件性加值被写成无条件、NEED／unsure 占位、类型对不上）
for n in ('fork_aura', 'fork_companion', 'fork_form', 'fork_natac', 'fork_resist'):
    f = os.path.join(OUT, n + '.2da')
    if os.path.exists(f): os.replace(f, os.path.join(OUT, n + '.不交付.2da'))
h, rows = rd(os.path.join(OUT, 'fork_feat_save.2da'))
wr('fork_feat_save.2da', h, [r for r in rows if r[0] not in ('28509', '28510', '28490')])
# 山岭气概：强韧 +4 是 fork_featbonus 的 FORT，不是 fork_feat_save 的豁免类型
hh, rr = rd(os.path.join(OUT, 'fork_featbonus.2da')); wr('fork_featbonus.2da', hh, rr + [['28510', 'FORT', '4']])
# 自发神术：已知法术「像术士一样」→ 直接用本模组术士的已知表
hb, rb = rd(os.path.join(BASEDIR, 'cls_spkn_sorc.2da')); wr('cls_spkn_spontdiv.2da', hb, [r[:len(hb)] for r in rb])

# 专长 tsv
def tsv(p): return [l.rstrip('\r\n').split('\t') for l in open(p, encoding='utf-8') if l.strip()] if os.path.exists(p) else [['']]
mine = tsv(os.path.join(HERE, 'g11_feats.tsv')) + tsv(os.path.join(HERE, 'manual', 'feats.tsv'))[1:] + tsv(os.path.join(HERE, 'manual2', 'feats.tsv'))[1:] + tsv(os.path.join(HERE, 'manual3', 'feats.tsv'))[1:] + sum([tsv(os.path.join(HERE, 'manual%d' % i, 'feats.tsv'))[1:] for i in range(4, 11)], []); ds = tsv(os.path.join(DS, 'feats.draft.tsv'))
exec(open(os.path.join(HERE, 'en_names.py'), encoding='utf-8').read())
seen = {}; out = [ds[0]]
for r in mine[1:] + ds[1:]:
    if r[0] in seen: continue
    r = [x.strip() for x in r]
    if r[0].isdigit() and int(r[0]) >= 28560 and len(r) >= 7 and r[6] == 'NEED': r[6] = ''   # 仅标记专长，不需要法术
    if r[0].isdigit() and int(r[0]) in EN and re.fullmatch(r'[A-Za-z0-9]+', r[1]): r[1] = EN[int(r[0])]
    seen[r[0]] = 1; out.append(r + [''] * (len(ds[0]) - len(r)))
open(os.path.join(OUT, 'feats.tsv'), 'w', encoding='utf-8', newline='\n').write('\n'.join('\t'.join(r) for r in out) + '\n')
print('merged 完成：专长', len(out) - 1)
# 批次 manual4..9 的其余效果表：并进 merged/（表头取并集，整行相同不重复）
for i in range(4, 11):
    d = os.path.join(HERE, 'manual%d' % i)
    if not os.path.isdir(d): continue
    for f in sorted(os.listdir(d)):
        if not f.endswith('.2da') or f in ('fork_variant.2da', 'fork_vslot.2da'): continue
        h, r = rd(os.path.join(d, f))
        oh, orows = rd(os.path.join(OUT, f))
        H = list(oh or h)
        for c in h:
            if c not in H: H.append(c)
        rows, seen = [], set()
        for hh, rr in ((oh, orows), (h, r)):
            for x in rr:
                d2 = dict(zip(hh or [], x)); row = [d2.get(c, '****') for c in H]
                if tuple(row) in seen: continue
                seen.add(tuple(row)); rows.append(row)
        wr(f, H, rows)
# 合并后接着算还原度标签（Restore 栏），免得每次重新产生都掉
import subprocess
subprocess.run([sys.executable, '-X', 'utf8', '-I', '-B', os.path.join(HERE, 'restore_tag.py')], check=True)
