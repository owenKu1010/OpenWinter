"""Draws a top-down layout sheet (HTML + SVG) of every academy area from academy.json."""
import json, html, sys
src = sys.argv[1] if len(sys.argv) > 1 else 'academy.json'
out = sys.argv[2] if len(sys.argv) > 2 else 'academy-layout.html'
d = json.load(open(src, encoding='utf-8'))
COL = {'G':'#9ccc65','T':'#2e7d32','W':'#4fc3f7','S':'#e6d49a','F':'#bdbdbd','P':'#424242','R':'#8d6e63','D':'#a1887f'}
def col(ch): return COL.get(ch, '#cfd8dc')
SC = 6  # px per metre
parts = []
for a in d['areas']:
    m = a['map']; rows = len(m); cols = len(m[0])
    tw, th = cols - 1, rows - 1
    W, H = tw * 10 * SC, th * 10 * SC
    s = [f'<svg width="{W+20}" height="{H+20}" viewBox="-10 -10 {W+20} {H+20}" xmlns="http://www.w3.org/2000/svg" font-family="sans-serif">']
    for r in range(th):
        for c in range(tw):
            cs = [m[r][c], m[r][c+1], m[r+1][c], m[r+1][c+1]]
            ch = max(set(cs), key=cs.count)
            s.append(f'<rect x="{c*10*SC}" y="{r*10*SC}" width="{10*SC}" height="{10*SC}" fill="{col(ch)}" stroke="#0002"/>')
    X = lambda x: x * SC
    Y = lambda y: H - y * SC
    for t in a.get('triggers', []) or []:
        w, h = t['size']
        s.append(f'<rect x="{X(t["at"][0]-w/2)}" y="{Y(t["at"][1]+h/2)}" width="{w*SC}" height="{h*SC}" fill="#ffeb3b55" stroke="#f9a825" stroke-dasharray="4 3"/>')
        s.append(f'<text x="{X(t["at"][0]-w/2)+2}" y="{Y(t["at"][1]+h/2)+10}" font-size="9" fill="#795500">{html.escape(t["tag"])}</text>')
    for w in a.get('waypoints', []) or []:
        s.append(f'<path d="M{X(w["at"][0])} {Y(w["at"][1])-5} l5 9 h-10z" fill="#1565c0"/><text x="{X(w["at"][0])+7}" y="{Y(w["at"][1])+3}" font-size="9" fill="#0d47a1">{html.escape(w["tag"])}</text>')
    for p in [q for q in (a.get('placeables') or []) if 'at' in q]:
        s.append(f'<rect x="{X(p["at"][0])-4}" y="{Y(p["at"][1])-4}" width="8" height="8" fill="#ef6c00" stroke="#fff"/><text x="{X(p["at"][0])+7}" y="{Y(p["at"][1])+3}" font-size="10" fill="#bf360c">{html.escape(p.get("name") or p["tag"])}</text>')
    for p in [q for q in (a.get('creatures') or []) if 'at' in q]:
        s.append(f'<circle cx="{X(p["at"][0])}" cy="{Y(p["at"][1])}" r="5" fill="#c62828" stroke="#fff"/><text x="{X(p["at"][0])+7}" y="{Y(p["at"][1])+3}" font-size="10" fill="#b71c1c">{html.escape(p.get("name") or p["tag"])}</text>')
    s.append('</svg>')
    info = f'{a["resref"]} · {html.escape(str(a.get("name","")))} · tileset {a["tileset"]} · {tw*10}×{th*10} m · flags {a.get("flags",0)}'
    parts.append(f'<h2>{info}</h2><div class="a">{"".join(s)}</div>')
legend = '<p>图例：橙方块 = 物件／教官，红圆 = 生物，蓝三角 = 路点，黄虚线 = 触发区。北在上，1 格 = 10 m。</p>'
open(out, 'w', encoding='utf-8').write(f'<!doctype html><meta charset="utf-8"><title>Academy layout</title><style>body{{font-family:sans-serif;margin:16px;background:#fafafa}}.a{{overflow:auto;background:#fff;border:1px solid #ccc;display:inline-block;max-width:100%}}h2{{font-size:15px}}</style><h1>学院各区域俯视布局</h1>{legend}{"".join(parts)}')
print('wrote', out)
