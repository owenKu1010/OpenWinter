# -*- coding: utf-8 -*-
# 經典規則下引擎退回部件圖示：out2 的每個新號 mdl 複製借用類別現有的 i*.tga → out2/
import os, re, sys, glob, struct
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, r'E:\Claude\Openwinter\專案資料\classgen'); import keybif
OUT = os.path.join(HERE, 'out2'); docs = os.path.expanduser(r'~\Documents\Neverwinter Nights')
hak = {}   # name -> (hak, resid)
for h in glob.glob(docs + r'\hak\*.hak'):
    with open(h, 'rb') as f:
        hd = f.read(160); n = struct.unpack_from('<I', hd, 16)[0]; ok, orr = struct.unpack_from('<II', hd, 24)
        f.seek(ok); k = f.read(24 * n)
    for i in range(n):
        if struct.unpack_from('<H', k, i * 24 + 20)[0] == 3:
            name = k[i * 24:i * 24 + 16].rstrip(b'\0').decode('latin1').lower()
            if name not in hak or os.path.basename(h) == 'prc8_2d5c.hak': hak[name] = (h, struct.unpack_from('<I', k, i * 24 + 16)[0], orr)
keys = set()
for kf in ('nwn_base.key', 'nwn_retail.key'):
    p = os.path.join(keybif.GAME, 'data', kf)
    if os.path.exists(p): keys |= {n for (n, t) in keybif._load(p) if t == 3}
def read(name):
    if name in hak:
        h, rid, orr = hak[name]
        with open(h, 'rb') as f:
            f.seek(orr + rid * 8); off, size = struct.unpack('<II', f.read(8)); f.seek(off); return f.read(size)
    return keybif.read(name, 3)
allnames = set(hak) | keys
made, missing = [], []
for m in sorted(glob.glob(OUT + r'\*.mdl')):
    new = os.path.basename(m)[:-4]; stem, num = new.rsplit('_', 1)
    icon = f'i{new}'
    assert icon not in allnames, ('icon exists', icon)
    cand = sorted((n for n in allnames if re.fullmatch(f'i{re.escape(stem)}_\\d{{3}}', n)), key=lambda n: (not n.endswith('_011'), n))
    if not cand: missing.append(icon); continue
    open(os.path.join(OUT, icon + '.tga'), 'wb').write(read(cand[0])); made.append((icon, cand[0]))
print('made', len(made), 'missing', len(missing), missing)
print(sorted({s for _, s in made}))
assert all(len(i) <= 16 for i, _ in made)
