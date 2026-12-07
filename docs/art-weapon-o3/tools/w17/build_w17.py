# -*- coding: utf-8 -*-
# W 線 17 把 PHB 新武器的自製模型（O3 第三批）。沿用 ../build_models.py 的幾何與寫檔，共用貼圖 wzo3_tex（已在 hak）。
# 用法：python -X utf8 build_w17.py [名稱…]   → 輸出到 w17/out/
import sys, os, math, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
import build_models as B
from build_models import Mesh, V, nrm, arc, part
B.OUT = os.path.join(HERE, 'out'); os.makedirs(B.OUT, exist_ok=True)
sd = lambda m, *a: m

def pole(pre, top, butt, grip_wraps, head, headZ, tone='darkwood', thick=1.0):
    """長柄：握把在原點。top＝桿頂 z，butt＝桿尾 z（負）；head(t, Z) 在 t 上畫武器頭"""
    b, m, t = Mesh(), Mesh(), Mesh()
    for z0, z1 in grip_wraps: b.wrap(z0, z1, .0235, 9)
    m.lathe([(butt, .0205), (-.08, .0222), (.35, .0243), (top * .7, .0225), (top, .0205)], 10, tone, reps=3)
    for z in [g[0] - .025 for g in grip_wraps] + [g[1] for g in grip_wraps]: m.lathe([(0, .024), (.004, .030), (.021, .030), (.025, .024)], 10, 'brass', (0, 0, z))
    # 尾端鐵尖
    t.lathe([(butt - .01, .0215), (butt - .012, .027), (butt - .04, .029), (butt - .10, .021), (butt - .15, .0006)], 8, 'dark', cap=False)
    head(t, headZ)
    B.beef(b, m, t, headZ, butt - .08, 1.22)
    for n_, x in zip('bmt', (b, m, t)): part(f'{pre}_{n_}_011', x)

def socket(t, Z, L=.17):
    t.lathe([(-L, .0225), (-L + .007, .034), (-L + .02, .037), (-.02, .037), (0, .031), (.03, .022)], 8, 'dark', (0, 0, Z))
    for z in (-L + .012, -.012): t.lathe([(0, .038), (.005, .043), (.019, .043), (.024, .038)], 8, 'brass', (0, 0, Z + z))

def leaf(t, z0, wd, ln, hh=.017):
    """四稜葉形矛頭，z0 為底、向 +z 長 ln、最寬 wd"""
    prof = [(z0, .016, hh), (z0 + ln * .06, .022, hh), (z0 + ln * .30, wd, hh + .002), (z0 + ln * .48, wd * .88, hh), (z0 + ln * .80, wd * .42, hh * .65), (z0 + ln, .0008, .0008)]
    for sx in (-1, 1):
        for sy in (-1, 1):
            v, q = [], []
            for i, (z, w, h) in enumerate(prof): v += [V(0, sy * h, z), V(sx * w, 0, z)]
            for i in range(len(prof) - 1): q.append(((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2), ((i / 5, .1), (i / 5, 1), ((i + 1) / 5, 1), ((i + 1) / 5, .1))))
            t.side(v, q, 'bevel', V(sx, sy * 3, 0))

def blade(t, Z, root_top, edge_pts, th0=.030, th1=.016):
    """單刃大刀：背在 x≈.030 的柄上，edge_pts 為刃口 (x,z) 弧線（由下到上）；root 取同數量沿桿的點"""
    n = len(edge_pts) - 1; zs = [p[1] for p in edge_pts]
    root = [(.030, zs[0] + (root_top - zs[0]) * i / n) for i in range(n + 1)]
    mid = [(root[i][0] + (edge_pts[i][0] - root[i][0]) * .78, root[i][1] + (edge_pts[i][1] - root[i][1]) * .78) for i in range(n + 1)]
    t.axe(root, mid, edge_pts, th0, th1)

