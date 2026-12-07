# 把 out/ 的 .mdl、.tga 打成草稿 hak（只寫在本資料夾，不碰 Documents）
import os,glob,struct
H=os.path.dirname(os.path.abspath(__file__)); R={'.mdl':2002,'.tga':3}; F=sorted(f for f in glob.glob(H+'/out/*') if f[-4:] in R)
n=len(F); k=r=d=b''; off=160+n*24+n*8
for i,f in enumerate(F):
    nm,e=os.path.splitext(os.path.basename(f)); assert len(nm)<=16 and nm==nm.lower(); b=open(f,'rb').read()
    k+=struct.pack('<16sIHH',nm.encode(),i,R[e],0); r+=struct.pack('<II',off+len(d),len(b)); d+=b
open(H+'/wzo3_weapons_draft.hak','wb').write(struct.pack('<4s4sIIIIIIIII',b'HAK ',b'V1.0',0,0,n,160,160,160+n*24,126,335,0xFFFFFFFF).ljust(160,b'\0')+k+r+d); print(n,'files',len(d))
