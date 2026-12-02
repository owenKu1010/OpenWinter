import bpy,math,os,json,sys
from mathutils import Vector,Matrix
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
C={'steel':(.42,.44,.47,.9,.35),'dark':(.13,.13,.15,.85,.5),'wood':(.24,.13,.06,0,.7),'leather':(.13,.07,.04,0,.8),'brass':(.55,.38,.13,.9,.4),'rope':(.36,.27,.15,0,.9),'lead':(.2,.21,.23,.7,.6)}
M={}
for k,(r,g,b,me,ro) in C.items():
    m=bpy.data.materials.new(k); m.use_nodes=True; n=next(x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED')
    n.inputs['Base Color'].default_value=(r,g,b,1); n.inputs['Metallic'].default_value=me*.6; n.inputs['Roughness'].default_value=ro; M[k]=m
G=[];cur=None
def mk(v,f,m):
    me=bpy.data.meshes.new('m'); me.from_pydata([tuple(x) for x in v],[],f); me.update(); me.materials.append(M[m])
    import bmesh; bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new('o',me); bpy.context.scene.collection.objects.link(o); cur.append(o); return o
def tube(path,rad,n,m,closed=False,cap=True):
    path=[Vector(p) for p in path]; k=len(path); v=[];f=[]; prev=None
    rad=rad if isinstance(rad,list) else [rad]*k
    for i,p in enumerate(path):
        a=path[i-1] if i or closed else p; b=path[(i+1)%k] if i<k-1 or closed else p
        t=(b-a).normalized(); up=prev if prev else (Vector((0,0,1)) if abs(t.z)<.9 else Vector((1,0,0)))
        x=(up-t*up.dot(t)).normalized(); y=t.cross(x); prev=x
        v+=[p+(x*math.cos(2*math.pi*j/n)+y*math.sin(2*math.pi*j/n))*rad[i] for j in range(n)]
    for i in range(k if closed else k-1):
        i2=(i+1)%k
        for j in range(n): f.append((i*n+j,i*n+(j+1)%n,i2*n+(j+1)%n,i2*n+j))
    if cap and not closed: f+= [tuple(range(n)),tuple(range((k-1)*n,k*n))]
    return mk(v,f,m)
def lathe(prof,n,m,at=(0,0,0)): # (z,r)
    return tube([(at[0],at[1],at[2]+z) for z,r in prof],[max(r,.0005) for z,r in prof],n,m)
def plate(poly,th,m,edge=.0): # XZ polygon, edge = list of verts pinched
    e=edge or set(); v=[];k=len(poly)
    for s in(-1,1): v+=[(x,s*th/2*(.12 if i in e else 1),z) for i,(x,z) in enumerate(poly)]
    f=[tuple(range(k)),tuple(range(2*k-1,k-1,-1))]+[(i,(i+1)%k,k+(i+1)%k,k+i) for i in range(k)]
    return mk(v,f,m)
def begin(n):
    global cur; cur=[]; G.append((n,cur))
def wrap(z0,z1,r,k,m='leather'):
    for i in range(k):
        z=z0+(z1-z0)*i/k; lathe([(0,r),(.004,r*1.12),((z1-z0)/k*.8,r*1.12),((z1-z0)/k,r)],8,m,(0,0,z))
def arc(cx,cz,r,a0,a1,n): return [(cx+r*math.cos(math.radians(a0+(a1-a0)*i/n)),cz+r*math.sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n+1)]
# 1 hooked hammer, small gnome double weapon
begin('勾錘（地侏雙頭）\n上錘下勾')
lathe([(-.48,.014),(0,.016),(.48,.016)],8,'wood'); wrap(-.12,.12,.0165,6)
for z in(.39,-.40): lathe([(0,.0165),(.006,.021),(.02,.021),(.026,.0165)],8,'brass',(0,0,z))
tube([(-.085,0,.50),(-.078,0,.50),(-.03,0,.50),(-.022,0,.50),(.022,0,.50),(.03,0,.50),(.088,0,.50),(.096,0,.50)],[.034,.042,.042,.032,.032,.046,.046,.038],8,'steel')
lathe([(.46,.024),(.50,.026),(.545,.022),(.56,.008)],8,'dark')
tube([(-.045,0,.50),(-.053,0,.50)],[.0435,.0435],8,'brass');tube([(.05,0,.50),(.06,0,.50)],[.0475,.0475],8,'brass')
hk=arc(.085,-.49,.085,180,395,10); rr=[.017]*4+[.016,.015,.013,.011,.008,.005,.001]
tube([(0,0,-.43)]+[(x,0,z) for x,z in hk],[.018]+rr,6,'steel'); lathe([(-.50,.02),(-.47,.024),(-.43,.022)],8,'dark')
# 2 urgrosh
begin('矛斧（矮人雙頭）\n上斧下矛')
lathe([(-.62,.017),(0,.019),(.58,.019)],8,'wood'); wrap(-.2,.2,.0195,8)
def blade(s):
    o=[(.02*s,.36),(.10*s,.34)]+[(s*x,z) for x,z in[(.19,.24),(.225,.31),(.24,.40),(.24,.46),(.225,.55),(.19,.62)]]+[(.10*s,.52),(.02*s,.50)]
    return plate(o,.026,'steel',set(range(2,8)))
blade(1)
plate([(-.02,.39),(-.11,.415),(-.11,.445),(-.02,.47)],.03,'steel')
tube([(.075,-.0145,.375),(.075,-.0145,.485)],.006,4,'brass');tube([(.075,.0145,.375),(.075,.0145,.485)],.006,4,'brass')
lathe([(.33,.024),(.35,.032),(.52,.032),(.55,.026),(.60,.012)],8,'dark')
for z in(.335,.515): lathe([(0,.033),(.008,.037),(.02,.037),(.028,.033)],8,'brass',(0,0,z))
lathe([(-.64,.022),(-.60,.026),(-.50,.023),(-.48,.02)],8,'dark'); lathe([(-.655,.014),(-.645,.03),(-.63,.03),(-.62,.02)],8,'brass')
mk([(0,0,-.90),(.05,0,-.72),(-.05,0,-.72),(0,.017,-.74),(0,-.017,-.74),(.016,0,-.64),(-.016,0,-.64),(0,.016,-.64),(0,-.016,-.64)],[(0,1,3),(0,3,2),(0,2,4),(0,4,1),(1,5,7,3),(3,7,6,2),(2,6,8,4),(4,8,5,1)],'steel')
# 3 spiked chain
begin('刺鏈\n動畫要另做（未驗）')
lathe([(-.18,.02),(-.17,.026),(-.14,.026),(-.13,.016),(.0,.017),(.12,.016),(.13,.024),(.145,.024)],8,'dark'); wrap(-.125,.115,.0165,6)
def link(c,d,L,w,r,tw,m='steel'):
    d=d.normalized(); sd=Vector((0,1,0)); sd=(sd-d*sd.dot(d)).normalized(); n=d.cross(sd); u=sd if tw else n
    p=[]
    for a in range(0,360,45): p.append(c+d*(L/2-w/2)*(1 if math.cos(math.radians(a))>.01 else -1 if math.cos(math.radians(a))<-.01 else 0)+d*w/2*math.cos(math.radians(a))+u*w/2*math.sin(math.radians(a)))
    tube(p,r,4,m,closed=True)
def pt(t): return Vector((.30*math.sin(t*5.2)*(.25+t*.75),0,.15+t*1.15))
N=30; T=[0]
tab=[(i/600,pt(i/600)) for i in range(601)]; cl=[0]
for i in range(1,601): cl.append(cl[-1]+(tab[i][1]-tab[i-1][1]).length)
def at(s):
    i=min(range(601),key=lambda q:abs(cl[q]-s)); j=min(i+1,600); h=max(j-1,0); return tab[i][1],tab[j][1]-tab[h][1]
Ln=cl[-1]; step=Ln/N
for i in range(N):
    c,d=at((i+.5)*step); link(c,d,step*1.5,.036,.0065,i%2)
    if i%3==2:
        d=d.normalized(); n=Vector((-d.z,0,d.x))
        for q in(n,-n,Vector((0,1,0)),Vector((0,-1,0))): tube([c+q*.008,c+q*.05],[.011,.0008],4,'dark')
c,d=at(Ln); d=d.normalized(); lathe([(-.034,.012),(-.02,.03),(0,.036),(.02,.03),(.034,.012)],8,'dark',c+d*.04)
for q in [Vector((math.cos(a),0,math.sin(a))) for a in [k*math.pi/4 for k in range(8)]]+[Vector((0,1,0)),Vector((0,-1,0))]: tube([c+d*.04+q*.028,c+d*.04+q*.075],[.011,.0008],4,'steel')
# 4 net spread
def netmesh(cone):
    R,Cn=6,12; P=[]
    for r in range(R+1):
        row=[]
        for k in range(Cn):
            a=2*math.pi*(k+.5*(r%2))/Cn
            if cone: rad=(.015+.05*(r/R)**.6*(1+.2*math.sin(k*2.1+r))); z=.42-.62*r/R; row.append(Vector((rad*math.cos(a)+.02*math.sin(r*1.3),rad*math.sin(a),z)))
            else: rad=.05+.42*r/R; row.append(Vector((rad*math.cos(a),.12*(1-(r/R)**2)+.015*math.sin(k*1.7),rad*math.sin(a)+.1)))
        P.append(row)
    for r in range(R):
        for k in range(Cn):
            o=r%2
            tube([P[r][k],P[r+1][k]],.0045,3,'rope',cap=False); tube([P[r][k],P[r+1][(k+(1 if o else -1))%Cn]],.0045,3,'rope',cap=False)
    tube([p for p in P[R]],.007,4,'rope',closed=True)
    for k in range(0,Cn,1):
        p=P[R][k]; lathe([(-.016,.004),(-.008,.013),(.008,.013),(.016,.004)],6,'lead',p)
    return P
begin('捕網（手持：收攏）'); netmesh(True); tube([(0,0,.42),(.03,0,.5),(0,0,.56),(-.03,0,.5),(0,0,.42)],.008,5,'rope')
for z in(.40,.43): lathe([(0,.03),(.012,.034),(.024,.03)],8,'leather',(0,0,z))
begin('捕網（落地／丟出：攤開）'); netmesh(False)
info=[]
for i,(n,os_) in enumerate(G):
    bpy.context.view_layer.update(); P=[v.co for o in os_ for v in o.data.vertices]
    lo=[min(p[k] for p in P) for k in range(3)]; hi=[max(p[k] for p in P) for k in range(3)]; c=Vector([(a+b)/2 for a,b in zip(lo,hi)]); s=min(1.6/(hi[2]-lo[2]),.8/(hi[0]-lo[0]))
    tri=sum(len(q.vertices)-2 for o in os_ for q in o.data.polygons)
    for o in os_: o.matrix_world=Matrix.Translation((i*1.0,0,0))@Matrix.Scale(s,4)@Matrix.Rotation(math.radians(-22),4,'Z')@Matrix.Translation(-c)
    info.append((n,tri,round(max(h-l for h,l in zip(hi,lo)),2))); print(info[-1])
sc=bpy.context.scene; n=len(G); cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera=cam
cam.data.type='ORTHO'; cam.data.ortho_scale=n; cam.location=((n-1)/2,-10,0); cam.rotation_euler=(math.pi/2,0,0)
for rot,e in(((1.0,.4,.3),3.5),((1.2,-.7,-.3),2)):
    l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN')); l.data.energy=e; l.rotation_euler=rot; sc.collection.objects.link(l)
w=bpy.data.worlds.new('w'); w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(.3,.32,.35,1); sc.world=w
sc.render.resolution_x=n*360; sc.render.resolution_y=684; sc.render.engine='BLENDER_EEVEE' if any(e.identifier=='BLENDER_EEVEE' for e in sc.render.bl_rna.properties['engine'].enum_items) else 'BLENDER_EEVEE_NEXT'
sc.render.threads_mode='FIXED'; sc.render.threads=4; sc.view_settings.view_transform='Standard'
sc.render.filepath=os.path.abspath('s/sample.png'); bpy.ops.render.render(write_still=True); json.dump(info,open('s/sample.json','w',encoding='utf8'),ensure_ascii=False)
