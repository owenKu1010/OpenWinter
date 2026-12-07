# -*- coding: utf-8 -*-
# 第二階段「無現成」武器的自製模型（O3）。沿用 ../build_models.py 與 ../w17/build_w17.py 的幾何，共用貼圖 wzo3_tex（已在 hak）。
# 用法：python -X utf8 build_w2.py [名稱…]   → w2/out/
import sys, os, math, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(HERE)
sys.path.insert(0, ROOT); sys.path.insert(0, os.path.join(ROOT, 'w17'))
import build_models as B
from build_models import Mesh, V, nrm, arc, part
import build_w17 as W
B.OUT = os.path.join(HERE, 'out'); os.makedirs(B.OUT, exist_ok=True)

def parts3(pre, b, m, t):
    for n_, x in zip('bmt', (b, m, t)): part(f'{pre}_{n_}_011', x)

def curve(z0, z1, bow, n=10):
    """沿 z 的弧線路徑，x 方向最大偏移 bow"""
    return [V(bow * math.sin(math.pi * i / n), 0, z0 + (z1 - z0) * i / n) for i in range(n + 1)]

# ---------------------------------------------------------------- 戰角 wzqbh：彎角身，兩端包鐵尖，中段握把，全長約 1.1
def battlehorn():
    b, m, t = Mesh(), Mesh(), Mesh()
    pts = curve(-.55, .55, .10, 12); rr = [.012, .022, .030, .036, .040, .042, .042, .044, .048, .056, .068, .082, .090]
    m.tube(pts[3:10], rr[3:10], 10, 'wood', cap=False, reps=3, crease=180, ref=(0, 1, 0))
    b.tube(pts[:4], rr[:4], 10, 'wood', cap=False, reps=2, crease=180, ref=(0, 1, 0))
    t.tube(pts[9:], rr[9:], 12, 'wood', cap=True, reps=2, crease=180, ref=(0, 1, 0))
    b.spike(pts[0] + V(0, 0, -.01), V(-.1, 0, -1), .10, .020, 6, 'steel')
    for k in (3, 10):   # 鐵箍
        c = pts[k]; m.lathe([(-.012, rr[k]), (-.008, rr[k] + .008), (.008, rr[k] + .008), (.012, rr[k])], 10, 'brass', c)
    c = pts[6]; b.wrap(-.11, .11, .046, 6)
    for dx in (-1, 1): m.lathe([(0, .008), (.006, .014), (.014, .0)], 6, 'brass', pts[8] + V(dx * (.05), 0, 0), (dx, 0, 0), cap=False)
    t.lathe([(0, .082), (.012, .090), (.030, .086), (.034, .066), (.036, 0)], 12, 'brass', pts[12] + V(0, 0, .0), cap=False)   # 號口環
    t.spike(pts[12] + V(0, 0, .02), V(-.1, 0, 1), .14, .030, 6, 'steel')
    B.beef(b, m, t, .3, -.3, 1.0)
    parts3('wzqbh', b, m, t)

# ---------------------------------------------------------------- 飛石 wzqrs：單顆磨圓的石彈，單檔投擲物
def stone():
    m = Mesh()
    m.lathe([(-.034, .0), (-.030, .016), (-.018, .027), (0, .031), (.018, .027), (.030, .016), (.034, .0)], 10, 'dark', cap=False, ell=.85, crease=80)
    m.lathe([(-.030, .0), (-.026, .011), (-.01, .0)], 6, 'steel', (.0, .02, .0), (0, 1, 0), cap=False)
    part('wzqrs_011', m)

# ---------------------------------------------------------------- 侏儒卸劍刀 wzqsc：短寬刃，背緣一排卸劍齒，全長約 0.55
def swordcatcher():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.08, .06, .0175, 6); b.lathe([(-.115, .0), (-.113, .015), (-.100, .022), (-.085, .018)], 8, 'dark', cap=False)
    m.lathe([(-.085, .015), (.0, .0185), (.06, .0165)], 8, 'wood')
    m.lathe([(.06, .016), (.064, .026), (.078, .028), (.084, .018)], 8, 'brass')
    m.flat([(-.06, .08), (.06, .08), (.06, .094), (-.06, .094)], .022, 'dark')       # 護手
    for sx in (-1, 1): m.lathe([(0, .012), (.006, .016), (.020, .012), (.030, .0)], 6, 'dark', (sx * .06, 0, .087), (sx, 0, 0), cap=False)
    # 刃：寬 .075，長 .38，背緣（x<0）鋸齒、刃口（x>0）直、尖端斜削。分段平板疊成
    tz = .094; L = .36; w = .042
    t.flat([(-w, tz), (w, tz), (w, tz + L * .72), (.0, tz + L), (-w, tz + L * .85)], .014, 'blade')
    for i in range(6):   # 背緣卸劍齒
        z = tz + .02 + i * .052
        t.flat([(-w, z), (-w - .030, z + .030), (-w - .030, z + .036), (-w, z + .046)], .014, 'steel')
    t.lathe([(.088, .016), (.094, .022), (.104, .022), (.108, .016)], 8, 'brass', (0, 0, 0))
    B.beef(b, m, t, .12, -.12, 1.0)
    parts3('wzqsc', b, m, t)

