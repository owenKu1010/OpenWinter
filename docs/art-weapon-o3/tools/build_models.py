# -*- coding: utf-8 -*-
# 四把武器（勾錘 wzhhh、矛斧 wzhur、刺鏈 wzhsc、捕網 wzhnt）的原創模型與貼圖產生器。全部程式生成，不含別處素材。
# 用法：py3d 的 python -X utf8 build_models.py  → 輸出到 out/（.mdl 與 wzo3_tex.tga）
# 造型座標：x=寬、y=厚、z=長；寫檔時轉成引擎座標 (X,Y,Z)=(y,z,x)，長度沿 +Y、右手握點在原點。
import os, math, numpy as np
from PIL import Image, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'out'); os.makedirs(OUT, exist_ok=True)
TEX = 'wzo3_tex'; S = 512
# ---------------------------------------------------------------- 貼圖集：tile = (x0,y0,w,h) 像素
TILES = {'steel': (0, 0, 128, 128), 'dark': (128, 0, 128, 128), 'brass': (256, 0, 128, 128), 'lead': (384, 0, 128, 128),
         'wood': (0, 128, 128, 256), 'leather': (128, 128, 128, 128), 'rope': (256, 128, 128, 128), 'band': (384, 128, 128, 128),
         'bevel': (128, 256, 128, 128), 'blade': (256, 256, 256, 256), 'darkwood': (0, 384, 128, 128)}
