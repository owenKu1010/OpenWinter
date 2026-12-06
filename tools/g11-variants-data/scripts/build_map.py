"""建精确对照表：清点 354 项 <-> merged/fork_variant 的变体列。只读输入，输出 對照表-精確.tsv。"""
import csv, re, collections, sys
sys.stdout.reconfigure(encoding='utf-8')
rd = lambda p: list(csv.reader(open(p, encoding='utf-8'), delimiter='\t'))
A = rd('清點-A-UA地城沙暴.tsv')[1:]; B = rd('清點-B-完美系列種族書.tsv')[1:]
CA = {r[0]: r for r in rd('ds_out/分類-A.tsv')[1:]}; CB = {r[0]: r for r in rd('ds_out/分類-B.tsv')[1:]}
VA = {r[0]: r for r in rd('ds_out/variants-all.tsv')[1:]}; DSM = {r[0]: r for r in rd('ds_out/對照表.tsv')[1:]}
L = [l for l in open('merged/fork_variant.2da', encoding='utf-8') if l.strip()]
H = L[1].split(); VR = []
for l in L[2:]:
    t = re.findall(r'"[^"]*"|\S+', l)[1:]; VR.append(dict(zip(H, t)))
def zh(s):   # 取中文名（去英文、括号、(Ex) 等）
    s = re.split(r'[ _]?[A-Za-z(（]', s.strip())[0]; return s.strip('_ ·')
def cn_class(s): return re.split(r'[ A-Za-z]', s.strip())[0]
CLS = {'野蠻人': 0, '野蛮人': 0, '吟遊詩人': 1, '吟游诗人': 1, '牧師': 2, '牧师': 2, '德魯伊': 3, '德鲁伊': 3, '戰士': 4, '战士': 4, '武僧': 5, '聖武士': 6, '圣武士': 6, '遊俠': 7, '游侠': 7, '巡林客': 7, '遊蕩者': 8, '游荡者': 8, '盜賊': 8, '術士': 9, '术士': 9, '法師': 10, '法师': 10}
def cls_of(name):
    for k, v in sorted(CLS.items(), key=lambda x: -len(x[0])):
        if k in name: return v
    return None
used = set(); rows = []
byname = collections.defaultdict(list)
for i, v in enumerate(VR): byname[zh(v['Name'].replace('_', ' ').split(' ')[0])].append(i)
def find(label, cname, cls):
    for i, v in enumerate(VR):
        if v['Label'] == label and i not in used: return i
    k = zh(cname)
    if k:
        for i in byname.get(k, []):
            if i in used: continue
            if cls is None or str(cls) == VR[i]['Class']: return i
    return None
mine = {'矛專攻': 'KoboldFighter1', '閃避': 'KoboldFighter1', '體質提升': 'KoboldFighter2', '力量提升': 'KoboldFighter4',
        '快速撤退': 'KoboldRogue1', '靈機尋阱': 'KoboldRogue3', '精通陷阱感知': 'KoboldRogue8', '蹦跳閃避': 'KoboldRogue8',
        '斧頭專攻': 'StoneAxeFocus', '種族宿敵': 'StoneFoe', '劍刃專攻': 'HalfElfBladeFocus', '地下步伐': 'KoboldRangerUnderfoot'}