# ---------------------------------------------------------------- 金鐘鏟 wzqms：長桿，一端月牙刃、一端鏟刃，全長約 1.7
def monkspade():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.10, .26, .0235, 9)
    m.lathe([(-.62, .0205), (-.10, .0222), (.40, .0240), (.72, .0225), (.84, .0205)], 10, 'wood', reps=3)
    for z in (-.125, .28, .50): m.lathe([(0, .024), (.004, .030), (.021, .030), (.025, .024)], 10, 'brass', (0, 0, z))
    # 上端月牙刃（以圓弧外緣為刃、內緣凹）
    Z = .86; t.lathe([(0, .0205), (.004, .031), (.03, .031), (.036, .022)], 10, 'dark', (0, 0, Z))
    outer = arc(0, Z + .10, .20, -165, -15, 14); inner = arc(0, Z + .10, .13, -165, -15, 14)
    # 月牙的開口朝上（x 為寬），把弧改為朝上凹：中心在桿頂上方
    for i in range(14):
        p0, p1, q1, q0 = outer[i], outer[i + 1], inner[i + 1], inner[i]
        pass
    cres = []
    for i in range(14):
        cres.append(((outer[i][0], outer[i][1] + .13 - .10 * 0), (outer[i + 1][0], outer[i + 1][1] + .13), (inner[i + 1][0], inner[i + 1][1] + .13), (inner[i][0], inner[i][1] + .13)))
    for q in cres:
        t.flat([q[0], q[1], q[2], q[3]], .016, 'blade')
    t.lathe([(0, .0), (.020, .020), (.090, .010)], 6, 'steel', (0, 0, Z + .12 - .02 + .02), cap=False)
    # 下端鏟刃：寬方形鏟面
    Zb = -.62
    b.lathe([(0, .0205), (-.01, .030), (-.05, .033), (-.08, .028)], 8, 'dark', (0, 0, Zb), cap=False)
    b.flat([(-.09, Zb - .08), (.09, Zb - .08), (.115, Zb - .27), (-.115, Zb - .27)], .016, 'blade')
    b.flat([(-.035, Zb - .02), (.035, Zb - .02), (.09, Zb - .08), (-.09, Zb - .08)], .018, 'steel')
    B.beef(b, m, t, 1.2, -.9, 1.1)
    parts3('wzqms', b, m, t)

# ---------------------------------------------------------------- 鐵鰭 wzqsf：握桿加向前掠的魚鰭形刃，全長約 0.42
def steelfins():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.lathe([(-.10, .0), (-.09, .016), (-.06, .020), (-.03, .017)], 8, 'dark', cap=False)
    b.wrap(-.08, .04, .0175, 5)
    m.lathe([(-.03, .0165), (.0, .0185), (.045, .0165)], 8, 'leather')
    m.lathe([(.045, .0165), (.049, .026), (.064, .028), (.070, .018)], 8, 'brass')
    # 兩片鰭刃：上下各一片，向前掠（x 方向外張）
    for sx in (-1, 1):
        t.flat([(sx * .01, .07), (sx * .075, .06), (sx * .060, .20), (sx * .018, .34), (sx * .006, .20)], .012, 'blade')
        t.flat([(sx * .006, .20), (sx * .018, .34), (sx * .010, .26)], .016, 'steel')
    t.lathe([(0, .0), (.020, .018), (.150, .008)], 6, 'steel', (0, 0, .07), cap=False)
    B.beef(b, m, t, .2, -.1, 1.0)
    parts3('wzqsf', b, m, t)

# ---------------------------------------------------------------- 金剛杵 wzqvj：短鐵杖，兩端各三齒向中合攏，全長約 0.42
def vajra():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.wrap(-.05, .05, .0175, 5, 'leather')
    m.lathe([(-.06, .018), (-.03, .020), (.03, .020), (.06, .018)], 10, 'brass')
    m.lathe([(-.045, .0), (-.04, .030), (.0, .036), (.04, .030), (.045, .0)], 12, 'dark', cap=False, crease=80)
    def end(mesh, sg):
        mesh.lathe([(0, .0), (.010, .028), (.050, .030), (.068, .022)], 10, 'brass', (0, 0, sg * .06), (0, 0, sg), cap=False)
        for k in range(3):   # 三條向外彎再向中心收攏的齒
            a = k * 2 * math.pi / 3; d = V(math.cos(a), math.sin(a), 0)
            pts = [V(0, 0, sg * .07) + d * .015, V(0, 0, sg * .10) + d * .045, V(0, 0, sg * .155) + d * .052, V(0, 0, sg * .195) + d * .030, V(0, 0, sg * .225) + d * .010]
            mesh.tube(pts, [.013, .012, .011, .008, .0006], 6, 'steel', cap=False, crease=180)
        mesh.spike(V(0, 0, sg * .07), V(0, 0, sg), .170, .013, 6, 'steel')
    end(t, 1); end(b, -1)
    B.beef(b, m, t, .1, -.1, 1.0)
    parts3('wzqvj', b, m, t)

