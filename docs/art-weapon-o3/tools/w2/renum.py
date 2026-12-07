# -*- coding: utf-8 -*-
# 把 w2/out 的 wzq* 模型改成「借用列 ItemClass ＋ 新部件號」（baseitems 不動）→ w2/out2/，並重寫併入清單.tsv
import os, sys, glob, shlex, struct, re
HERE = os.path.dirname(os.path.abspath(__file__)); P = r'E:\Claude\Openwinter\專案資料'
sys.path.insert(0, P + r'\classgen'); import keybif
ITEMS = {3: 'wzqg3', 4: 'wzqg4', 7: 'wzqg7', 8: 'wzqg8', 9: 'wzqg9', 10: 'wzqga', 11: 'wzqgb', 12: 'wzqgc', 16: 'wzqgg', 17: 'wzqgh', 18: 'wzqgi', 19: 'wzqgj',
         32: 'wzqmc', 35: 'wzqbb', 36: 'wzqbm', 49: 'wzqep', 50: 'wzqgp', 51: 'wzqls', 59: 'wzqgt', 63: 'wzqal', 72: 'wzqbh', 76: 'wzqbm', 78: 'wzqky', 87: 'wzqrs', 93: 'wzqsc',
         107: 'wzqsf', 109: 'wzqpc', 128: 'wzqvj', 130: 'wzqss', 131: 'wzqsd', 136: 'wzqtb', 137: 'wzqxb', 144: 'wzqst', 145: 'wzqfl', 150: 'wzqms'}
fw = {}
L = open(P + r'\k_wish\fork_weapons.2da', encoding='utf-8').read().split('\n'); head = L[2].split()
for l in L[3:]:
    if l.strip():
        c = shlex.split(l); fw[int(c[0])] = dict(zip(head, c[1:]))
bi = {}
for l in open(P + r'\遷移\暫存\O3\第二階段\baseitems_507_weapons.tsv', encoding='utf-8'):
    c = l.rstrip('\n').split('\t')
    if c[0].isdigit(): bi[int(c[0])] = (c[1], c[2].lower(), int(c[4]))
used = {n for (n, t) in keybif._load(keybif.GAME + r'\data\nwn_base.key') if t == 2002}
if os.path.exists(keybif.GAME + r'\data\nwn_retail.key'):
    used |= {n for (n, t) in keybif._load(keybif.GAME + r'\data\nwn_retail.key') if t == 2002}
docs = os.path.expanduser(r'~\Documents\Neverwinter Nights')
for h in glob.glob(docs + r'\hak\*.hak'):
    with open(h, 'rb') as f:
        hd = f.read(160); n, off = struct.unpack_from('<I', hd, 16)[0], struct.unpack_from('<I', hd, 24)[0]
        f.seek(off); k = f.read(24 * n)
    for i in range(n):
        if struct.unpack_from('<H', k, i * 24 + 20)[0] == 2002: used.add(k[i * 24:i * 24 + 16].rstrip(b'\0').decode('latin1').lower())
used |= {os.path.splitext(f)[0].lower() for f in os.listdir(docs + r'\override') if f.lower().endswith('.mdl')} if os.path.isdir(docs + r'\override') else set()

out2 = os.path.join(HERE, 'out2'); os.makedirs(out2, exist_ok=True)
done, taken, rows, files = {}, set(), [], 0
for row, pre in ITEMS.items():
    w = fw[row]; borrow = int(w['Borrow']); label, cls, mt = bi[borrow]
    single = os.path.exists(os.path.join(HERE, 'out', pre + '_011.mdl'))
    assert single == (mt == 0), (row, w['Label'], borrow, label, mt, single)
    suf = [''] if single else ['_b', '_m', '_t']
    if (pre, cls) not in done:
        num = next(x for x in range(251, 100, -10) if (cls, x) not in taken and not any(f'{cls}{s}_{x:03d}' in used for s in suf))
        taken.add((cls, num)); done[pre, cls] = num
        for s in suf:
            old, new = f'{pre}{s}_011', f'{cls}{s}_{num:03d}'
            t = open(os.path.join(HERE, 'out', old + '.mdl'), encoding='latin1', newline='').read()
            open(os.path.join(out2, new + '.mdl'), 'w', encoding='latin1', newline='').write(t.replace(old, new)); files += 1
    rows.append((row, w['Label'], w['Name'], borrow, label, cls, mt, done[pre, cls]))
T = ['目標表／檔\t動作\t來源路徑\t列號或範圍\t說明\t交付日期\t狀態',
     f'hak: 模型檔（新檔）\t新檔\t遷移/暫存/O3/w2/out2/（{files} 個 .mdl；貼圖沿用已在 hak 的 wzo3_tex）\t—\t借用列 ItemClass＋新部件號；baseitems.2da 不用改任何列。與遊戲 key、Documents 全部 hak、override 查過無重名。使用者 2026-12-07：槍械要正式開放\t2026-12-07\t待A']
for r in rows:
    T.append(f'集市藍圖（R）：fork_weapons 第 {r[0]} 列 {r[1]} {r[2]}\t改欄\t—\tModelPart{"1" if r[6] == 0 else "1／2／3"}\t借 baseitems {r[3]}（{r[4]}，ItemClass {r[5]}）；部件號改為 {r[7]}\t2026-12-07\t待R（A 併入後）')
T.append('不做\t—\t—\tfork_weapons 103 razored_armor\t護甲配件，非手持武器\t2026-12-07\t略過')
open(os.path.join(HERE, '併入清單.tsv'), 'w', encoding='utf-8').write('\n'.join(T) + '\n')
for r in rows: print(r[0], r[1], r[3], r[5], r[7])
print('files', files, 'used mdl names', len(used))