# ---------------------------------------------------------------- 大砍刀 wzpgl：長柄上接一把大彎刀（薙刀形），全長約 2.0
def glaive():
    def head(t, Z):
        socket(t, Z)
        n = 12; E = []
        for i in range(n + 1):
            s = i / n; z = Z + .02 + .50 * s; x = .030 + .150 * math.sin(math.pi * s ** .85) * (1 - .25 * s) - .02 * s ** 3
            E.append((x, z))
        E[-1] = (.012, Z + .56)
        blade(t, Z, Z + .50, E)
        t.spike(V(0, 0, Z + .52), V(0, 0, 1), .06, .010, 4)
    pole('wzpgl', 1.12, -.40, [(-.08, .28), (.46, .76)], head, 1.08)

# ---------------------------------------------------------------- 長勾刀 wzpgs：寬刃＋前彎鉤＋背後長鉤，全長約 2.1
def guisarme():
    def head(t, Z):
        socket(t, Z)
        n = 10; E = []
        for i in range(n + 1):
            s = i / n; a = math.radians(-70 + 150 * s)
            E.append((.040 + .120 * math.cos(a) * (1 + .12 * s), Z + .035 + .210 * math.sin(a) * 1.0 + .20 * s ** 1.4 * .5 + .13))
        E = [(x, z) for x, z in E]; E[0] = (.036, Z + .02)
        blade(t, Z, Z + .30, [(x, z) for x, z in E[:-1]] + [(.030, E[-1][1] + .04)])
        # 背後的長鉤：向後再向上彎
        a = arc(-.075, Z + .045, .075, -90, 130, 9); pr = [(-.01, 0, Z + .09)] + [(x - .03, 0, z) for x, z in a]
        rr = [.016, .015, .015, .014, .013, .012, .010, .008, .006, .004, .0006]
        t.tube(pr, rr[:len(pr)], 6, 'steel', cap=False, ref=(0, 1, 0), reps=2, ell=.7, crease=180)
        t.spike(V(0, 0, Z + .50), V(0, 0, 1), .15, .014, 5)
    pole('wzpgs', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)

# ---------------------------------------------------------------- 刺叉 wzprn：中尖加兩根向外彎的側叉，全長約 2.1
def ranseur():
    def head(t, Z):
        socket(t, Z)
        leaf(t, Z + .02, .040, .40, .014)
        for sx in (-1, 1):   # 側叉：自套筒兩側向外彎再向上收尖
            pr = [(sx * .030, 0, Z + .06), (sx * .075, 0, Z + .085), (sx * .105, 0, Z + .15), (sx * .108, 0, Z + .24), (sx * .090, 0, Z + .32), (sx * .066, 0, Z + .39)]
            rr = [.015, .0145, .0135, .012, .0095, .0006]
            t.tube(pr, rr, 6, 'steel', cap=False, ref=(0, 1, 0), reps=2, ell=.8, crease=180)
            t.lathe([(0, .016), (.004, .020), (.014, .020), (.018, .016)], 6, 'brass', (sx * .052, 0, Z + .074), (sx, 0, .3), cap=False)
    pole('wzprn', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)

# ---------------------------------------------------------------- 長矛 wzpls：全長約 2.5 的長桿、小葉形矛頭
def longspear():
    def head(t, Z):
        socket(t, Z, .15)
        leaf(t, Z, .036, .30, .013)
        t.lathe([(.0, .028), (.006, .033), (.026, .033), (.032, .028)], 8, 'band', (0, 0, Z - .022))
    pole('wzpls', 1.40, -.50, [(-.08, .26), (.52, .80)], head, 1.36, 'wood')