rng = np.random.default_rng(213)
def noise(w, h, bx, by):
    im = Image.fromarray((rng.random((h, w)) * 255).astype('uint8')).filter(ImageFilter.Kernel((3, 3), [1] * 9, 9))
    a = np.asarray(Image.fromarray((rng.random((max(2, h // by), max(2, w // bx))) * 255).astype('uint8')).resize((w, h), Image.BICUBIC), float) / 255
    return a * .7 + np.asarray(im, float) / 255 * .3 - .5
def tint(v, c): return np.clip(v[..., None] * np.array(c, float), 0, 255)
def texture():
    A = np.zeros((S, S, 3))
    def put(n, a): x, y, w, h = TILES[n]; A[y:y + h, x:x + w] = a
    def metal(w, h, c, amp, streak=(24, 2), spots=0):
        v = 1 + amp * noise(w, h, *streak) + amp * .7 * noise(w, h, 16, 16)
        for _ in range(spots):
            x, y, r = rng.integers(0, w), rng.integers(0, h), rng.uniform(1.2, 3.5); yy, xx = np.mgrid[0:h, 0:w]
            v -= .22 * np.exp(-((xx - x) ** 2 + (yy - y) ** 2) / r ** 2)
        for _ in range(14):   # 刮痕
            x, y, L, t = rng.integers(0, w), rng.integers(0, h), rng.integers(8, 34), rng.uniform(-.6, .6)
            for k in range(L):
                xx, yy = int(x + k * math.cos(t)), int(y + k * math.sin(t))
                if 0 <= xx < w and 0 <= yy < h: v[yy, xx] += .14
        return tint(v, c)
    put('steel', metal(128, 128, (118, 122, 129), .24, spots=24)); put('dark', metal(128, 128, (62, 62, 66), .30, (10, 10), 30))
    put('brass', metal(128, 128, (142, 106, 50), .25, spots=14)); put('lead', metal(128, 128, (98, 100, 106), .25, (12, 12), 26))
    def wood(w, h, c):
        x = np.arange(w) / w; v = np.ones((h, w))
        g = noise(w, h, 3, 64) * .8 + noise(w, h, 9, 90) * .5
        v += .45 * g + .10 * np.sin(2 * np.pi * (x[None, :] * 9 + noise(w, h, 40, 60) * 2))
        return tint(np.clip(v, .45, 1.5), c)
    put('wood', wood(128, 256, (116, 72, 38))); put('darkwood', wood(128, 128, (66, 42, 26)))
    v = 1 + .35 * noise(128, 128, 6, 6); y = np.linspace(0, 1, 128)[:, None]
    put('leather', tint(v * (.5 + .62 * np.sin(np.pi * np.clip(y, .02, .98)) ** .6), (98, 58, 34)))
    yy, xx = np.mgrid[0:128, 0:128] / 128.
    s = np.abs(np.sin(np.pi * (xx * 2 + yy * 8))); put('rope', tint((.45 + .62 * s ** .6) * (1 + .4 * noise(128, 128, 3, 3)), (158, 128, 82)))
    # 飾帶：黃銅底、內凹鋸齒紋
    b = metal(128, 128, (136, 102, 48), .22); t = np.abs(((xx * 8) % 1) - .5) * 2; m = np.abs(yy - (.28 + .44 * t)) < .07
    b[m] *= .38; b[(yy < .09) | (yy > .91)] *= .55; put('band', b)
    # 刃口斜面：v=0 內側 → v=1 刃口漸亮
    b = metal(128, 128, (150, 154, 161), .14, (2, 30)); put('bevel', np.clip(b * (.72 + .55 * yy[..., None] ** 1.5), 0, 255))
    # 斧面：深色鍛造面，兩道刻線
    yy2, xx2 = np.mgrid[0:256, 0:256] / 256.; b = metal(256, 256, (92, 95, 102), .30, (14, 14), 60)
    for p in (.60, .70): b[np.abs(xx2 - p) < .012] *= .42; b[np.abs(xx2 - p - .016) < .006] *= 1.3
    z = np.abs(((yy2 * 10) % 1) - .5) * 2; b[np.abs(xx2 - (.618 + .064 * z)) < .012] *= .5
    put('blade', np.clip(b, 0, 255))
    Image.fromarray(A.clip(0, 255).astype('uint8')).filter(ImageFilter.UnsharpMask(1, 40, 2)).save(os.path.join(OUT, TEX + '.tga'))
# ---------------------------------------------------------------- 幾何
V = lambda *a: np.array(a, float)
def nrm(v): l = np.linalg.norm(v); return v / l if l > 1e-9 else v
class Mesh:
    def __init__(s): s.v, s.t, s.f, s.map = [], [], [], {}
    def uv(s, tile, u, w):
        x, y, W, H = TILES[tile]; m = 1.5; return ((x + m + u * (W - 2 * m)) / S, 1 - (y + m + w * (H - 2 * m)) / S)
    def prim(s, verts, quads, tile):
        """quads：[(頂點索引...), (對應 uv...)]；自動翻正繞向（以整塊的中心算有號體積）"""
        verts = [V(*p) for p in verts]; tris = []
        for idx, uv in quads:
            for k in range(1, len(idx) - 1): tris.append(((idx[0], idx[k], idx[k + 1]), (uv[0], uv[k], uv[k + 1])))
        tris = [x for x in tris if np.linalg.norm(np.cross(verts[x[0][1]] - verts[x[0][0]], verts[x[0][2]] - verts[x[0][0]])) > 1e-9]
        c = sum(verts) / len(verts); vol = sum(np.dot(verts[a] - c, np.cross(verts[b] - c, verts[d] - c)) for (a, b, d), _ in tris)
        o, ot = len(s.v), len(s.t); s.v += verts
        for (a, b, d), (p, q, r) in tris:
            if vol < 0: b, d, q, r = d, b, r, q
            n = len(s.t); s.t += [s.uv(tile, *p), s.uv(tile, *q), s.uv(tile, *r)]; s.f.append((o + a, o + b, o + d, n, n + 1, n + 2))
    def tube(s, path, rad, n, tile, closed=False, cap=True, crease=35, reps=1, ref=None, ell=1):
        path = [V(*p) for p in path]; k = len(path); rad = list(rad) if hasattr(rad, '__len__') else [rad] * k
        rings = []; prev = None if ref is None else V(*ref)
        for i, p in enumerate(path):
            a = path[i - 1] if i or closed else p; b = path[(i + 1) % k] if i < k - 1 or closed else p
            t = nrm(b - a)
            if not t.any(): t = V(0, 0, 1)
            up = prev if prev is not None else (V(0, 1, 0) if abs(t[1]) < .9 else V(1, 0, 0))
            x = nrm(up - t * np.dot(up, t)); y = np.cross(t, x); prev = x
            rings.append([p + (x * math.cos(2 * math.pi * (j + .5) / n) * ell + y * math.sin(2 * math.pi * (j + .5) / n)) * rad[i] for j in range(n)])
        ln = [0]
        for i in range(1, k): ln.append(ln[-1] + max(1e-4, math.hypot(np.linalg.norm(path[i] - path[i - 1]), rad[i] - rad[i - 1])))
        tot = ln[-1] + (np.linalg.norm(path[0] - path[-1]) if closed else 0)
        dirs = [math.atan2(rad[i + 1] - rad[i], max(1e-6, np.linalg.norm(path[i + 1] - path[i]))) for i in range(k - 1)]
        verts, quads, idx = [], [], []
        for i in range(k):
            split = not closed and 0 < i < k - 1 and abs(dirs[i] - dirs[i - 1]) > math.radians(crease)
            a = len(verts); verts += rings[i]; b = a
            if split: b = len(verts); verts += rings[i]
            idx.append((a, b))      # a=前段用、b=後段用
        tri = lambda q: 1 - abs((q % 2) - 1)   # 鏡射重複，不跨出圖塊
        for i in range(k if closed else k - 1):
            i2 = (i + 1) % k; A, B = idx[i][1], idx[i2][0]; w0 = ln[i] / tot * reps; w1 = (ln[i2] if i2 else tot) / tot * reps
            if w1 - w0 < 1e-9: w1 = w0
            for j in range(n):
                j2 = (j + 1) % n; u0, u1 = j / n, (j + 1) / n
                quads.append(((A + j, A + j2, B + j2, B + j), ((u0, tri(w0)), (u1, tri(w0)), (u1, tri(w1)), (u0, tri(w1)))))
        if cap and not closed:
            for r, R in ((rings[0], rad[0]), (rings[-1], rad[-1])):
                if R < .002: continue
                a = len(verts); verts += r
                uv = [(.5 + .45 * math.cos(2 * math.pi * j / n), .5 + .45 * math.sin(2 * math.pi * j / n)) for j in range(n)]
                o = list(range(n)); o = o if r is rings[-1] else o[::-1]
                quads.append((tuple(a + j for j in o), tuple(uv[j] for j in o)))
        s.prim(verts, quads, tile)
    def lathe(s, prof, n, tile, at=(0, 0, 0), axis=(0, 0, 1), **k):
        at, ax = V(*at), nrm(V(*axis)); s.tube([at + ax * z for z, r in prof], [max(r, .0006) for z, r in prof], n, tile, **k)
    def wrap(s, z0, z1, r, k, tile='leather', n=8):
        d = (z1 - z0) / k
        for i in range(k): s.lathe([(0, r), (d * .2, r * 1.18), (d * .8, r * 1.18), (d, r)], n, tile, (0, 0, z0 + d * i), cap=False, crease=80)
    def flat(s, poly, th, tile):
        """XZ 多邊形平板（凸），平面貼圖"""
        k = len(poly); xs = [p[0] for p in poly]; zs = [p[1] for p in poly]; W = max(max(xs) - min(xs), max(zs) - min(zs))
        U = [((x - min(xs)) / W, (z - min(zs)) / W) for x, z in poly]; v, q = [], []
        for sg in (-1, 1): v += [(x, sg * th / 2, z) for x, z in poly]
        q += [(tuple(range(k)), tuple(U)), (tuple(range(2 * k - 1, k - 1, -1)), tuple(U[::-1]))]
        o = len(v)
        for i in range(k):
            j = (i + 1) % k; b = len(v); v += [v[i], v[j], v[k + j], v[k + i]]; q.append(((b, b + 1, b + 2, b + 3), (U[i], U[j], U[j], U[i])))
        s.prim(v, q, tile)
    def axe(s, root, mid, edge, t0, t1):
        """斧刃：root→mid 為厚面（blade 圖塊）、mid→edge 為斜面（bevel 圖塊）；三排點數相同"""
        k = len(root); xs = [p[0] for p in root + mid]; zs = [p[1] for p in edge]; x0, xw, z0, zw = min(xs), max(xs) - min(xs), min(zs), max(zs) - min(zs)
        fu = lambda p: (abs(p[0] - (x0 if abs(x0) < abs(x0 + xw) else x0 + xw)) / xw, (p[1] - z0) / zw)
        for sg in (-1, 1):
            R = [V(x, sg * t0 / 2, z) for x, z in root]; M_ = [V(x, sg * t1 / 2, z) for x, z in mid]; E = [V(x, 0, z) for x, z in edge]
            cen = V(0, -sg * 10, 0)   # 面外方向只看 y，直接指定繞向
            for a, b, tile in ((R, M_, 'blade'), (M_, E, 'bevel')):
                v, q = a + b, []
                for i in range(k - 1):
                    uv = (fu(root[i]), fu(root[i + 1]), fu(mid[i + 1]), fu(mid[i])) if tile == 'blade' else ((i / (k - 1), 0), ((i + 1) / (k - 1), 0), ((i + 1) / (k - 1), 1), (i / (k - 1), 1))
                    q.append(((i, i + 1, k + i + 1, k + i), uv))
                s.side(v, q, tile, V(0, sg, 0))
        for e, d in ((0, -1), (k - 1, 1)):   # 上下側面
            P = [(root[e], t0), (mid[e], t1), (edge[e], 0)]
            v = [V(p[0], -t / 2, p[1]) for p, t in P] + [V(p[0], t / 2, p[1]) for p, t in P]
            s.side(v, [((0, 1, 4, 3), ((0, 0), (.6, 0), (.6, .2), (0, .2))), ((1, 2, 4), ((.6, 0), (1, .1), (.6, .2)))], 'steel', V(0, 0, d))
    def side(s, v, q, tile, want):
        """開口面片，依 want 方向決定繞向"""
        n = sum((np.cross(v[i[1]] - v[i[0]], v[i[2]] - v[i[0]]) for i, _ in q), V(0, 0, 0)); fl = np.dot(n, want) < 0
        o = len(s.v); s.v += list(v)
        for idx, uv in q:
            for k in range(1, len(idx) - 1):
                A, U = [idx[0], idx[k], idx[k + 1]], [uv[0], uv[k], uv[k + 1]]
                if fl: A, U = A[::-1], U[::-1]
                t = len(s.t); s.t += [s.uv(tile, *u) for u in U]; s.f.append((o + A[0], o + A[1], o + A[2], t, t + 1, t + 2))
    def spike(s, c, d, L, r, n=4, tile='steel', base=.0): s.tube([c, c + d * L * .25, c + d * L], [r, r * .78, .0006], n, tile, cap=False, crease=90)
    def link(s, c, d, n, L, w, r, tile='steel'):
        """鏈環：中心 c、鏈向 d、寬向 n；跑道形"""
        p = []
        for a in (0, 45, 90, 135, 180, 225, 270, 315):
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a)); st = (1 if ca > .01 else -1 if ca < -.01 else 0)
            p.append(c + d * ((L / 2 - w / 2) * st + w / 2 * ca) + n * (w / 2 * sa))
        s.tube(p, r, 5, tile, closed=True, ref=np.cross(d, n), reps=4)
    def shift(s, dz, k=1):
        s.v = [V(p[0] * k, p[1] * k, p[2] * k + dz) for p in s.v]; return s
def beef(b, m, t, top, bot, k=1.28):
    # 桿與頭依原版雙頭武器的粗細放大：桿只放大截面，兩端的頭以自己的中心等比放大
    for q in (b, m): q.v = [V(p[0] * k, p[1] * k, p[2]) for p in q.v]
    t.v = [V(p[0] * k, p[1] * k, c + (p[2] - c) * k) for p in t.v for c in ((top if p[2] > .35 else bot),)]
def arc(cx, cz, r, a0, a1, n): return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cz + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]
# ---------------------------------------------------------------- 寫 MDL
F = lambda *a: ' '.join(f'{x:.6f}' for x in a)
def node(name, parent, m, pos=(0, 0, 0), ori=(0, 0, 0, 0), conv=True):
    o = [f'node trimesh {name}', f'  parent {parent}', '  ambient 1 1 1', '  diffuse 1 1 1', '  specular 0.2 0.2 0.2', '  shininess 20', '  shadow 1', '  render 1',
         f'  bitmap {TEX}', f'  verts {len(m.v)}']
    o += ['    ' + (F(p[1], p[2], p[0]) if conv else F(*p)) for p in m.v]
    tv = {}; ids = []
    for u in m.t: ids.append(tv.setdefault((round(u[0], 5), round(u[1], 5)), len(tv)))
    o += [f'  tverts {len(tv)}'] + ['    ' + F(u, w, 0) for u, w in tv]
    o += [f'  faces {len(m.f)}'] + [f'    {a} {b} {c}  1  {ids[x]} {ids[y]} {ids[z]}  1' for a, b, c, x, y, z in m.f]
    return o + [f'  position {F(*pos)}', f'  orientation {F(*ori)}', 'endnode']
def write(name, nodes, sup='NULL'):
    t = ['# OpenWinter O3: original procedurally generated model', f'newmodel {name}', f'setsupermodel {name} {sup}', 'classification ITEM', 'setanimationscale 1', f'beginmodelgeom {name}',
         f'node dummy {name}', '  parent NULL', 'endnode'] + [l for n in nodes for l in n] + [f'endmodelgeom {name}', f'donemodel {name}', '']
    open(os.path.join(OUT, name + '.mdl'), 'w', encoding='ascii', newline='\r\n').write('\n'.join(t))
PARTS = {}
def part(name, m): PARTS[name] = m; write(name, [node('g_' + name, name, m)]); print(name, 'tris', len(m.f), 'bbox', np.round(np.min(m.v, 0), 3), np.round(np.max(m.v, 0), 3))
# ================================================================ 勾錘 wzhhh：全長約 1.56
def hammer():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.10, .80, .0205, 16)
    m.lathe([(-.34, .0185), (-.10, .0200), (.35, .0215), (.80, .0200), (1.06, .0185)], 10, 'wood', reps=2)
    for z in (-.125, .80): m.lathe([(0, .021), (.004, .027), (.021, .027), (.025, .021)], 10, 'brass', (0, 0, z))
    for z in (-.19, .875): m.lathe([(0, .020), (.004, .0245), (.046, .0245), (.05, .020)], 10, 'band', (0, 0, z))
    # 上端：八角錘頭（+x 平面錘、-x 短鑿）
    Z = 1.01
    t.lathe([(-.075, .0215), (-.068, .031), (-.02, .034), (.045, .032), (.062, .024), (.072, .009)], 10, 'dark', (0, 0, Z))
    t.lathe([(.018, .036), (.034, .042), (.040, .042), (.044, .036), (.078, .040), (.084, .054), (.128, .058), (.137, .053), (.139, .0)], 8, 'steel', (0, 0, Z), (1, 0, 0), cap=False, ref=(0, 1, 0))
    t.lathe([(0, .0565), (.005, .0605), (.014, .0605), (.019, .0585)], 8, 'brass', (.094, 0, Z), (1, 0, 0), ref=(0, 1, 0))
    t.lathe([(-.050, .036), (-.030, .046), (.030, .046), (.050, .036)], 8, 'dark', (0, 0, Z), (1, 0, 0), ref=(0, 1, 0))
    t.lathe([(.040, .040), (.048, .044), (.058, .044), (.064, .038)], 8, 'brass', (0, 0, Z), (-1, 0, 0), ref=(0, 1, 0))
    # 短鑿：四方漸收成橫刃
    v = [(-.06, y, Z + z) for y, z in ((-.030, -.030), (.030, -.030), (.030, .030), (-.030, .030))] + [(-.10, y, Z + z) for y, z in ((-.026, -.026), (.026, -.026), (.026, .026), (-.026, .026))] + [(-.165, y, Z + z - .012) for y, z in ((-.034, -.004), (.034, -.004), (.034, .004), (-.034, .004))]
    q = []; vv = []
    for a, c in ((0, 4), (4, 8)):
        for i in range(4):
            j = (i + 1) % 4; o = len(vv); vv += [v[a + i], v[a + j], v[c + j], v[c + i]]; w = (0, .5) if a == 0 else (.5, 1); q.append(((o, o + 1, o + 2, o + 3), ((0, w[0]), (1, w[0]), (1, w[1]), (0, w[1]))))
    o = len(vv); vv += v[8:]; q.append(((o, o + 1, o + 2, o + 3), ((0, .9), (1, .9), (1, 1), (0, 1)))); t.prim(vv, q, 'bevel')
    # 下端：大彎勾
    t.lathe([(-.225, .020), (-.232, .028), (-.28, .031), (-.325, .030), (-.350, .022)], 10, 'dark'); t.lathe([(-.262, .0315), (-.267, .0355), (-.277, .0355), (-.282, .0315)], 10, 'brass')
    R = .118; a = arc(R, -.335, R, 180, 388, 14); pr = [(0, 0, -.31)] + [(x, 0, z) for x, z in a] + [(a[-1][0] - .030, 0, a[-1][1] + .045)]
    rr = [.024, .025, .025, .0245, .024, .0235, .023, .022, .021, .0195, .018, .016, .0135, .011, .0085, .005, .0006]
    t.tube(pr, rr[:len(pr)], 8, 'steel', cap=False, ref=(0, 1, 0), reps=3, ell=.72, crease=180)
    t.spike(V(-.028, 0, -.30), V(-1, 0, -.15) / np.linalg.norm([1, .15]), .06, .016, 5)
    beef(b, m, t, 1.01, -.29)
    for n, x in zip('bmt', (b, m, t)): part(f'wzhhh_{n}_011', x)
# ================================================================ 矮人矛斧 wzhur：全長約 2.0
def urgrosh():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.08, .28, .0235, 9); b.wrap(.46, .82, .0235, 9)
    m.lathe([(-.40, .0215), (-.08, .0225), (.35, .0245), (.82, .0225), (1.24, .021)], 10, 'darkwood', reps=3)
    for z in (-.105, .28, .435, .82): m.lathe([(0, .024), (.004, .030), (.021, .030), (.025, .024)], 10, 'brass', (0, 0, z))
    m.lathe([(.318, .0245), (.323, .0285), (.417, .0285), (.422, .0245)], 10, 'band')
    Z = 1.09
    t.lathe([(-.165, .023), (-.158, .035), (-.145, .038), (.125, .038), (.140, .034), (.175, .022), (.205, .0115), (.225, .0006)], 8, 'dark', (0, 0, Z), cap=False)
    for z in (-.150, .105): t.lathe([(0, .0385), (.005, .0435), (.019, .0435), (.024, .0385)], 8, 'brass', (0, 0, Z + z))
    # 鬍鬚形斧刃：下角拉長
    n = 10; edge, mid, root = [], [], []
    for i in range(n + 1):
        s_ = i / n; a = math.radians(-66 + 118 * s_); ex, ez = .075 + .185 * math.cos(a), Z + .012 + .215 * math.sin(a)
        ez -= .055 * (1 - s_) ** 3; ex += .012 * (1 - s_) ** 2; edge.append((ex, ez))
        c = (.085, Z - .005); mid.append((c[0] + (ex - c[0]) * .80, c[1] + (ez - c[1]) * .84))
        hz = -.078 + .156 * s_; rx = .030 + .022 * math.sin(math.pi * s_) * .0; root.append((rx, Z + hz))
    t.axe(root, mid, edge, .038, .020)
    for sg in (-1, 1): t.lathe([(0, .013), (.004, .013), (.008, .008), (.009, .0)], 8, 'brass', (.078, sg * .0155, Z - .004), (0, sg, 0), cap=False)
    # 背刺
    t.lathe([(.034, .030), (.048, .034), (.060, .030), (.100, .021), (.165, .0006)], 6, 'steel', (0, 0, Z), (-1, 0, -.22), cap=False, ref=(0, 1, 0))
    # 下端矛頭：四稜葉形
    t.lathe([(-.315, .0225), (-.322, .032), (-.34, .035), (-.395, .031), (-.425, .025), (-.440, .019)], 8, 'dark'); t.lathe([(-.345, .0355), (-.350, .040), (-.364, .040), (-.369, .0355)], 8, 'brass')
    prof = [(-.43, .016, .016), (-.470, .022, .017), (-.520, .064, .018), (-.560, .058, .016), (-.640, .032, .011), (-.715, .0008, .0008)]
    for sx in (-1, 1):
        for sy in (-1, 1):
            v, q = [], []
            for i, (z, w, h) in enumerate(prof): v += [V(0, sy * h, z), V(sx * w, 0, z)]
            for i in range(len(prof) - 1): q.append(((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2), ((i / 5, .1), (i / 5, 1), ((i + 1) / 5, 1), ((i + 1) / 5, .1))))
            t.side(v, q, 'bevel', V(sx, sy * 3, 0))
    beef(b, m, t, 1.09, -.38)
    for n_, x in zip('bmt', (b, m, t)): part(f'wzhur_{n_}_011', x)
# ================================================================ 刺鏈 wzhsc：骨架名與靜止姿勢對 wwhip_m_011，動作由父模型帶
BONES = [((-0.000278854, -0.0148903, -0.00529962), (-0.6297749, 0.6228409, 0.4641689, -0.11042)), ((0, .136012, 0), (.9972105, .07056297, .02433319, -1.70954)), ((0, .154165, 0), (.9964462, .0375803, .0753843, -1.15649)),
         ((0, .19207, 0), (.9799448, .188208, -.06546628, -1.49033)), ((0, .180944, 0), (.9860292, .138627, .09235241, -1.4355)), ((0, .186766, 0), (.9973181, .0425435, .05955371, -1.59523)),
         ((0, .193795, 0), (.9998516, -.004424469, -.01664829, -1.55245)), ((0, .186667, 0), (.9989816, .03057409, .03317989, -1.52155)), ((0, .180639, 0), (.9683924, .2250311, .1075971, -1.6674))]
def chain(BONES=BONES, name='wzhsc_m_011'):
    b, t = Mesh(), Mesh()
    b.lathe([(-.155, .015), (.06, .015)], 8, 'dark'); b.wrap(-.145, .048, .0165, 6)
    b.lathe([(-.205, .0), (-.203, .012), (-.196, .024), (-.180, .030), (-.165, .027), (-.152, .017), (-.148, .0175)], 10, 'dark', cap=False); b.lathe([(-.188, .0285), (-.184, .0325), (-.176, .0325), (-.172, .0285)], 10, 'brass')
    t.lathe([(.046, .0175), (.050, .027), (.060, .029), (.092, .026), (.104, .019), (.110, .019)], 10, 'dark'); t.lathe([(.064, .0275), (.068, .0325), (.080, .0325), (.084, .0275)], 10, 'band')
    t.link(V(0, 0, .121), V(0, 0, 1), V(0, 1, 0), .044, .036, .0065, 'dark')
    # 握把與鐵箍也掛在 whipbone0 下（父模型同鞭子），揮擊時跟著根骨轉，鏈根不會和握把脫開
    sfx = '' if name == 'wzhsc_m_011' else '_' + name
    for nm_, q in (('wzhsc_b_011' + sfx, b), ('wzhsc_t_011' + sfx, t)):
        q.shift(.0148903); p0, o0 = BONES[0]
        write(nm_, [[f'node dummy whipbone0', f'  parent {nm_}', f'  position {F(*p0)}', f'  orientation {F(*o0)}', 'endnode'], node('g_' + nm_, 'whipbone0', q)], 'NULL' if sfx else 'wwhip_m_011'); print(nm_, 'tris', len(q.f))
    # 每節骨頭一個 trimesh（兩環＋四刺），沿骨頭 +Y；骨節長 = 下一節的 y 位移
    nodes = []; tot = 0; par = name
    for i, (p, o) in enumerate(BONES):
        nm = 'whipbone0' if i == 0 else f'whipbone{i:02d}'; m = Mesh(); X, Y, Z_ = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)
        if i:
            L = BONES[i + 1][0][1] if i < 8 else .136; k = 2 if i < 8 else 1; pitch = L / 2
            for j in range(k):
                c = Y * pitch * (j + .5); nn = X if j % 2 else Z_
                m.link(c, Y, nn, pitch + .030, .046, .0075, 'steel')
                if j == 1 or i == 8:
                    for q in (nn, -nn): m.spike(c + q * .021, q, .052, .0115, 4, 'dark')
            if i % 2 and i < 8:   # 隔節在環上再加一對斜刺
                c = Y * pitch * .5
                for q in (Z_, -Z_): m.spike(c + q * .021, nrm(q + Y * .35), .046, .0105, 4, 'dark')
            if i == 8:
                c = Y * .125; m.lathe([(-.046, .0), (-.040, .018), (-.026, .036), (0, .044), (.026, .036), (.040, .018), (.046, .0)], 10, 'dark', c, Y, cap=False, crease=90)
                for a in range(8):
                    d = X * math.cos(a * math.pi / 4) + Z_ * math.sin(a * math.pi / 4); d = nrm(d + Y * (.55 if a % 2 else -.35)); m.spike(c + d * .034, d, .058, .014, 4)
                m.spike(c + Y * .036, Y, .068, .016, 4)
            nodes.append(node(nm, par, m, p, o, conv=False)); tot += len(m.f); PARTS['bone%d' % i] = m
        else: nodes.append([f'node dummy {nm}', f'  parent {par}', f'  position {F(*p)}', f'  orientation {F(*o)}', 'endnode'])
        par = nm
    nodes.append(['node dummy Fx_Node', '  parent whipbone08', '  position 0.0 0.125 0.0', '  orientation 0 0 0 0', 'endnode'])
    write(name, nodes, 'wwhip_m_011' if name == 'wzhsc_m_011' else 'NULL'); print(name, 'tris', tot)
