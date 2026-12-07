# blender -b --python render_check.py -- out.png  名稱:mdl[,mdl..] ...   欄=武器；列=正面、側面、斜 45 度
import bpy,sys,os,math
from mathutils import Vector,Matrix
A=sys.argv[sys.argv.index('--')+1:]; here=os.path.dirname(os.path.abspath(__file__)); D=os.path.join(here,'ref')
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
mt=bpy.data.materials.new('m'); mt.use_nodes=True; b=next(n for n in mt.node_tree.nodes if n.type=='BSDF_PRINCIPLED'); t=mt.node_tree.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(os.path.join(here,'out','wzo3_tex.tga')); mt.node_tree.links.new(t.outputs[0],b.inputs['Base Color']); b.inputs['Roughness'].default_value=.55; mt.use_backface_culling=True
W=1.0;H=1.9
for i,it in enumerate(A[1:]):
    _,fs=it.split(':'); S=[]
    for f in fs.split(','):
        before=set(bpy.data.objects); bpy.ops.scene.nvb_mdlimport(filepath=os.path.join(D,f+'.mdl'),directory=D,files=[{'name':f+'.mdl'}]); bpy.context.view_layer.update()
        new=[o for o in bpy.data.objects if o not in before]
        for o in new:
            if o.type=='MESH' and len(o.data.polygons): S.append((o.data.copy(),o.matrix_world.copy()))
        for o in new: bpy.data.objects.remove(o)
    pts=[M@v.co for m,M in S for v in m.vertices]; lo=Vector([min(p[k] for p in pts) for k in range(3)]); hi=Vector([max(p[k] for p in pts) for k in range(3)]); c=(lo+hi)/2; e=hi-lo
    s=min(1.75/max(e.y,.01),.9/max(e.z,e.x,.01)) 
    for r,ry in enumerate((0,90,40)):
        # 引擎 Y=長 → 畫面上；Z=寬 → 畫面右
        B=Matrix(((0,0,1,0),(0,1,0,0),(-1,0,0,0),(0,0,0,1)))
        for m,M in S:
            o=bpy.data.objects.new('p',m); bpy.context.scene.collection.objects.link(o); o.matrix_world=Matrix.Translation((i*W,-r*H,0))@Matrix.Rotation(math.radians(ry),4,'Y')@B@Matrix.Scale(s,4)@Matrix.Translation(-c)@M
            m.materials.clear(); m.materials.append(mt)
n=len(A)-1; sc=bpy.context.scene; cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera=cam; cam.data.type='ORTHO'; cam.data.ortho_scale=max(n*W,3*H); cam.location=((n-1)*W/2,-H,10)
for rot,e in(((.6,.5,0),3.2),((-.5,-.6,0),1.6)):
    l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN')); l.data.energy=e; l.rotation_euler=rot; sc.collection.objects.link(l)
w=bpy.data.worlds.new('w'); w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(.25,.27,.3,1); sc.world=w
sc.render.resolution_x=int(n*W*340); sc.render.resolution_y=int(3*H*340); sc.render.threads_mode='FIXED'; sc.render.threads=4; sc.view_settings.view_transform='Standard'
ids=[e.identifier for e in sc.render.bl_rna.properties['engine'].enum_items]; sc.render.engine='BLENDER_EEVEE' if 'BLENDER_EEVEE' in ids else 'BLENDER_EEVEE_NEXT'
sc.render.filepath=os.path.abspath(A[0]); bpy.ops.render.render(write_still=True)