# ---------------------------------------------------------------- 鐵笛 wzqfl：空心鐵管，音孔一列，全長約 0.60
def steelflute():
    b, m, t = Mesh(), Mesh(), Mesh()
    b.lathe([(-.28, .0), (-.276, .017), (-.26, .021), (-.20, .0205), (-.10, .0200)], 12, 'steel', cap=False)
    b.lathe([(-.285, .0), (-.28, .0)], 3, 'dark'); b.wrap(-.12, .0, .0205, 4, 'leather', 10)
    m.lathe([(-.10, .0200), (0, .0200), (.12, .0200)], 12, 'steel', reps=2)
    for i in range(6):   # 音孔
        z = -.04 + i * .052; m.lathe([(0, .0), (.002, .006), (.0, .0)], 6, 'dark', V(0, 0, 0)) if False else None
        m.lathe([(0, .008), (.0015, .0095), (.003, .0)], 8, 'dark', V(0, .0205, z), (0, 1, 0), cap=False)
    for z in (-.10, .12): m.lathe([(0, .0200), (.004, .026), (.018, .026), (.022, .0200)], 12, 'brass', (0, 0, z))
    t.lathe([(.12, .0200), (.20, .0205), (.26, .0207), (.282, .0)], 12, 'steel', cap=False)
    t.lathe([(.26, .0207), (.264, .026), (.275, .026), (.280, .018)], 12, 'brass')
    t.lathe([(.265, .0), (.272, .0)], 3, 'dark')
    B.beef(b, m, t, .2, -.2, 1.0)
    parts3('wzqfl', b, m, t)


# ================================================================ 第 3 批：回旋鏢一族（單檔投擲物，板在 xz 平面）
def arm(m, ang, L, w0, w1, tile='wood', th=.016):
    d = V(math.sin(ang), 0, math.cos(ang)); n = V(d[2], 0, -d[0])
    o = V(0, 0, 0); a = d * L
    m.flat([(o + n * w0 / 2)[[0, 2]], (a + n * w1 / 2)[[0, 2]], (a - n * w1 / 2)[[0, 2]], (o - n * w0 / 2)[[0, 2]]], th, tile)

def boomerang(pre, ang=52, L=.24, w=.050, tip=.034, mid=None):
    m = Mesh(); a = math.radians(ang)
    for s_ in (-1, 1):
        if mid is None: arm(m, s_ * a, L, w, tip)
        else:
            d = V(math.sin(s_ * a), 0, math.cos(s_ * a)); arm(m, s_ * a, L * .55, w, mid)
            n = V(d[2], 0, -d[0]); b = d * L * .55
            q = [(b + n * mid / 2)[[0, 2]], (d * L + n * tip / 2)[[0, 2]], (d * L - n * tip / 2)[[0, 2]], (b - n * mid / 2)[[0, 2]]]; m.flat(q, .016, 'wood')
    m.flat([(0, -.030), (.04, .0), (0, .03), (-.04, .0)], .020, 'wood')
    m.lathe([(0, .0), (.010, .0)], 3, 'brass')
    for s_ in (-1, 1):   # 外緣包銅尖
        d = V(math.sin(s_ * a), 0, math.cos(s_ * a)); m.spike(d * (L - .004), d, .025, .012, 4, 'brass')
    part(pre + '_011', m)

def boom1(): boomerang('wzqbm')
def boom_talenta(): boomerang('wzqtb', 58, .22, .080, .050, mid=.095)
def boom_xendrik():
    m = Mesh()
    for k in range(3):
        a = math.radians(k * 120); arm(m, a, .20, .046, .028)
        d = V(math.sin(a), 0, math.cos(a)); m.spike(d * .196, d, .05, .012, 4, 'steel')
    m.lathe([(-.012, .0), (-.008, .045), (.008, .045), (.012, .0)], 12, 'dark', (0, 0, 0), (0, 1, 0), cap=False)
    part('wzqxb_011', m)
def kylie():
    m = Mesh(); pts = [V(-.02 * math.sin(math.pi * i / 8) * 0 + .06 * math.sin(math.pi * i / 8), 0, -.30 + .62 * i / 8) for i in range(9)]
    rr = [.012, .017, .022, .026, .028, .027, .025, .022, .018]
    m.tube(pts, rr, 8, 'darkwood', reps=2, crease=180, ref=(0, 1, 0)); m.wrap(-.30, -.14, .0145, 4, 'leather')
    m.lathe([(0, .021), (.004, .027), (.018, .027), (.022, .021)], 8, 'brass', pts[6])
    part('wzqky_011', m)

