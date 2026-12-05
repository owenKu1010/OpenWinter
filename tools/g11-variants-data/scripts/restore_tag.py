"""在 merged/ 之后跑：按各变体 Gives 专长是否有效果表算还原度，写 fork_variant 的 Restore 栏（FULL／PART／NONE）与 變體還原狀態.tsv。
FULL＝每个给的专长都有效果表且说明没写“未做”；PART＝有些有效果；NONE＝只有标记专长。临时标签，接口做好后以实际为准。"""
import re, glob, collections, os
HERE = os.path.dirname(os.path.abspath(__file__)); os.chdir(HERE)
def rd(p):
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    return L[1].split(), [re.findall(r'"[^"]*"|\S+', l)[1:] for l in L[2:]]
eff = {}
for p in glob.glob('merged/fork_*.2da') + glob.glob('merged/cls_*.2da'):
    if 'fork_variant' in p or 'fork_vslot' in p: continue
    h, r = rd(p)
    if 'Feat' in h:
        i = h.index('Feat')
        for x in r: eff.setdefault(x[i], set()).add(os.path.basename(p)[:-4])
feats = {l.split('\t')[0]: l.split('\t')[2] for l in open('merged/feats.tsv', encoding='utf-8').read().splitlines()[1:]}
h, V = rd('merged/fork_variant.2da')
if 'Restore' in h: i = h.index('Restore'); h = h[:i]; V = [r[:i] for r in V]
EXTRA = ['TrapSense', 'LeaveOnSave', 'Companion', 'FoeStep', 'FoeBoost', 'FoeSkills', 'FoeEvery', 'FoeTypes', 'CompanionRow', 'CompanionList', 'ReplaceSpells', 'CastAbility', 'BonusAbility', 'PickTable', 'SkillAdd', 'SkillDrop', 'KnownTable', 'CastType', 'BabProg']
res = {}; rows = []
for r in V:
    v = dict(zip(h, r))
    gives = [g.split('@')[0] for g in v['Gives'].split(';') if g not in ('****', '')]
    ok = [g for g in gives if g in eff or (g.isdigit() and int(g) < 28480)]
    bad = [g for g in gives if g not in ok]
    extra = [c for c in EXTRA if v.get(c, '****') != '****']
    stats = v['Kind'] == 'SUBLEVEL' and any(v.get(c, '****') not in ('****', '0') for c in ('Hd', 'Bab', 'Fort', 'Ref', 'Will'))
    dp = bool(re.search(r'not_modelled|not_modeled|are_not|is_not|\(not', v['Desc']))
    s = 'FULL' if (not bad) and not dp and (gives or extra or stats) else ('PART' if ok or extra or stats else 'NONE')
    res[v['Label']] = s; rows.append((v['Label'], v['Kind'], v['Class'], s, ';'.join('%s(%s)' % (g, feats.get(g, '?')) for g in bad)))
print(collections.Counter(res.values()))
open('變體還原狀態.tsv', 'w', encoding='utf-8', newline='\n').write('Label\tKind\tClass\tRestore\t无效果的专长（仅标记，能力未实现）\n' + '\n'.join('\t'.join(x) for x in rows) + '\n')
out = ['2DA V2.0', '', '  ' + ' '.join(h + ['Restore'])]
for i, r in enumerate(V): out.append(' '.join([str(i)] + r + [res[r[0]]]))
open('merged/fork_variant.2da', 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