# ---------------------------------------------------------------- 巨木棒 wzpgc：粗大瘤節木棒，全長約 1.2
def greatclub():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.12, .22, .0225, 10)
    m.lathe([(-.20, .026), (-.12, .027), (.30, .030), (.52, .045), (.70, .060)], 10, 'wood', reps=2)
    for z in (-.145, .24): m.lathe([(0, .026), (.004, .032), (.02, .032), (.024, .026)], 10, 'brass', (0, 0, z))
    m.lathe([(-.20, .026), (-.215, .034), (-.245, .032), (-.26, .020), (-.265, .0)], 10, 'dark')
    t.lathe([(.0, .060), (.20, .075), (.40, .082), (.52, .078), (.58, .058), (.60, .0)], 12, 'darkwood', (0, 0, .70), reps=2)
    import random; r = random.Random(235)
    for i in range(14):   # 瘤節
        a = r.uniform(0, 2 * math.pi); z = .72 + r.uniform(.02, .50); R = .078 * (1 if z < 1.2 else .8)
        d = V(math.cos(a), math.sin(a), 0); t.lathe([(0, .022), (.012, .020), (.024, .012), (.032, .0006)], 6, 'darkwood', V(0, 0, z) + d * R * .86, d, cap=False)
    for z in (.82, 1.14): t.lathe([(0, .085), (.004, .093), (.026, .093), (.030, .085)], 12, 'dark', (0, 0, z))
    for i in range(8):   # 鐵釘
        a = i * math.pi / 4; d = V(math.cos(a), math.sin(a), 0); t.spike(V(0, 0, 1.03) + d * .09, d, .035, .011, 4, 'steel')
    B.beef(b, m, t, 1.0, -.1, 1.0)
    for n_, x in zip('bmt', (b, m, t)): part(f'wzpgc_{n_}_011', x)

# ---------------------------------------------------------------- 破魔錐 wzpsg：短握柄接三稜錐，全長約 0.55
def siangham():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.06, .08, .0165, 5); b.lathe([(-.09, .0), (-.088, .012), (-.075, .019), (-.065, .016)], 8, 'dark', cap=False)
    m.lathe([(-.075, .014), (.0, .0175), (.09, .0165)], 8, 'dark', reps=1)
    m.lathe([(.090, .0165), (.094, .026), (.108, .028), (.116, .018)], 8, 'brass')
    t.lathe([(.088, .014), (.092, .028), (.100, .030), (.112, .022)], 8, 'dark')
    for k in range(3):   # 三稜
        a = k * 2 * math.pi / 3; d = V(math.cos(a), math.sin(a), 0)
        v = [V(0, 0, .11)] + [V(0, 0, .11) + d * .022 for _ in (0,)]
    prof = [(.11, .024), (.16, .022), (.22, .016), (.29, .0007)]
    for k in range(3):
        a0, a1 = k * 2 * math.pi / 3, (k + 1) * 2 * math.pi / 3
        vs, qs = [], []
        for i, (z, w) in enumerate(prof):
            vs += [V(w * math.cos(a0), w * math.sin(a0), z), V(w * math.cos(a1), w * math.sin(a1), z), V(.0006 * math.cos((a0 + a1) / 2), .0006 * math.sin((a0 + a1) / 2), z)]
        for i in range(len(prof) - 1):
            for j, (p, q) in enumerate(((0, 1), (1, 2), (2, 0))):
                pass
        # 每一面一片（兩稜夾一面，中線凸起形成稜）
        for i in range(len(prof) - 1):
            qs.append(((3 * i, 3 * i + 1, 3 * i + 4, 3 * i + 3), ((0, i / 3), (1, i / 3), (1, (i + 1) / 3), (0, (i + 1) / 3))))
        t.side(vs, qs, 'bevel', V(math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0))
    t.lathe([(.11, .0), (.115, .018), (.12, .0)], 6, 'brass', (0, 0, 0))
    B.beef(b, m, t, .1, -.08, 1.0)
    for n_, x in zip('bmt', (b, m, t)): part(f'wzpsg_{n_}_011', x)

