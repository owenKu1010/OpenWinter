# py3d python build_icons.py <暫存資料夾>：大圖縮成遊戲圖示 TGA（32 位），並拼一張預覽
import sys,os,glob
from PIL import Image,ImageFilter
T=sys.argv[1]; O=os.path.join(os.path.dirname(os.path.abspath(__file__)),'out'); G={}
for f in sorted(glob.glob(T+'/i*@*.png')):
    n,wh=os.path.basename(f)[:-4].split('@'); w,h=map(int,wh.split('x')); im=Image.open(f).convert('RGBa').resize((w,h),Image.BOX).convert('RGBA')
    c=im.convert('RGB').filter(ImageFilter.UnsharpMask(.8,70,1)); c.putalpha(im.getchannel('A').point(lambda v:min(255,int(v*1.35)))); c.save(os.path.join(O,n+'.tga')); G.setdefault(n[:6],[]).append(c)
P=Image.new('RGB',(4*270,520),(58,50,42))
for i,(k,l) in enumerate(G.items()):
    b=Image.new('RGBA',l[0].size); [b.alpha_composite(x) for x in l]; b4=b.resize((b.width*4,b.height*4),Image.NEAREST); P.paste(b4,(i*270+5,4),b4)
P.save(T+'/icons.png'); print({k:[x.getchannel('A').getbbox() for x in l] for k,l in G.items()})
