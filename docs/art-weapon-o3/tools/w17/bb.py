import bpy,sys,os
D=os.path.join(os.path.dirname(os.path.abspath(__file__)),'ref')
for f in sys.argv[sys.argv.index('--')+1:]:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    bpy.ops.scene.nvb_mdlimport(filepath=os.path.join(D,f+'.mdl'),directory=D,files=[{'name':f+'.mdl'}]); bpy.context.view_layer.update()
    for o in bpy.data.objects:
        if o.type=='MESH' and len(o.data.vertices):
            P=[o.matrix_world@v.co for v in o.data.vertices]
            print('BB',f,o.name,[round(min(p[k] for p in P),3) for k in range(3)],[round(max(p[k] for p in P),3) for k in range(3)],len(P))