# ================================================================ 第 4 批：長柄捕人桿一族
def prongs(t, Z, w, h, rr, hook=0.0, teeth=0):
    for sx in (-1, 1):
        pr = [V(sx * .030, 0, Z + .05), V(sx * w * .8, 0, Z + .10), V(sx * w, 0, Z + h * .5), V(sx * w, 0, Z + h * .85)]
        r_ = [.015, .0145, .013, .0115]
        if hook: pr += [V(sx * (w - hook * .6), 0, Z + h + hook * .3), V(sx * (w - hook * 1.2), 0, Z + h + hook * .1)]; r_ += [.0095, .0006]
        else: pr += [V(sx * w, 0, Z + h)]; r_ += [.0006]
        t.tube(pr, r_, 6, 'steel', cap=False, ref=(0, 1, 0), reps=2, ell=.8, crease=180)
    t.tube([V(-.030, 0, Z + .05), V(0, 0, Z + .09), V(.030, 0, Z + .05)], [.016, .0185, .016], 6, 'steel', cap=False, reps=1, crease=180)
    for i in range(teeth):
        z = Z + h * (.25 + .5 * i / max(teeth - 1, 1))
        for sx in (-1, 1): t.spike(V(sx * (w - .012), 0, z), V(-sx, 0, .3), .038, .008, 4, 'steel')

def sasumata():
    def head(t, Z): W.socket(t, Z); prongs(t, Z, .105, .42, 1, teeth=3)
    W.pole('wzqss', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)
def entangle():
    def head(t, Z): W.socket(t, Z); prongs(t, Z, .075, .34, 1, hook=.075)
    W.pole('wzqep', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)
def sodegarami():
    def head(t, Z):
        W.socket(t, Z); W.leaf(t, Z + .01, .020, .50, .012)
        for i in range(4):
            z = Z + .10 + i * .075
            for sx in (-1, 1): t.spike(V(sx * .012, 0, z), V(sx, 0, -.65), .085 - i * .006, .0075, 4, 'steel')
        t.spike(V(0, 0, Z + .14), V(0, 0, 1), .0, .0, 3, 'steel') if False else None
        for sy in (-1, 1): t.spike(V(0, sy * .008, Z + .20), V(0, sy, -.6), .06, .0065, 4, 'steel')
    W.pole('wzqsd', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)
def grasping():
    def head(t, Z):
        W.socket(t, Z)
        c = V(0, 0, Z + .20); R = .115
        ring = [c + V(R * math.cos(a), 0, R * math.sin(a)) for a in (i * 2 * math.pi / 14 for i in range(14))]
        t.tube(ring, [.0105] * 14, 6, 'steel', closed=True, ref=(0, 1, 0), reps=3, crease=180)
        t.tube([V(0, 0, Z + .05), V(0, 0, Z + .12), V(0, 0, Z + .20 - R + .01)], [.015, .013, .011], 6, 'steel', cap=False, crease=180)
        t.spike(c + V(R * .95, 0, 0) + V(-.01, 0, 0), V(-1, 0, .25), .07, .009, 4, 'steel')   # 圈內鉤
        t.lathe([(0, .016), (.003, .020), (.012, .020), (.015, .016)], 8, 'brass', c + V(0, 0, -R), (0, 1, 0))
    W.pole('wzqgp', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)
def mancatcher():
    def head(t, Z):
        W.socket(t, Z, .17)
        c = V(0, 0, Z + .24); R = .17
        half = [c + V(R * math.cos(math.radians(a)), 0, R * math.sin(math.radians(a))) for a in range(-20, 201, 20)]
        half = [V(p[0], 0, p[2]) for p in half]
        t.tube(half, [.014] * len(half), 6, 'steel', cap=True, ref=(0, 1, 0), reps=3, crease=180)
        t.tube([V(0, 0, Z + .04), V(0, 0, Z + .24 - R + .01)], [.016, .014], 6, 'steel', cap=False, crease=180)
        for a in range(0, 181, 30):
            p = c + V(R * math.cos(math.radians(a)), 0, R * math.sin(math.radians(a))); d = nrm(c - p)
            t.spike(p, d, .055, .009, 4, 'steel')
    W.pole('wzqmc', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)
def pincer():
    def head(t, Z):
        W.socket(t, Z)
        for sx in (-1, 1):
            pr = [V(sx * .030, 0, Z + .05), V(sx * .085, 0, Z + .13), V(sx * .092, 0, Z + .24), V(sx * .060, 0, Z + .34), V(sx * .018, 0, Z + .40)]
            t.tube(pr, [.0165, .016, .015, .013, .0006], 6, 'steel', cap=False, ref=(0, 1, 0), reps=2, ell=.8, crease=180)
            for z in (.26, .31, .36): t.spike(V(sx * (.048 - (z - .26) * .5), 0, Z + z + .01), V(-sx, 0, .4), .026, .0075, 4, 'steel')
        t.lathe([(-.02, .018), (-.018, .024), (.018, .024), (.020, .018)], 8, 'brass', V(0, 0, Z + .13), (0, 1, 0))
    W.pole('wzqpc', 1.18, -.42, [(-.08, .28), (.46, .82)], head, 1.12)

