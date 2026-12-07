# blender -b --python render_icons.py -- <暫存資料夾>   每層各算一張大圖（同鏡頭、透明底），再由 build_icons.py 縮成 TGA
import bpy,sys,os,math
from mathutils import Vector,Matrix
TMP=sys.argv[sys.argv.index('--')+1]; here=os.path.dirname(os.path.abspath(__file__)); D=os.path.join(here,'out')
B=Matrix(((0,0,1,0),(0,1,0,0),(-1,0,0,0),(0,0,0,1)))
SETS=[('wzhhh',['wzhhh_b_011','wzhhh_m_011','wzhhh_t_011'],64,128,14),('wzhur',['wzhur_b_011','wzhur_m_011','wzhur_t_011'],64,128,0),('wzhsc',['wzhsc_b_011','wzhsc_m_011','wzhsc_t_011'],64,64,0),('wzhnt',['wzhnt_011'],32,32,38)]
for nm,fs,w,h,ro in SETS:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    mt=bpy.data.materials.new('m'); mt.use_nodes=True; b=next(n for n in mt.node_tree.nodes if n.type=='BSDF_PRINCIPLED'); t=mt.node_tree.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(os.path.join(D,'wzo3_tex.tga')); mt.node_tree.links.new(t.outputs[0],b.inputs['Base Color']); b.inputs['Roughness'].default_value=.5
    L=[]
    for f in fs:
        before=set(bpy.data.objects); bpy.ops.scene.nvb_mdlimport(filepath=os.path.join(D,f+'.mdl'),directory=D,files=[{'name':f+'.mdl'}]); bpy.context.view_layer.update()
        new=[o for o in bpy.data.objects if o not in before]; S=[(o.data.copy(),o.matrix_world.copy()) for o in new if o.type=='MESH' and len(o.data.polygons)]
        for o in new: bpy.data.objects.remove(o)
        obs=[]
        for m,M in S:
            o=bpy.data.objects.new('p',m); bpy.context.scene.collection.objects.link(o); o.matrix_world=Matrix.Rotation(math.radians(ro if h==w else 0),4,'Z')@Matrix.Rotation(math.radians(28 if h!=w else 12),4,'Y')@B@M; m.materials.clear(); m.materials.append(mt); obs.append(o)
        L.append((f,obs))
    bpy.context.view_layer.update(); pts=[o.matrix_world@v.co for _,q in L for o in q for v in o.data.vertices]
    lo=[min(p[k] for p in pts) for k in (0,1)]; hi=[max(p[k] for p in pts) for k in (0,1)]
    px=max((hi[0]-lo[0])/(w-4),(hi[1]-lo[1])/(h-4)); sc=bpy.context.scene; cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera=cam; cam.data.type='ORTHO'; cam.data.ortho_scale=px*max(w,h); cam.location=((lo[0]+hi[0])/2,(lo[1]+hi[1])/2,10)
    for rot,e in(((.6,.5,0),3.6),((-.5,-.6,0),1.6)):
        l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN')); l.data.energy=e; l.rotation_euler=rot; sc.collection.objects.link(l)
    wd=bpy.data.worlds.new('w'); wd.use_nodes=True; wd.node_tree.nodes['Background'].inputs[0].default_value=(.35,.36,.4,1); sc.world=wd
    sc.render.film_transparent=True; sc.render.resolution_x=w*8; sc.render.resolution_y=h*8; sc.render.threads_mode='FIXED'; sc.render.threads=4; sc.view_settings.view_transform='Standard'; sc.render.image_settings.color_mode='RGBA'
    ids=[e.identifier for e in sc.render.bl_rna.properties['engine'].enum_items]; sc.render.engine='BLENDER_EEVEE' if 'BLENDER_EEVEE' in ids else 'BLENDER_EEVEE_NEXT'
    for f,_ in L:
        for g,q in L:
            for o in q: o.is_holdout=(g!=f)   # 別層當遮擋，疊起來前後才對
        sc.render.filepath=os.path.join(TMP,f'i{f}@{w}x{h}.png'); bpy.ops.render.render(write_still=True)