# ---------------------------------------------------------------- 雙頭連枷 wzpdf：長桿兩端各一條短鏈吊尖刺鐵球，全長約 1.6
def dire_flail():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.10, .30, .0225, 12)
    m.lathe([(-.40, .0205), (-.10, .0225), (.30, .0245), (.62, .0225), (.80, .0205)], 10, 'wood', reps=3)
    for z in (-.125, .30, .50): m.lathe([(0, .024), (.004, .030), (.021, .030), (.025, .024)], 10, 'brass', (0, 0, z))
    def head(mesh, z, sgn):
        mesh.lathe([(0, .0205), (.004, .028), (.03, .030), (.036, .0235)], 8, 'dark', (0, 0, z), (0, 0, sgn))
        mesh.lathe([(.036, .018), (.048, .020), (.056, .016)], 8, 'brass', (0, 0, z), (0, 0, sgn))
        # 鏈：四節，順著桿向外再彎下（用弧線）
        base = V(0, 0, z) + V(0, 0, sgn) * .075; pts = [base + V(.02 * k * .6, 0, sgn * .045 * k) for k in range(1, 5)]
        for i, p in enumerate(pts):
            mesh.link(p, V(0, 0, sgn), V(1, 0, 0) if i % 2 else V(0, 1, 0), .058, .040, .0085, 'dark')
        c = pts[-1] + V(.012, 0, sgn * .09)
        mesh.lathe([(-.055, .0), (-.045, .035), (-.02, .055), (.02, .055), (.045, .035), (.055, .0)], 10, 'dark', c, (0, 0, 1), cap=False, crease=80)
        for a in range(10):
            ph = a * 2 * math.pi / 10
            for lat in (0, 1):
                d = nrm(V(math.cos(ph), math.sin(ph), .0) * (1 if lat == 0 else .6) + V(0, 0, .8 * (1 if lat else 0))); mesh.spike(c + d * .052, d, .040, .0115, 4, 'steel')
        mesh.spike(c + V(0, 0, .05), V(0, 0, 1), .045, .013, 4, 'steel'); mesh.spike(c - V(0, 0, .05), V(0, 0, -1), .045, .013, 4, 'steel')
    head(t, .80, 1); head(b, -.40, -1)
    for n_, x in zip('bmt', (b, m, t)): part(f'wzpdf_{n_}_011', x)

# ---------------------------------------------------------------- 標槍 wzpjv：單檔投擲物（同飛鏢），握點在中段，全長約 1.25
def javelin():
    m = Mesh()
    m.lathe([(-.62, .0065), (-.50, .0095), (.0, .0115), (.42, .0095), (.50, .0085)], 8, 'wood', reps=2)
    m.wrap(-.10, .10, .0125, 4, 'leather')
    for z in (-.14, .12): m.lathe([(0, .0125), (.002, .0155), (.010, .0155), (.012, .0125)], 8, 'brass', (0, 0, z))
    m.lathe([(-.64, .0), (-.63, .010), (-.60, .013), (-.54, .009)], 8, 'dark', cap=False)   # 尾端鐵箍
    m.lathe([(.48, .0095), (.490, .014), (.505, .014), (.515, .010)], 8, 'dark')
    leaf(m, .51, .022, .17, .009); m.lathe([(.50, .0), (.512, .0)], 3, 'steel')
    part('wzpjv_011', m)

# ---------------------------------------------------------------- 鐵手套 wzpgn、帶刺鐵手套 wzpsn：握在手裡的鐵拳套（腕口＋手背板＋指節），全長約 0.28
def gauntlet(spiked):
    b, m, t = Mesh(), Mesh(), Mesh(); pre = 'wzpsn' if spiked else 'wzpgn'
    # 長度沿 z、寬沿 x。b：腕口喇叭＋護腕帶；m：手背板；t：四指節＋（帶刺款）指節刺
    b.lathe([(-.115, .046), (-.100, .050), (-.060, .042), (-.030, .032)], 10, 'dark', ell=1.25, cap=False, crease=80)
    b.lathe([(-.118, .046), (-.112, .053), (-.098, .053), (-.093, .048)], 10, 'brass', ell=1.25)
    b.lathe([(-.030, .031), (.0, .030)], 10, 'leather', ell=1.25)
    for z in (-.02, .0): b.lathe([(0, .0315), (.003, .035), (.011, .035), (.014, .0315)], 10, 'band', (0, 0, z), ell=1.25)
    m.flat([(-.040, -.020), (.040, -.020), (.046, .060), (-.046, .060)], .022, 'dark')
    m.flat([(-.034, .0), (.034, .0), (.040, .056), (-.040, .056)], .030, 'steel')
    for sx in (-1, 1): m.lathe([(0, .008), (.004, .010), (.050, .010), (.056, .008)], 6, 'steel', (sx * .047, 0, .0))
    for k in range(4):
        xc = (-1.5 + k) * .022
        t.lathe([(.056, .0105), (.060, .0125), (.100, .0125), (.108, .0105), (.113, .0)], 8, 'steel', (xc, 0, 0), ref=(1, 0, 0))
        t.lathe([(.060, .0115), (.063, .0150), (.071, .0150), (.074, .0115)], 8, 'brass', (xc, 0, 0), ref=(1, 0, 0))
        if spiked: t.spike(V(xc, 0, .108), V(0, 0, 1), .052, .0095, 4, 'dark')
    for n_, x in zip('bmt', (b, m, t)): part(f'{pre}_{n_}_011', x)