# ================================================================ 第 5 批：球索與特例
def bolas_barbed():
    m = Mesh()
    m.lathe([(-.050, .020), (-.040, .024), (.030, .022), (.045, .017)], 8, 'rope', reps=2); m.wrap(-.04, .03, .0235, 5, 'rope')
    for z in (-.052, .035): m.lathe([(0, .021), (.003, .027), (.012, .027), (.015, .021)], 8, 'leather', (0, 0, z))
    for k in range(2):
        a = k * math.pi + .4; d = V(math.cos(a), math.sin(a), 0)
        pts = [V(0, 0, -.05)] + [d * (.05 + .13 * f) * (1 + .1 * math.sin(f * 5 + k)) + V(0, 0, -.05 - .33 * f) for f in (.15, .4, .7, 1.0)]
        m.tube(pts, [.0075, .0068, .0062, .0060, .0058], 5, 'rope', cap=False, reps=3, crease=180)
        c = pts[-1] + V(d[0] * .015, d[1] * .015, -.045)
        m.lathe([(-.040, .0), (-.034, .018), (-.016, .032), (.0, .036), (.016, .032), (.034, .018), (.040, .0)], 10, 'dark', c, (0, 0, 1), cap=False, crease=80)
        for i in range(9):
            ph = i * 2 * math.pi / 9
            for z in (-.014, .016):
                dd = nrm(V(math.cos(ph), math.sin(ph), z * 6)); m.spike(c + dd * .034, dd, .035, .0085, 4, 'steel')
        m.spike(c + V(0, 0, -.034), V(0, 0, -1), .035, .0085, 4, 'steel')
    part('wzqbb_011', m)
def glot():
    m = Mesh()
    m.lathe([(-.034, .0), (-.030, .016), (-.016, .029), (0, .034), (.016, .029), (.030, .016), (.034, .0)], 12, 'leather', cap=False, crease=90)
    m.lathe([(-.003, .0338), (0, .0352), (.003, .0338)], 12, 'brass')
    part('wzqgt_011', m)
def lasso():
    m = Mesh()
    m.lathe([(-.040, .017), (-.030, .021), (.030, .020), (.040, .016)], 8, 'rope', reps=2); m.wrap(-.03, .03, .0215, 4, 'rope')
    c = V(0, 0, -.19); R = .13
    ring = [c + V(R * math.cos(a), 0, R * math.sin(a)) * (1 + .05 * math.sin(3 * a)) for a in (i * 2 * math.pi / 16 for i in range(16))]
    m.tube(ring, [.0085] * 16, 5, 'rope', closed=True, ref=(0, 1, 0), reps=4, crease=180)
    m.tube([V(0, 0, -.04), V(.02, 0, -.12), V(0, 0, -.19 + R)], [.0085, .0085, .0085], 5, 'rope', cap=False, reps=2, crease=180) if False else None
    for k, z in enumerate((-.06, -.10)):   # 手中的圈繩
        cc = V(0, 0, z); rg = [cc + V(.04 * math.cos(a), .04 * math.sin(a), 0) for a in (i * 2 * math.pi / 10 for i in range(10))]
        m.tube(rg, [.0075] * 10, 5, 'rope', closed=True, reps=3, crease=180)
    m.lathe([(0, .0), (.012, .014), (.024, .012)], 6, 'brass', c + V(R * .95, 0, 0), (1, 0, 0), cap=False)
    part('wzqls_011', m)
def atlatl():
    b, m, t = Mesh(), Mesh(), Mesh()
    for sy in (-1, 1):   # 指環
        b.tube([V(0, sy * .028, -.20) + V(.012 * math.cos(a), 0, .020 * math.sin(a)) for a in (i * 2 * math.pi / 10 for i in range(10))], [.0055] * 10, 5, 'leather', closed=True, reps=2, crease=180) if False else None
    b.lathe([(-.28, .0), (-.272, .014), (-.24, .018), (-.20, .017)], 8, 'wood', cap=False, reps=1)
    m.flat([(-.030, -.20), (.030, -.20), (.038, .30), (-.038, .30)], .026, 'wood') if False else None
    m.lathe([(-.20, .017), (-.12, .019), (.0, .0215), (.32, .015), (.42, .012)], 8, 'wood', reps=2)
    m.wrap(-.10, .12, .0225, 5)
    for z in (-.115, .13): m.lathe([(0, .0222), (.003, .028), (.014, .028), (.017, .0222)], 8, 'brass', (0, 0, z))
    for sy in (-1, 1):   # 兩個手指環
        c = V(sy * .0, 0, -.16)
    for sx in (-1, 1):
        ring = [V(sx * .026, 0, -.075) + V(.014 * math.cos(a), .014 * math.sin(a), 0) * 1 for a in (i * 2 * math.pi / 10 for i in range(10))]
        m.tube([V(p[0], p[1], p[2]) for p in [V(sx * .026 + .012 * math.cos(a), .012 * math.sin(a), -.075) for a in (i * 2 * math.pi / 10 for i in range(10))]], [.0045] * 10, 5, 'leather', closed=True, reps=2, crease=180)
    t.lathe([(.38, .0125), (.40, .017), (.44, .012), (.46, .0)], 8, 'wood', cap=False)
    t.spike(V(0, .0, .40), V(0, 0, 1), .0, .0, 3) if False else None
    t.tube([V(0, 0, .40), V(0, .0, .44), V(0, .0, .49)], [.0105, .0085, .0006], 6, 'brass', cap=False, crease=90)   # 鉤刺
    B.beef(b, m, t, .35, -.25, 1.0)
    parts3('wzqal', b, m, t)