MANUAL = {'GnomeFoe': 'RoS石之族裔(進階/職業變體)#67', 'ElfFoe': 'RotW荒野族裔(角色選項/種族替換等級)#91', 'KoboldFoe': 'RotD龙之族裔(第六章)#130', 'SpontDivCleric': 'UA-69', 'SpontDivDruid': 'UA-70', 'DragonSmite': 'RotD龙之族裔(第六章)#148', 'DraconicLore': 'RotD龙之族裔(第六章)#127', 'DraconicHeritage': 'RotD龙之族裔(第六章)#141', 'HeavyArmorTrainingDeep': 'RoS石之族裔(進階/職業變體)#46', 'MountainStoutness': 'RoS石之族裔(進階/職業變體)#56', 'SmallStature': 'RotW荒野族裔(角色選項/種族替換等級)#103', 'BoarTotemRage': 'UA-16', 'PenetratingAttack': 'DS-12', 'PolarFamiliar': 'FROST-05', 'DivinerForeknowledge': 'UA-51', 'EnchanterLastingCharm': 'UA-54', 'EvokerOvercomeResistance': 'UA-57', 'IntuitiveMagic': 'PHB2-17', 'NatureBard': 'UA-07', 'PaladinOfLiberty': 'RotW荒野族裔(角色選項/種族替換等級)#89', 'DruidSandwalker': 'SAN-04', 'RangerSandwalker': 'SAN-09', 'ClericWarrior': 'UA-68', 'DruidHeatEndurance': 'SAN-05', 'RangerHeatEndurance': 'SAN-08', 'BurrowCompanion': 'RoS石之族裔(進階/職業變體)#68', 'PaladinOfSlaughter': 'UA-02', 'AbjurerEnergyWard': 'UA-43', 'EvokerEnergySubstitution': 'UA-56', 'TransmuterSpellSwap': 'UA-66', 'AquaticFamiliar': 'STORM-09', 'PaladinOfFreedom': 'UA-03'}
MAN_ID = {v: k for k, v in MANUAL.items()}
def row(id_, src, cls_name, name, cat, notes):
    cl = cls_of(cls_name)
    lab = None
    vid = VA.get(id_)
    i = None
    if id_ in MAN_ID:
        j = [x for x, v in enumerate(VR) if v['Label'] == MAN_ID[id_] and x not in used]
        i = j[0] if j else None
    if i is None: i = find(vid[1] if vid else '', zh(name) or (vid[3] if vid else ''), cl)
    if i is None and vid: i = find('', zh(vid[3]), cl)
    if i is None:   # 我自己的（简体名对不上繁体清点）
        for k, lb in mine.items():
            if zh(name).startswith(k) and (cl in (4, 8, 7) ):
                j = [x for x, v in enumerate(VR) if v['Label'] == lb and x not in used]
                if j and ((lb.startswith('KoboldFighter') and cl == 4 and '狗' in cls_name) or (lb.startswith('KoboldRogue') and cl == 8 and '狗' in cls_name)
                          or (lb == 'StoneAxeFocus' and '矮' in cls_name and cl == 4) or (lb == 'StoneFoe' and '矮' in cls_name and cl == 4) or (lb == 'HalfElfBladeFocus' and '半精靈' in cls_name)
                          or (lb == 'KoboldRangerUnderfoot' and '狗' in cls_name and cl == 7)): i = j[0]; break
    if i is not None:
        used.add(i); st, lab = 'DONE', VR[i]['Label']
    else:
        st = {'NEW': 'TODO-新機制', 'SYS': 'SYS', 'SKIP': 'SKIP', 'SLOT': 'TODO-槽'}.get(cat, 'TODO')
    rows.append([id_, src, cls_name.strip(), name.strip(), cat, st, lab or '', DSM.get(id_, ['', '', '', ''])[3] if st != 'DONE' else '', notes[:80]])
for r in A:
    row(r[0], r[1], r[3], r[5], CA.get(r[0], ['', ''])[1], CA.get(r[0], ['', '', '', '', ''])[4])
for n, r in enumerate(B, 1):
    key = [k for k in CB if k.endswith('#%d' % n)]
    k = key[0] if key else None
    row(k or ('B#%d' % n), r[0], r[1], r[2], CB[k][1] if k else '', CB[k][4] if k else '')
with open('對照表-精確.tsv', 'w', encoding='utf-8', newline='') as f:
    w = csv.writer(f, delimiter='\t'); w.writerow(['ID', '書', '職業', '變體名', '分類', 'Status', 'Label', 'DS原因', '備註']); w.writerows(rows)
c = collections.Counter(r[5] for r in rows); print(len(rows), c)
print('未用到的变体列', len(VR) - len(used), [VR[i]['Label'] for i in range(len(VR)) if i not in used][:25])