# ---------------------------------------------------------------- 捕獸索 wzpbo：單檔投擲物，手握繩結、三條繩垂下各墜一顆鉛球（同捕網的拿法）
def bolas():
    m = Mesh()
    m.lathe([(-.050, .020), (-.040, .024), (.030, .022), (.045, .017)], 8, 'rope', reps=2); m.wrap(-.04, .03, .0235, 5, 'rope')
    for z in (-.052, .035): m.lathe([(0, .021), (.003, .027), (.012, .027), (.015, .021)], 8, 'leather', (0, 0, z))
    for k in range(3):
        a = k * 2 * math.pi / 3 + .4; d = V(math.cos(a), math.sin(a), 0)
        pts = [V(0, 0, -.05)] + [d * (.05 + .13 * f) * (1 + .1 * math.sin(f * 5 + k)) + V(0, 0, -.05 - .33 * f) for f in (.15, .4, .7, 1.0)]
        m.tube(pts, [.0075, .0068, .0062, .0060, .0058], 5, 'rope', cap=False, reps=3, crease=180)
        c = pts[-1] + V(d[0] * .015, d[1] * .015, -.045)
        m.lathe([(-.045, .0), (-.038, .020), (-.018, .036), (.0, .040), (.018, .036), (.038, .020), (.045, .0)], 10, 'lead', c, (0, 0, 1), cap=False, crease=80)
        m.lathe([(.03, .016), (.040, .008), (.044, .0)], 6, 'dark', c + V(0, 0, .0), (0, 0, 1), cap=False)
    part('wzpbo_011', m)

# ================================================================ 以下三類直接用引擎座標（X 寬、Y 長、Z 厚）：弓、連發弩；座標方向照原版 wbwln／wbwxh 量過
def part_e(name, m):
    B.PARTS[name] = m; B.write(name, [B.node('g_' + name, name, m, conv=False)]); print(name, 'tris', len(m.f), 'bbox', np.round(np.min(m.v, 0), 3), np.round(np.max(m.v, 0), 3))

def box(m, x0, x1, y0, y1, z0, z1, tile):
    c = [V(x, y, z) for z in (z0, z1) for y in (y0, y1) for x in (x0, x1)]; ctr = sum(c) / 8
    faces = []
    for idx in ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)):
        p = [c[k] for k in idx]; n = np.cross(p[1] - p[0], p[2] - p[0])
        if np.dot(n, sum(p) / 4 - ctr) < 0: idx = idx[::-1]
        faces.append((idx, ((0, 0), (1, 0), (1, 1), (0, 1))))
    m.prim(c, faces, tile)