def sandtube():
    m = Mesh()
    m.lathe([(-.22, .0), (-.215, .015), (-.20, .019), (-.12, .0185), (.12, .0185), (.20, .019), (.215, .015), (.22, .0)], 10, 'steel', cap=False, reps=2)
    m.wrap(-.06, .06, .020, 4, 'leather')
    for z in (-.18, .18): m.lathe([(0, .0188), (.003, .025), (.014, .025), (.017, .0188)], 10, 'brass', (0, 0, z))
    m.lathe([(.20, .019), (.22, .0215), (.255, .0215), (.262, .015)], 10, 'brass')
    m.lathe([(-.215, .015), (-.235, .017), (-.250, .0)], 8, 'dark')
    part('wzqst_011', m)


# ================================================================ 第 6 批：槍械（引擎座標：槍口朝 -Z、托底 +Z、頂 +Y，同原版弩）
bx = W.box
def barrel(mesh, y, z0, L, r, tile='dark', n=10, muzzle=True):
    """自 z0 起向 -Z 長 L 的圓筒，口端加一圈環"""
    mesh.lathe([(0, r), (L, r)], n, tile, (0, y, z0), (0, 0, -1), reps=2)
    if muzzle: mesh.lathe([(L - .014, r), (L - .010, r * 1.30), (L, r * 1.30), (L + .004, r * .9)], n, 'brass' if tile != 'brass' else 'dark', (0, y, z0), (0, 0, -1))
def ring_at(mesh, y, z, r, tile='brass', w=.012, n=10):
    mesh.lathe([(0, r), (.002, r * 1.22), (w - .002, r * 1.22), (w, r)], n, tile, (0, y, z), (0, 0, -1))
def trig(mesh, y, z, k=1.0):
    mesh.tube([V(0, y, z), V(0, y - .035 * k, z + .004), V(0, y - .052 * k, z + .035 * k), V(0, y - .030 * k, z + .066 * k), V(0, y, z + .066 * k)], .0055, 5, 'dark', cap=False, ref=(1, 0, 0), crease=180)
    mesh.tube([V(0, y - .005, z + .020), V(0, y - .030 * k, z + .032 * k)], .0055, 4, 'steel', cap=False, crease=180)
def gtype(n):
    return {'flint': ('wzqg3', 'pistol'), }