# ================================================================ 捕網 wzhnt：手持收攏；握點在原點，束口朝上、網身垂在 -Y
def net():
    m = Mesh(); R, C = 7, 12; P = []
    for r in range(R + 1):
        row = []
        for k in range(C):
            a = 2 * math.pi * (k + .5 * (r % 2)) / C; f = r / R
            rad = (.020 + .075 * f ** .75) * (1 + .22 * math.sin(k * 2.1 + r * .9)); z = -.045 - .40 * f + .022 * math.sin(k * 1.7) * f
            row.append(V(rad * math.cos(a) + .018 * math.sin(r * 1.1) * f, rad * math.sin(a) * .8, z))
        P.append(row)
    for r in range(R):
        o = r % 2
        for k in range(C):
            for k2 in (k, (k + (1 if o else -1)) % C):
                A, B = P[r][k], P[r + 1][k2]; m.tube([A, B], .0052, 3, 'rope', cap=False, reps=1)
    m.tube(P[R], .0085, 5, 'rope', closed=True, reps=10)
    for k in range(C): m.lathe([(-.030, .0), (-.027, .009), (-.012, .015), (.004, .015), (.012, .009), (.014, .0)], 6, 'lead', P[R][k], cap=False)
    # 束口：握柄繩捲與提繩
    m.lathe([(-.062, .026), (-.05, .029), (.05, .023), (.062, .020)], 8, 'rope', reps=2); m.wrap(-.05, .05, .0255, 6, 'rope')
    for z in (-.064, .050): m.lathe([(0, .025), (.003, .031), (.013, .031), (.016, .025)], 8, 'leather', (0, 0, z))
    lp = [V(.030 * math.sin(a), .004 * math.sin(2 * a), .098 - .042 * math.cos(a)) for a in [2 * math.pi * i / 10 for i in range(10)]]
    m.tube(lp, .0085, 5, 'rope', closed=True, reps=6)
    for a in range(5):
        d = V(math.cos(a * 1.257), math.sin(a * 1.257), 0); m.tube([d * .012 + V(0, 0, .055), d * .022 + V(0, 0, .085), d * .036 + V(0, 0, .098)], [.006, .006, .003], 4, 'rope')
    part('wzhnt_011', m)
if __name__ == '__main__':
    texture(); hammer(); urgrosh(); chain(); net()
