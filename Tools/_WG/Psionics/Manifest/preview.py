"""Previews drawn from the exported files, never from the drawing code."""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from man0 import human, cur, COL
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'out/')
N=['knife','probe','driver','spanner','cutters','pry','ward','sabre','twin']
F=lambda z:ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf',z)
_c={}
def part(n,s,d,f):
    if (n,s) not in _c:
        q=[q for q in json.load(open(f'{OUT}{n}.rsi/meta.json'))['states'] if q['name']==s][0]
        _c[n,s]=(Image.open(f'{OUT}{n}.rsi/{s}.png').convert('RGBA'),len(q.get('delays',[[1]])[0]))
    im,k=_c[n,s]; i=d*k+f%k; w=im.width//32; return im.crop((i%w*32,i//w*32,i%w*32+32,i//w*32+32))
def new(n,pre,d=0,f=0,c=COL):
    o=part(n,pre,d,f).copy()
    for t in ('-1-c1','-2-c1','-core'):
        p=part(n,pre+t,d,f)
        if t!='-core': a=np.asarray(p).copy(); a[...,:3]=(a[...,:3].astype(int)*np.array(c)//255).astype(np.uint8); p=Image.fromarray(a,'RGBA')
        o.alpha_composite(p)
    return o
def big(im,s): return im.resize((im.width*s,im.height*s),0)
BG=(38,42,54,255); FL=(74,80,96,255)
def gif(frames,path,ms):
    # one shared palette so nothing flickers
    strip=Image.new('RGB',(frames[0].width,frames[0].height*min(4,len(frames))))
    for i in range(min(4,len(frames))): strip.paste(frames[i*len(frames)//min(4,len(frames))].convert('RGB'),(0,i*frames[0].height))
    pal=strip.quantize(255,Image.Quantize.MEDIANCUT,dither=0)
    q=[f.convert('RGB').quantize(palette=pal,dither=0) for f in frames]
    q[0].save(path,save_all=True,append_images=q[1:],duration=ms,loop=0,disposal=1); print(path,os.path.getsize(path)//1024,'KB',q[0].size,len(q))
def cell(n,f,d,side='right',c=COL):
    o=Image.new('RGBA',(66,36),BG); ImageDraw.Draw(o).rectangle((33,1,64,34),fill=FL)
    o.alpha_composite(new(n,'icon',0,f,c),(1,2)); h=human(d); h.alpha_composite(new(n,'inhand-'+side,d,f,c)); o.alpha_composite(h,(33,2)); return o
if __name__=='__main__':
    os.makedirs('prev',exist_ok=True); S=5
    # every tool, icon beside an Esper who turns round while holding it
    fr=[]
    for t in range(64):
        d=(0,2,1,3)[t//16]; o=Image.new('RGBA',(3*67+1,3*37+1),(24,27,36,255))
        for i,n in enumerate(N): o.paste(cell(n,t,d),(1+i%3*67,1+i//3*37))
        fr.append(big(o,S))
    gif(fr,'prev/manifest-gear.gif',100)
    # before and after
    S=4; W=(32*4+10)*S; o=Image.new('RGBA',(W+40,9*33*S+60),BG); dr=ImageDraw.Draw(o); dr.text((20,14),'Now',font=F(28),fill='white'); dr.text((W//2+20,14),'Redrawn',font=F(28),fill='white')
    for i,n in enumerate(N):
        for k in range(2):
            x=20+k*W//2; y=54+i*33*S; o.alpha_composite(big(cur(n,'icon') if k==0 else new(n,'icon',0,1),S),(x,y))
            h=human(0); h.alpha_composite(cur(n,'inhand-right',0) if k==0 else new(n,'inhand-right',0,1)); dr.rectangle((x+33*S,y,x+65*S-1,y+32*S-1),fill=FL); o.alpha_composite(big(h,S),(x+33*S,y))
    o.convert('RGB').save('prev/before-and-after.png')
    # all facings, both hands
    S=3; o=Image.new('RGBA',((9*33)*S+2,(9*33)*S),BG)
    for i,n in enumerate(N):
        o.alpha_composite(big(new(n,'icon',0,1),S),(0,i*33*S))
        for k in range(8):
            h=Image.new('RGBA',(32,32),FL); h.alpha_composite(human(k%4)); h.alpha_composite(new(n,'inhand-'+('right','left')[k//4],k%4,1)); o.alpha_composite(big(h,S),((k+1)*33*S,i*33*S))
    o.convert('RGB').save('prev/all-facings.png')
    # one per Esper colour, dark and light floors
    C=[(193,123,255),(110,215,255),(255,120,150),(255,196,90),(120,240,160)]; S=4; fr=[]
    for t in range(8):
        o=Image.new('RGBA',(9*33,5*33+34),BG)
        for r,c in enumerate(C):
            for i,n in enumerate(N): o.alpha_composite(new(n,'icon',0,t,c),(i*33,r*33+1))
        o.paste((170,177,187,255),(0,5*33,o.width,o.height))
        for i,n in enumerate(N): o.alpha_composite(new(n,'icon',0,t),(i*33,5*33+1))
        fr.append(big(o,S))
    gif(fr,'prev/esper-colours.gif',100)
    # the dimmed lab: the room and the Espers go dark, the light they hold doesn't
    lab=sys.argv[1]  # any picture of the lab at 1x
    if os.path.exists(lab):
        room=Image.open(lab).convert('RGBA').crop((48,128,1008,832)).resize((480,352),0); dim=np.array([.42,.44,.56])
        who=[('spanner',0,'right',(150,100),C[0]),('ward',2,'left',(204,96),C[1]),('sabre',3,'right',(262,100),C[2]),('probe',0,'left',(186,134),C[3]),('twin',1,'right',(240,138),C[4])]
        fr=[]; Z=4; box=(136,72,304,176)
        for t in range(8):
            im=room.copy()
            for n,d,sd,at,c in who: im.alpha_composite(human(d),at)
            a=np.asarray(im.convert('RGB')).astype(float)*dim; im=Image.fromarray(a.astype(np.uint8)).convert('RGBA')
            for n,d,sd,at,c in who: im.alpha_composite(new(n,'inhand-'+sd,d,t,c),at)
            fr.append(big(im.crop(box),Z))
        gif(fr,'prev/manifest-in-the-dark.gif',100); fr[1].convert('RGB').save('prev/dark.png')