def gun(pre, kind):
    b, m, t = Mesh(), Mesh(), Mesh()
    if kind == 'flintpistol':                       # 3 手槍：燧發手槍
        bx(b, -.020, .020, -.070, .030, .075, .105, 'darkwood'); bx(m, -.018, .018, -.060, .028, .02, .08, 'wood'); bx(b, -.021, .021, -.074, -.060, .060, .115, 'brass')
        bx(m, -.020, .020, -.020, .028, -.08, .02, 'wood'); barrel(t, .020, -.05, .22, .0165); ring_at(t, .020, -.12, .0165); ring_at(t, .020, -.20, .0165)
        bx(m, -.010, .010, .028, .052, .0, .045, 'dark'); bx(m, -.016, .016, .028, .040, -.06, -.01, 'steel'); trig(m, -.020, .0)
    elif kind == 'autopistol':                      # 7 自動手槍
        bx(b, -.020, .020, -.115, .010, .035, .105, 'leather'); bx(m, -.018, .018, -.118, -.108, .040, .100, 'dark')
        bx(m, -.020, .020, .008, .052, -.19, .105, 'dark'); bx(m, -.014, .014, .052, .062, -.17, .08, 'steel'); bx(t, -.013, .013, .015, .040, -.26, -.19, 'steel'); barrel(t, .028, -.19, .07, .011)
        bx(m, -.021, .021, .018, .040, -.10, -.08, 'brass'); trig(m, .008, 0.0, .85)
    elif kind == 'revolver':                        # 8 左輪
        bx(b, -.018, .018, -.100, .020, .045, .095, 'wood'); bx(b, -.020, .020, -.108, -.098, .040, .100, 'brass'); bx(m, -.018, .018, -.010, .045, -.06, .08, 'dark')
        m.lathe([(0, .036), (.001, .038), (.060, .038), (.061, .036)], 10, 'steel', (0, .030, .010), (0, 0, -1), reps=1)
        for k in range(6):
            a = k * math.pi / 3; m.lathe([(.0, .0), (.002, .009), (.0605, .009)], 6, 'dark', V(0.025 * math.cos(a), .030 + .025 * math.sin(a), -.0) + V(0, 0, 0), (0, 0, -1), cap=False)
        bx(m, -.010, .010, .062, .075, -.07, .04, 'dark'); trig(m, .002, .0)
        barrel(t, .036, -.05, .20, .0145); bx(t, -.006, .006, .048, .060, -.24, -.20, 'steel')
    elif kind == 'laserpistol':                     # 16 雷射手槍
        bx(b, -.020, .020, -.115, .010, .040, .110, 'dark'); bx(b, -.021, .021, -.120, -.108, .040, .108, 'brass')
        bx(m, -.026, .026, .006, .062, -.16, .105, 'dark'); bx(m, -.030, .030, .020, .050, -.10, -.02, 'brass'); trig(m, .006, .0)
        bx(m, -.014, .014, .062, .082, -.14, .02, 'lead')
        barrel(t, .036, -.16, .12, .014, 'steel'); ring_at(t, .036, -.20, .020, 'brass', .016, 12); ring_at(t, .036, -.25, .020, 'brass', .016, 12); ring_at(t, .036, -.29, .016, 'lead', .010, 12)
    elif kind == 'musket':                          # 4 毛瑟槍（火繩／燧發長槍）
        bx(b, -.022, .022, -.075, .045, .22, .34, 'wood'); bx(b, -.024, .024, -.080, -.060, .31, .345, 'brass'); bx(m, -.020, .020, -.050, .030, -.05, .22, 'wood'); bx(m, -.018, .018, -.035, .030, -.40, -.05, 'wood')
        barrel(t, .035, -.05, .58, .0175, 'dark'); [ring_at(t, .035, -.05 - z, .0175, 'brass') for z in (.12, .26, .40, .54)]
        bx(m, -.012, .012, .030, .058, .0, .06, 'dark'); bx(m, -.020, .020, .020, .032, -.02, .06, 'steel'); trig(m, -.030, .06)
        m.tube([V(0, -.050, -.45), V(0, -.050, -.04)], .0058, 4, 'steel', cap=False, crease=180)   # 通條
    elif kind == 'hunting':                         # 9 獵用來復槍
        bx(b, -.022, .022, -.080, .045, .20, .32, 'wood'); bx(b, -.024, .024, -.088, .052, .31, .332, 'leather'); bx(m, -.020, .020, -.050, .030, -.10, .20, 'wood'); bx(m, -.016, .016, -.030, .030, -.30, -.10, 'wood')
        bx(m, -.014, .014, .028, .050, -.10, .10, 'dark'); barrel(t, .038, -.10, .50, .0145, 'steel')
        m.lathe([(0, .016), (.20, .016)], 10, 'dark', (0, .085, .0), (0, 0, -1), reps=2); ring_at(m, .085, .0, .021, 'brass', .016); ring_at(m, .085, -.20, .021, 'brass', .016)
        bx(m, -.006, .006, .050, .085, -.02, -.01, 'dark'); bx(m, -.006, .006, .050, .085, -.17, -.16, 'dark'); trig(m, -.025, .06)
    elif kind == 'autorifle':                       # 10 自動來復槍
        bx(b, -.022, .022, -.070, .035, .20, .34, 'dark'); bx(b, -.024, .024, -.076, .040, .33, .352, 'leather'); bx(m, -.025, .025, -.030, .050, -.18, .22, 'dark')
        bx(m, -.010, .010, .050, .068, -.14, .20, 'steel'); bx(m, -.022, .022, -.140, -.030, -.10, -.04, 'dark')           # 彈匣
        bx(m, -.020, .020, -.110, -.030, .045, .090, 'leather'); trig(m, -.030, -.01)
        barrel(t, .010, -.18, .30, .0135, 'steel'); bx(t, -.019, .019, -.012, .030, -.36, -.20, 'dark'); bx(t, -.004, .004, .030, .062, -.37, -.35, 'steel')
        t.lathe([(0, .012), (.002, .020), (.040, .020), (.042, .012)], 8, 'dark', (0, .010, -.45), (0, 0, -1))
    elif kind == 'shotgun':                         # 11 霰彈槍（雙管）
        bx(b, -.022, .022, -.070, .040, .20, .33, 'wood'); bx(b, -.024, .024, -.076, .046, .32, .345, 'leather'); bx(m, -.021, .021, -.045, .030, -.05, .20, 'wood')
        bx(m, -.022, .022, .0, .036, -.12, -.02, 'dark'); bx(m, -.020, .020, -.030, .010, -.34, -.12, 'wood'); trig(m, -.035, .02)
        for sx in (-1, 1): barrel(t, .030, -.05, .50, .0165, 'dark'); t.lathe([(0, .0165), (.50, .0165)], 10, 'dark', V(sx * .0175, .030, -.05), (0, 0, -1), reps=2); ring_at(t, .030, -.40, .0165)
        bx(t, -.004, .004, .046, .056, -.55, -.52, 'steel')
    elif kind == 'grenade':                         # 12 榴彈發射器
        bx(b, -.022, .022, -.065, .030, .16, .26, 'wood'); bx(m, -.025, .025, -.050, .020, -.04, .16, 'dark'); bx(m, -.020, .020, -.030, .005, -.06, .0, 'brass')
        m.lathe([(0, .052), (.001, .060), (.090, .060), (.091, .052)], 12, 'steel', (0, .040, .020), (0, 0, -1))
        for k in range(6):
            a = k * math.pi / 3; m.lathe([(0, .008), (.091, .008)], 6, 'dark', V(.036 * math.cos(a), .040 + .036 * math.sin(a), .021), (0, 0, -1))
        barrel(t, .040, -.07, .34, .044, 'dark', 12); ring_at(t, .040, -.14, .044, 'brass', .016, 12); ring_at(t, .040, -.34, .044, 'brass', .016, 12)
        bx(t, -.012, .012, .090, .110, -.30, -.26, 'steel'); trig(m, -.020, -.01); bx(m, -.016, .016, -.110, -.050, -.04, .02, 'wood')
    elif kind == 'antimatter':                      # 17 反物質來復槍
        bx(b, -.026, .026, -.065, .045, .20, .34, 'dark'); bx(b, -.028, .028, -.070, .050, .33, .355, 'brass'); bx(m, -.030, .030, -.030, .050, -.12, .20, 'dark')
        bx(m, -.020, .020, -.095, -.030, -.04, .04, 'lead'); trig(m, -.030, .0)
        m.lathe([(0, .026), (.0, .040), (.12, .040), (.121, .026)], 12, 'lead', (0, .068, .06), (0, 0, -1)); ring_at(m, .068, .06, .042, 'brass', .016, 12); ring_at(m, .068, -.06, .042, 'brass', .016, 12)
        barrel(t, .020, -.12, .34, .020, 'steel', 12); [ring_at(t, .020, -.12 - z, .030, 'brass', .012, 12) for z in (.06, .14, .22)]; t.lathe([(0, .030), (.012, .026), (.028, .0)], 12, 'lead', (0, .020, -.46), (0, 0, -1), cap=False)
    elif kind == 'flamer':                          # 18 火焰槍
        bx(b, -.022, .022, -.070, .030, .15, .25, 'leather'); bx(m, -.026, .026, -.050, .040, -.10, .15, 'dark'); trig(m, -.030, .01)
        for sx in (-1, 1): m.lathe([(0, .0), (.014, .060), (.28, .066), (.30, .0)], 12, 'brass', V(sx * .060, .018, .12), (0, 0, -1), cap=False, crease=80)
        bx(m, -.020, .020, -.100, -.050, -.04, .03, 'dark')
        barrel(t, .020, -.10, .36, .0165, 'steel'); t.lathe([(0, .030), (.002, .038), (.040, .036), (.060, .028), (.070, .0)], 12, 'dark', (0, .020, -.46), (0, 0, -1), cap=False)
        ring_at(t, .020, -.30, .026, 'brass', .014, 12); t.lathe([(0, .0), (.012, .0075), (.026, .0)], 6, 'steel', (0, .064, -.40), (0, 0, -1))
    elif kind == 'laserrifle':                      # 19 雷射來復槍
        bx(b, -.020, .020, -.070, .040, .20, .33, 'dark'); bx(b, -.021, .021, -.074, .044, .32, .34, 'brass'); bx(m, -.028, .028, -.030, .050, -.14, .20, 'dark'); bx(m, -.030, .030, .000, .028, -.10, -.02, 'brass')
        bx(m, -.016, .016, .050, .070, -.12, .12, 'lead'); trig(m, -.030, .0); bx(m, -.018, .018, -.100, -.030, .02, .07, 'leather')
        barrel(t, .020, -.14, .36, .013, 'steel', 12); [ring_at(t, .020, -.20 - z, .021, 'brass', .016, 12) for z in (0, .09, .18)]; ring_at(t, .020, -.50, .017, 'lead', .010, 12)
    B.beef(b, m, t, .0, .0, 1.0) if False else None
    for n_, x in zip('bmt', (b, m, t)): W.part_e(f'{pre}_{n_}_011', x)