def bow(pre, half, belly, comp_tip):
    """half：半弓長；belly：弓臂最大向 +Z 彎量；comp_tip：尖端反曲量。弓在 YZ 平面、握把在原點、弦在 +Z 側"""
    b, m, t = Mesh(), Mesh(), Mesh()
    def limb(sg):
        ys = [0.05, .16, .30, .46, .62, .76, .90, 1.0]; ys = [y * half for y in ys]
        zs = [-.035, -.020, .02, .08, .14, .185, .19, .155]; zs = [z * belly / .24 for z in zs]; zs[-1] -= comp_tip; zs[-2] -= comp_tip * .25
        pts = [(0, sg * y, z) for y, z in zip(ys, zs)]
        rr = [.024, .023, .021, .0195, .018, .016, .014, .011]
        return pts, rr
    for sg in (1, -1):
        pts, rr = limb(sg)
        m.tube(pts, rr, 6, 'wood', cap=False, ref=(1, 0, 0), reps=3, ell=1.0, crease=180)
        # 內側貼一條筋條（黃銅色皮帶）與骨角片
        for f in (.25, .55, .8):
            i = int(f * (len(pts) - 1)); p = V(*pts[i]); m.lathe([(0, .0225), (.003, .0275), (.012, .0275), (.015, .0225)], 6, 'band', p, (0, sg, 0))
        e = V(*pts[-1]); d = nrm(V(0, sg * .5, -1 if comp_tip else .3))
        t.lathe([(-.020, .010), (-.012, .019), (.0, .021), (.014, .016), (.030, .0)], 6, 'brass', e, (0, sg, 0), cap=False, crease=80)
    b.lathe([(-.12, .018), (-.11, .026), (.11, .026), (.12, .018)], 8, 'dark', (0, 0, -.028), (0, 1, 0), ref=(1, 0, 0), cap=False)
    b.wrap(0, 0.2, .0285, 7, 'leather') if False else None
    for k in range(7): b.lathe([(0, .0268), (.006, .031), (.0176, .031), (.0236, .0268)], 8, 'leather', (0, -.085 + .0245 * k, -.028), (0, 1, 0), ref=(1, 0, 0))
    for sg in (-1, 1): b.lathe([(0, .026), (.004, .033), (.012, .033), (.016, .026)], 8, 'brass', (0, sg * .105, -.028), (0, sg, 0))
    # 弦：兩端尖端的內側到內側
    pts, rr = limb(1); tip = V(*pts[-1]) + V(0, 0, .018)
    m.tube([V(0, -tip[1], tip[2]), V(0, 0, tip[2] * .72 + 0), V(0, tip[1], tip[2])] if False else [V(0, -tip[1], tip[2]), V(0, 0, tip[2]), V(0, tip[1], tip[2])], [.0035, .0035, .0035], 4, 'rope', cap=False, reps=6, crease=180)
    m.lathe([(-.03, .0045), (-.025, .006), (.025, .006), (.03, .0045)], 6, 'rope', (0, 0, tip[2]), (0, 1, 0))
    for n_, x in zip('bmt', (b, m, t)): part_e(f'{pre}_{n_}_011', x)

def comp_longbow(): bow('wzpcl', .82, .30, .07)
def comp_shortbow(): bow('wzpcs', .58, .22, .05)

