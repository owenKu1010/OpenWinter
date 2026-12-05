"""校验 ds_out 里的草稿与分类：python -X utf8 -I -B check_ds.py。只读；有问题列出并以 1 退出。"""
import csv, os, re, shlex, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'ds_out')
BASE = r'E:\Claude\Openwinter\專案資料\prc8-src\nwn\nwnprc\DocGen\trunk\base_nwn_files'
RACES = r'E:\Claude\Openwinter\專案資料\race_port\b3_work\draft\out\racialtypes.2da'
FEAT_MIN, FEAT_MAX = 28487, 28899
KINDS = {'SUBLEVEL', 'FEAT', 'PROF', 'BONUSFEAT', 'CASTING', 'SKILL', 'SCRIPT', 'HD', 'ALT'}
CATS = {'SLOT', 'TABLE', 'NEW', 'SYS', 'SKIP'}
problems = []


def bad(f, msg):
    problems.append('%s: %s' % (f, msg))


def read2da(path):
    if not os.path.exists(path):
        return None, []
    lines = [l.rstrip('\r\n') for l in open(path, encoding='utf-8', errors='replace') if l.strip()]
    head = lines[1].split() if len(lines) > 1 else []
    rows = []
    for l in lines[2:]:
        try:
            cells = shlex.split(l)
        except ValueError:
            cells = l.split()
        rows.append(cells)
    return head, rows


def count_rows(name, path=None):
    h, r = read2da(path or os.path.join(BASE, name))
    return len(r)


def col(head, row, name):
    return row[head.index(name) + 1] if name in head and head.index(name) + 1 < len(row) else ''


def ints(cell, sep=';'):
    if cell in ('', '****'):
        return []
    return cell.split(sep)