GUNS = {'wzqg3': 'flintpistol', 'wzqg4': 'musket', 'wzqg7': 'autopistol', 'wzqg8': 'revolver', 'wzqg9': 'hunting', 'wzqga': 'autorifle', 'wzqgb': 'shotgun', 'wzqgc': 'grenade', 'wzqgg': 'laserpistol', 'wzqgh': 'antimatter', 'wzqgi': 'flamer', 'wzqgj': 'laserrifle'}
def guns():
    for pre, k in GUNS.items(): gun(pre, k)

ALL = {'guns': guns, 'boom1': boom1, 'boom_talenta': boom_talenta, 'boom_xendrik': boom_xendrik, 'kylie': kylie, 'sasumata': sasumata, 'entangle': entangle, 'sodegarami': sodegarami, 'grasping': grasping, 'mancatcher': mancatcher, 'pincer': pincer, 'bolas_barbed': bolas_barbed, 'glot': glot, 'lasso': lasso, 'atlatl': atlatl, 'sandtube': sandtube, 'battlehorn': battlehorn, 'stone': stone, 'swordcatcher': swordcatcher, 'monkspade': monkspade, 'steelfins': steelfins, 'vajra': vajra, 'steelflute': steelflute}
if __name__ == '__main__':
    for n in (sys.argv[1:] or ALL): ALL[n]()