def rep_xbow(pre, k, heavy):
    """連發弩：照原版弩的軸向（長 Z、寬 X、頂面 +Y），筒身上方加彈匣、右側加拉桿。k 為整體比例"""
    b, m, t = Mesh(), Mesh(), Mesh(); S_ = lambda *a: [x * k for x in a]
    # 木托與軌（Z 由槍口 -0.55 到 托底 +0.28）
    box(m, -.030 * k, .030 * k, -.055 * k, .060 * k, -.52 * k, -.05 * k, 'darkwood')
    m.lathe([(-.05 * k, .034 * k), (-.035 * k, .042 * k), (.0, .042 * k), (.05 * k, .036 * k)], 8, 'wood', (0, 0, 0), (0, 0, 1), ell=1.0, cap=False) if False else None
    box(m, -.028 * k, .028 * k, -.060 * k, .030 * k, -.07 * k, .28 * k, 'wood')   # 握把與托
    box(m, -.020 * k, .020 * k, .060 * k, .075 * k, -.50 * k, -.04 * k, 'dark')    # 上方導軌
    box(m, -.034 * k, .034 * k, -.030 * k, -.020 * k, -.20 * k, .04 * k, 'brass')  # 扳機護圈底板
    # 彈匣（五發箱）：槍口側偏後，覆在軌上
    box(m, -.040 * k, .040 * k, .075 * k, .215 * k, -.40 * k, -.12 * k, 'dark')
    box(m, -.043 * k, .043 * k, .210 * k, .222 * k, -.41 * k, -.11 * k, 'brass')
    for z in (-.38, -.25, -.14): box(m, -.043 * k, .043 * k, .09 * k, .20 * k, z * k, (z + .015) * k, 'brass')
    # 拉桿：右側、帶球頭，連到筒身（連發機構）
    m.tube([V(.030 * k, .010 * k, -.02 * k), V(.095 * k, .040 * k, .06 * k), V(.125 * k, .015 * k, .17 * k)], [.012 * k, .011 * k, .010 * k], 6, 'dark', cap=False, ref=(0, 1, 0), crease=180)
    m.lathe([(-.025, .0), (-.015, .022), (0, .028), (.015, .022), (.025, .0)], 8, 'brass', V(.128 * k, .012 * k, .185 * k), (0, 0, 1), cap=False, crease=90)
    # 扳機與護圈
    m.tube([V(0, -.03 * k, -.05 * k), V(0, -.08 * k, -.045 * k), V(0, -.095 * k, 0), V(0, -.07 * k, .035 * k), V(0, -.03 * k, .04 * k)], .006 * k, 5, 'dark', cap=False, ref=(1, 0, 0), crease=180)
    # b：托底板與握把皮
    box(b, -.034 * k, .034 * k, -.070 * k, .062 * k, .28 * k, .295 * k, 'brass'); box(b, -.032 * k, .032 * k, -.062 * k, .056 * k, .20 * k, .28 * k, 'leather')
    # t：弩臂（弩弓）：橫向 X、尖端朝槍口（-Z）微彎，弓弦掛在兩端
    w = (.24 if heavy else .20) * k; zc = -.34 * k
    for sg in (-1, 1):
        pts = [V(sg * .02 * k, .052 * k, zc), V(sg * w * .45, .056 * k, zc - .012 * k), V(sg * w * .8, .056 * k, zc - .045 * k), V(sg * w, .056 * k, zc - .095 * k)]
        t.tube(pts, [.030 * k, .026 * k, .021 * k, .015 * k], 6, 'darkwood', cap=False, ref=(0, 1, 0), reps=2, ell=.85, crease=180)
        t.lathe([(-.012, .008), (-.006, .016), (.008, .016), (.024, .0)], 6, 'brass', pts[-1], (sg, 0, -.6), cap=False)
        t.lathe([(0, .025 * k), (.004 * k, .033 * k), (.014 * k, .033 * k), (.018 * k, .025 * k)], 6, 'band', V(sg * w * .55, .056 * k, zc - .02 * k), (sg, 0, -.2))
    t.tube([V(-w, .056 * k, zc - .095 * k), V(0, .062 * k, zc + .02 * k), V(w, .056 * k, zc - .095 * k)], .004 * k, 4, 'rope', cap=False, reps=4, crease=180)
    box(t, -.040 * k, .040 * k, -.045 * k, .075 * k, zc - .02 * k, zc + .04 * k, 'dark')   # 弩臂座
    for n_, x in zip('bmt', (b, m, t)): part_e(f'{pre}_{n_}_011', x)

def rep_heavy(): rep_xbow('wzprh', 1.0, True)
def rep_light(): rep_xbow('wzprl', .85, False)

# ---------------------------------------------------------------- 矛 wzpsp：1.5 的單手／雙手矛（比長矛短）
def spear():
    def head(t, Z):
        socket(t, Z, .12); leaf(t, Z, .042, .26, .014)
    pole('wzpsp', 1.0, -.34, [(-.07, .24), (.40, .64)], head, .96, 'wood')

if __name__ == '__main__':
    todo = sys.argv[1:] or ['glaive', 'guisarme', 'ranseur', 'longspear']
    for k in todo:
        if k == 'gauntlet': gauntlet(False); gauntlet(True)
        else: globals()[k]()
