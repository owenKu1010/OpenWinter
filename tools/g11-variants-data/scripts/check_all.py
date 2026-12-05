"""检查 merged/：Label 唯一、Excludes 存在、Gives 专长存在、Replaces 槽位存在、专长编号不重复且在登记范围。python -X utf8 -I -B check_all.py"""
import re, collections
def rd(p):
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    h = L[1].split()
    return h, [dict(zip(h, re.findall(r'"[^"]*"|\S+', l)[1:])) for l in L[2:]]
h, V = rd('merged/fork_variant.2da'); _, S = rd('merged/fork_vslot.2da')
F = [l.rstrip('\n').split('\t') for l in open('merged/feats.tsv', encoding='utf-8') if l.strip()][1:]
ids = collections.Counter(f[0] for f in F)
bad = []
for k, n in ids.items():
    if n > 1: bad.append(('重复专长号', k))
    if k.isdigit() and not (28480 <= int(k) <= 29129) and int(k) >= 28000: bad.append(('范围外', k))
labs = collections.Counter(v['Label'] for v in V)
bad += [('Label重复', k) for k, n in labs.items() if n > 1]
slots = {(s['Class'], s['Slot']) for s in S}
for v in V:
    for e in re.split('[;,]', v.get('Excludes', '')):
        if e not in ('****', '') and e not in labs: bad.append(('Excludes不存在', v['Label'], e))
    for g in re.split(';', v.get('Gives', '')):
        f = g.split('@')[0]
        if f in ('****', ''): continue
        if f.isdigit() and int(f) >= 28480 and f not in ids: bad.append(('Gives无专长', v['Label'], f))
    for r in re.split(';', v.get('Replaces', '')):
        r = r.split('@')[0]
        if r in ('****', ''): continue
        if v['Kind'] != 'RACIAL' and (v['Class'], r) not in slots and v['Class'] != '****' and not r.isdigit(): bad.append(('Replaces槽位不存在', v['Label'], v['Class'], r))
print('变体', len(V), '专长', len(F), '问题', len(bad))
for b in bad[:60]: print(b)
