"""在 merged/ 之后跑：按各变体 Gives 专长是否有效果表算还原度，写 fork_variant 的 Restore 栏（FULL／PART／NONE）与 變體還原狀態.tsv。
FULL＝每个给的专长都有效果表且说明没写“未做”；PART＝有些有效果；NONE＝只有标记专长。临时标签，接口做好后以实际为准。"""
import re, glob, collections, os
HERE = os.path.dirname(os.path.abspath(__file__)); os.chdir(HERE)
def rd(p):
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    return L[1].split(), [re.findall(r'"[^"]*"|\S+', l)[1:] for l in L[2:]]
eff = {}; veff = set()
for p in glob.glob('merged/fork_*.2da') + glob.glob('merged/cls_*.2da'):
    if 'fork_variant' in p or 'fork_vslot' in p: continue
    h, r = rd(p)
    if 'Feat' in h:
        i = h.index('Feat')
        for x in r: eff.setdefault(x[i], set()).add(os.path.basename(p)[:-4])
    if 'Kind' in h and 'Id' in h and 'Bypass' in h:   # fork_reduction Kind=feat：Id 是专长
        for x in r:
            if x[h.index('Kind')] == 'feat': eff.setdefault(x[h.index('Id')], set()).add('fork_reduction')
    if 'Variant' in h:   # 12-07 夜：效果表直接以变体标签为键（fork_companion_mod、fork_auraeffect）
        i = h.index('Variant')
        for x in r:
            if x[i] != '****': veff.add(x[i])
for l in open('feat_cols.tsv', encoding='utf-8').read().splitlines()[1:]:   # feat.2da 分叉栏（ForkTrack 等）也算效果
    eff.setdefault(l.split()[0], set()).add('feat_cols')
eff.setdefault('29001', set()).add('fork_spellpick(S)')
eff.setdefault('28636', set()).add('A12 fork_inc_feat SHAPE')   # 效果表在魂能线（A12 850b7722），不在本线 merged
feats = {l.split('\t')[0]: l.split('\t')[2] for l in open('merged/feats.tsv', encoding='utf-8').read().splitlines()[1:]}
h, V = rd('merged/fork_variant.2da')
if 'Restore' in h: i = h.index('Restore'); h = h[:i]; V = [r[:i] for r in V]
EXTRA = ['SunMoon', 'TransmuteMemory', 'TrapSense', 'LeaveOnSave', 'Companion', 'FoeStep', 'FoeBoost', 'FoeSkills', 'FoeEvery', 'FoeTypes', 'CompanionRow', 'CompanionList', 'ReplaceSpells', 'CastAbility', 'BonusAbility', 'PickTable', 'SkillAdd', 'SkillDrop', 'KnownTable', 'CastType', 'BabProg', 'Pick', 'DomainGive', 'SlotLoss', 'KnownLoss', 'UsesAdj', 'MonkAcLoss', 'WildSize', 'CompanionAdd', 'SetLocal', 'TrapGuard', 'BreakStr', 'WallSlam', 'DisarmSeconds', 'SpecialistSlots', 'ExtraOpposed', 'TopSlots', 'SpecialtyDescriptor', 'SpecialtySubschool', 'NoSpecialist']
res = {}; rows = []
for r in V:
    v = dict(zip(h, r))
    gives = [g.split('@')[0] for g in v['Gives'].split(';') if g not in ('****', '')]
    ok = [g for g in gives if g in eff or (g.isdigit() and int(g) < 28480)]
    bad = [g for g in gives if g not in ok]
    if v.get('SetLocal', '****') != '****' and v['Label'] != 'SubDragonbornPaladinL5': ok, bad = ok + bad, []   # 靠生物整数起作用的（617），标记专长本身不用表
    if v['Label'] in veff: ok, bad = ok + bad, []   # 效果表以变体标签为键，给的标记专长不用再各有表
    extra = [c for c in EXTRA if v.get(c, '****') != '****']
    stats = v['Kind'] == 'SUBLEVEL' and any(v.get(c, '****') not in ('****', '0') for c in ('Hd', 'Bab', 'Fort', 'Ref', 'Will'))
    dp = bool(re.search(r'not_modelled|not_modeled|are_not|is_not|\(not|尚未实作|尚未实装', re.sub(r'（部分尚未实作，待接口_\d+）|（尚未实作，待接口_\d+：整项效果）', '', v['Desc'])))
    s = 'FULL' if (not bad) and not dp and (gives or extra or stats) else ('PART' if ok or extra or stats else 'NONE')
    res[v['Label']] = s; rows.append((v['Label'], v['Kind'], v['Class'], s, ';'.join('%s(%s)' % (g, feats.get(g, '?')) for g in bad)))