def main():
    n_race = count_rows('', RACES)
    n_class, n_skill, n_item, n_feat = (count_rows(x) for x in ('classes.2da', 'skills.2da', 'baseitems.2da', 'feat.2da'))
    # 草稿专长
    new_feats = {}
    p = os.path.join(OUT, 'feats.draft.tsv')
    if os.path.exists(p):
        for i, r in enumerate(csv.reader(open(p, encoding='utf-8'), delimiter='\t')):
            if i == 0 or not r:
                continue
            if len(r) < 5 or not all(x.strip() for x in r[:5]):
                bad('feats.draft.tsv', '第 %d 行栏位不全：%s' % (i + 1, r[:1])); continue
            try:
                fid = int(r[0])
            except ValueError:
                bad('feats.draft.tsv', '第 %d 行编号不是数字' % (i + 1)); continue
            if not FEAT_MIN <= fid <= FEAT_MAX:
                bad('feats.draft.tsv', '编号 %d 不在 %d–%d' % (fid, FEAT_MIN, FEAT_MAX))
            if fid in new_feats:
                bad('feats.draft.tsv', '编号 %d 重复' % fid)
            new_feats[fid] = r[1]
    known = lambda f: f < n_feat or f in new_feats or 28480 <= f <= 28486

    # 槽
    h, slots = read2da(os.path.join(OUT, 'fork_vslot.draft.2da'))
    slot_names = set()
    for r in slots or []:
        cls, name = col(h, r, 'Class'), col(h, r, 'Slot')
        slot_names.add((cls, name))
        if not cls.isdigit() or int(cls) >= n_class:
            bad('fork_vslot', '职业行 %s 不存在' % cls)
        if col(h, r, 'Kind') not in KINDS:
            bad('fork_vslot', '%s Kind %s 不认识' % (name, col(h, r, 'Kind')))
        for f in ints(col(h, r, 'Feats')):
            if not f.isdigit() or not known(int(f)):
                bad('fork_vslot', '%s 的专长 %s 查不到' % (name, f))

    # 变体
    h, vs = read2da(os.path.join(OUT, 'fork_variant.draft.2da'))
    labels = set()
    for r in vs or []:
        lab = col(h, r, 'Label')
        if lab in labels:
            bad('fork_variant', '标签 %s 重复' % lab)
        labels.add(lab)
        if len(r) - 1 != len(h):
            bad('fork_variant', '%s 栏数 %d ≠ 表头 %d' % (lab, len(r) - 1, len(h)))
        cls = col(h, r, 'Class')
        if not cls.isdigit() or int(cls) >= n_class:
            bad('fork_variant', '%s 职业行 %s 不存在' % (lab, cls))
        kind = col(h, r, 'Kind')
        if kind not in KINDS:
            bad('fork_variant', '%s Kind %s' % (lab, kind))
        if kind == 'SUBLEVEL' and not col(h, r, 'Level').isdigit():
            bad('fork_variant', '%s 是替换等级但 Level 不是数字' % lab)
        if kind == 'SUBLEVEL' and col(h, r, 'Hd') in ('', '****') and col(h, r, 'Bab') in ('', '****', '0') and col(h, r, 'Fort') in ('', '****', '0'):
            bad('fork_variant', '%s 是 SUBLEVEL 但 Hd／Bab／豁免全空——大概该是 ALT' % lab)
        if kind == 'SUBLEVEL' and col(h, r, 'Races') in ('', '****'):
            bad('fork_variant', '%s 是 SUBLEVEL 但 Races 空（空＝任何种族都能选）' % lab)
        if 'NEED' in ' '.join(r):
            bad('fork_variant', '%s 含 NEED 占位，不可交' % lab)
        for g0 in ints(col(h, r, 'Gives')):
            if g0.split('@')[0] in ('300',):
                bad('fork_variant', '%s Gives 了 300（基础表是 AuraCourage），请确认' % lab)
        for s in ints(col(h, r, 'Replaces')):
            if (cls, s) not in slot_names:
                bad('fork_variant', '%s 取代的槽 %s 没在草稿 fork_vslot 里（职业 %s）' % (lab, s, cls))
        for g in ints(col(h, r, 'Gives')):
            m = re.fullmatch(r'(\d+)@(\d+)', g)
            if not m or not known(int(m.group(1))):
                bad('fork_variant', '%s 的 Gives「%s」格式或专长号不对' % (lab, g))
        for rc in ints(col(h, r, 'Races')):
            if not rc.isdigit() or int(rc) >= n_race:
                bad('fork_variant', '%s 种族行 %s 不存在' % (lab, rc))
        for sk in ints(col(h, r, 'SkillAdd')) + ints(col(h, r, 'SkillDrop')):
            if not sk.isdigit() or int(sk) >= n_skill:
                bad('fork_variant', '%s 技能行 %s 不存在' % (lab, sk))

    # 技能／命中／属性
    for fn, key, limit in (('fork_feat_skill', 'Skill', n_skill), ('fork_feat_hit', 'BaseItems', n_item)):
        h, rows = read2da(os.path.join(OUT, fn + '.draft.2da'))
        for r in rows or []:
            f = col(h, r, 'Feat')
            if not f.isdigit() or not known(int(f)):
                bad(fn, '专长 %s 查不到' % f)
            for v in ints(col(h, r, key)):
                if not v.isdigit() or int(v) >= limit:
                    bad(fn, '%s %s 超出 PRC8 的行数 %d' % (key, v, limit))
            if not re.fullmatch(r'-?\d+', col(h, r, 'Amount' if key == 'Skill' else 'Bonus') or 'x'):
                bad(fn, '专长 %s 的加值不是整数' % f)

    # fork_foe：Bonus 非 0、Damage 0/1、Race 单一数字、Skills 是 skills.2da 标签（不是行号、不用分号）
    h, rows = read2da(os.path.join(OUT, 'fork_foe.draft.2da'))
    for r in rows or []:
        f = col(h, r, 'Feat')
        if not f.isdigit() or not known(int(f)):
            bad('fork_foe', '专长 %s 查不到' % f)
        b = col(h, r, 'Bonus')
        if not re.fullmatch(r'\d+', b) or int(b) == 0:
            bad('fork_foe', '专长 %s 的 Bonus「%s」要正整数（0 会被引擎略过）' % (f, b))
        if col(h, r, 'Damage') not in ('0', '1', '****', ''):
            bad('fork_foe', '专长 %s 的 Damage 只认 0 或 1' % f)
        race = col(h, r, 'Race')
        if race not in ('', '****') and (not race.isdigit() or int(race) >= n_race):
            bad('fork_foe', '专长 %s 的 Race「%s」要单一种族行（多个就拆成多列）' % (f, race))
        sk = col(h, r, 'Skills')
        if ';' in sk or re.fullmatch(r'[\d,]+', sk or 'x'):
            bad('fork_foe', '专长 %s 的 Skills「%s」要 skills.2da 的标签、逗号隔开（不是行号）' % (f, sk))

    # 取代 SCRIPT 类槽：引擎只认 FEAT／PROF／BONUSFEAT 的槽，SCRIPT 槽取代了原特性不会被移掉
    kinds = {}
    h2, sl = read2da(os.path.join(OUT, 'fork_vslot.draft.2da'))
    for r in sl or []:
        kinds[(col(h2, r, 'Class'), col(h2, r, 'Slot'))] = (col(h2, r, 'Kind'), col(h2, r, 'Feats'))
        if col(h2, r, 'Kind') in ('FEAT', 'PROF') and col(h2, r, 'Feats') in ('', '****'):
            bad('fork_vslot', '槽 %s 是 %s 却没填 Feats' % (col(h2, r, 'Slot'), col(h2, r, 'Kind')))
    h3, vv = read2da(os.path.join(OUT, 'fork_variant.draft.2da'))
    for r in vv or []:
        for sname in ints(col(h3, r, 'Replaces')):
            k = kinds.get((col(h3, r, 'Class'), sname), ('', ''))[0]
            if k in ('SCRIPT', 'SKILL', 'HD'):
                bad('fork_variant', '%s 取代的槽 %s 是 %s，取代不会移掉原特性（引擎只认 FEAT／PROF／BONUSFEAT；CASTING 靠 GainTable／KnownTable）' % (col(h3, r, 'Label'), sname, k))
    # 其它草稿表：表头要和 FORK_API.md 里的栏位一致，常见的引用栏位查行号
    api = ''
    pth = "E:/Claude/Openwinter/fork/.claude/worktrees/zh-newsys-variants-b008b7/docs/FORK_API.md"
    if os.path.exists(pth):
        api = open(pth, encoding='utf-8').read()
    done = {'fork_vslot', 'fork_variant', 'fork_feat_skill', 'fork_feat_hit', 'fork_foe'}
    for fn in sorted(os.listdir(OUT)):
        m = re.fullmatch(r'(fork_\w+)\.draft\.2da', fn)
        if not m or m.group(1) in done:
            continue
        tname = m.group(1)
        h, rows = read2da(os.path.join(OUT, fn))
        line = re.search(r'^\| `%s` \| ([^|]*)\|' % re.escape(tname), api, re.M)
        if not line:
            bad(fn, '%s 在 FORK_API.md 里找不到定义（表名对吗？）' % tname); continue
        want = re.findall(r'[A-Za-z_]+', re.split(r'[（(]', line.group(1))[0])
        if h[:len(want)] != want:
            bad(fn, '表头 %s 与文件定义 %s 不一致' % (h, want))
        for r in rows or []:
            if len(r) - 1 != len(h):
                bad(fn, '第 %s 行栏数 %d ≠ 表头 %d' % (r[0], len(r) - 1, len(h)))
            f = col(h, r, 'Feat')
            if 'Feat' in h and f not in ('', '****') and not (f.isdigit() and known(int(f))):
                bad(fn, '第 %s 行专长 %s 查不到' % (r[0], f))
            if any(x in ('NEED', 'unsure') for x in r[1:]):
                bad(fn, '第 %s 行含 NEED／unsure 占位，不可交（改记 待补内容.tsv）' % r[0])
            if 'Spell' in h and tname in ('fork_spelllist', 'fork_spellschool', 'fork_spont') and not col(h, r, 'Spell').isdigit():
                bad(fn, '第 %s 行 Spell「%s」要是 spells.2da 行号，不是标签' % (r[0], col(h, r, 'Spell')))
            if tname == 'fork_natac':
                bad(fn, 'fork_natac 只能放无条件天生护甲；有条件的（穿甲、对某类）不要写进来：请逐列在回报说明依据')
            c = col(h, r, 'Class')
            if 'Class' in h and c not in ('', '****') and not (c.isdigit() and int(c) < n_class):
                bad(fn, '第 %s 行职业 %s 不存在' % (r[0], c))
    # 待补内容.tsv
    p = os.path.join(OUT, '待补内容.tsv')
    if os.path.exists(p):
        for i, r in enumerate(csv.reader(open(p, encoding='utf-8'), delimiter='	')):
            if i == 0:
                if r[:4] != ['ID', 'Feat', 'NeedKind', 'Description']:
                    bad('待补内容.tsv', '表头要 ID Feat NeedKind Description')
            elif r and (len(r) < 4 or r[2] not in ('SPELL', 'SCRIPT', 'VFX', 'CREATURE')):
                bad('待补内容.tsv', '第 %d 行 NeedKind 要是 SPELL／SCRIPT／VFX／CREATURE' % (i + 1))

    # 分类
    for tag, inv in (('A', '清點-A-UA地城沙暴.tsv'), ('B', '清點-B-完美系列種族書.tsv')):
        p = os.path.join(OUT, '分類-%s.tsv' % tag)
        if not os.path.exists(p):
            bad('分類-%s.tsv' % tag, '不存在'); continue
        n_inv = sum(1 for _ in open(os.path.join(HERE, inv), encoding='utf-8')) - 1
        rows = list(csv.reader(open(p, encoding='utf-8'), delimiter='\t'))[1:]
        if len(rows) != n_inv:
            bad('分類-%s.tsv' % tag, '行数 %d ≠ 清点表 %d' % (len(rows), n_inv))
        for r in rows:
            if len(r) < 3 or r[1] not in CATS:
                bad('分類-%s.tsv' % tag, '「%s」Category 不在 %s' % (r[0] if r else '?', sorted(CATS)))
            elif r[1] in ('NEW', 'SYS', 'SKIP') and (len(r) < 5 or not r[-1].strip()):
                bad('分類-%s.tsv' % tag, '「%s」%s 要有 Notes' % (r[0], r[1]))

    print('专长 %d 个、问题 %d 个' % (len(new_feats), len(problems)))
    for p in problems:
        print(' -', p)
    sys.exit(1 if problems else 0)


main()