# Source（书码）：先取 對照表-精確.tsv 的“書”栏开头英数字，对不上的手写／混合标签用下表
import csv, os
SRC = {}
for x in list(csv.reader(open('對照表-精確.tsv', encoding='utf-8'), delimiter='	'))[1:]:
    b = re.match(r'[A-Za-z0-9]+', x[1])
    if not b: continue
    code = {'CITY': 'City', 'DS': 'DScape', 'SAN': 'Sand', 'STORM': 'Storm', 'FROST': 'Frost'}.get(b.group(0), b.group(0))
    for lab in re.split(r'[;,\s]+', x[6]):
        if lab: SRC[lab] = code
MANUAL = {'KoboldRogue3': 'RotD', 'PoolOfHealing': 'CC', 'ViewSpiritWorld': 'CC', 'ArmorOfGod': 'CC', 'Resolute': 'CC', 'FavouredSoulSensePrey': 'DotU', 'SpiritualConnection': 'CC', 'ShamanicInvocation': 'DrM', 'WhirlwindRage': 'UA', 'DivineBard': 'UA', 'RebukeDragonsCleric': 'DrM', 'RebukeDragonsPaladin': 'DrM',
          'RavenloftTurnCleric': 'RPH', 'RavenloftTurnPaladin': 'RPH', 'WindAffinity': 'RotW', 'SenseDragonblood': 'RotD', 'LuckyRogue': 'RotW',
          'DurableMonk': 'UA', 'ArcaneEarthbond': 'RoS', 'RockSkin': 'RoS', 'EarthCompanion': 'RoS', 'DisruptingAttack': 'PHB2', 'AuraOfAwe': 'RoD',
          'AbjurerProtectiveAura': 'UA', 'TransmuterAugmentAttribute': 'UA', 'AnimateObject': 'City', 'SubGnomeRangerL4': 'RoS', 'BardScholar': 'UA',
          'SoulwarpStrike': 'CM', 'DraconicFist': 'DrM', 'SorcererAnimalCompanion': 'UA', 'WizardAnimalCompanion': 'UA'}
for k in V:
    pass

exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'auto_source.py'), encoding='utf-8').read())
def source(lab):
    if lab in MANUAL: return MANUAL[lab]
    if lab in AUTO: return AUTO[lab]
    if lab.startswith(('Totem', 'ArcaneDomain')): return 'UA'
    if re.match(r'Sub\w+(Incarnate|Soulborn|Totemist)L\d+$', lab): return 'MoI'
    return SRC.get(lab, '****')
print(collections.Counter(res.values()))
open('變體還原狀態.tsv', 'w', encoding='utf-8', newline='\n').write('Label\tKind\tClass\tRestore\t无效果的专长（仅标记，能力未实现）\n' + '\n'.join('\t'.join(x) for x in rows) + '\n')
if 'Source' in h: i = h.index('Source'); h = h[:i]; V = [r[:i] for r in V]
out = ['2DA V2.0', '', '  ' + ' '.join(h + ['Restore', 'Source'])]
for i, r in enumerate(V): out.append(' '.join([str(i)] + r + [res[r[0]], source(r[0])]))
print('Source 未对上：', [r[0] for r in V if source(r[0]) == '****'])
open('merged/fork_variant.2da', 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
