"""Draws the Proteans' own sprites: icons, seed, whip, shots, alerts and greyed slimes, in one metal-and-light treatment.

    python Tools/_WG/Proteans/sprites.py . Resources/Textures/_WG/Proteans

Needs Pillow and numpy. Writes a contact sheet, _sheet.png, beside the output; don't commit it.
"""
import json,math,os,sys
from PIL import Image,ImageDraw
import numpy as np
SRC,OUT=sys.argv[1],sys.argv[2]; T=SRC+'/Resources/Textures/'; Q=8; N=32
RAMP=[(11,10,15),(41,38,47),(76,72,83),(116,111,121),(166,161,168),(236,230,226)]
ACC=(90,209,255); GREEN=(159,196,106); HOT=(255,154,74); PAPER=(214,208,204)
def canvas(): return Image.new('L',(N*Q,N*Q),0)
class M:
    'A shape mask, drawn oversize in pixel units.'
    def __init__(s): s.i=canvas(); s.d=ImageDraw.Draw(s.i)
    def q(s,v): return [x*Q for x in v]
    def ell(s,x0,y0,x1,y1,f=255): s.d.ellipse(s.q((x0,y0,x1,y1)),fill=f); return s
    def box(s,x0,y0,x1,y1,f=255,r=0): s.d.rounded_rectangle(s.q((x0,y0,x1,y1)),radius=r*Q,fill=f); return s
    def poly(s,*p,f=255): s.d.polygon([(x*Q,y*Q) for x,y in p],fill=f); return s
    def line(s,*p,w=2,f=255):
        s.d.line([(x*Q,y*Q) for x,y in p],fill=f,width=int(w*Q),joint='curve')
        for x,y in (p[0],p[-1]): s.d.ellipse(s.q((x-w/2,y-w/2,x+w/2,y+w/2)),fill=f)
        return s
    def curve(s,fn,t0,t1,w=2,n=60,f=255): return s.line(*[fn(t0+(t1-t0)*k/n) for k in range(n+1)],w=w,f=f)
    def a(s): return np.asarray(s.i.resize((N,N),Image.BOX))>127
def body(cx,top,h):
    im=Image.new('RGBA',(32,32)); R='Mobs/Species/Slime/parts.rsi/'
    for p in ('l_leg','r_leg','l_foot','r_foot','torso_m','l_arm','r_arm','l_hand','r_hand','head_m'): im.alpha_composite(Image.open(T+R+p+'.png').convert('RGBA').crop((0,0,32,32)))
    b=im.getbbox(); im=im.crop(b).split()[3]; w=round(im.width*h/im.height); im=im.resize((w,h),Image.LANCZOS)
    a=np.zeros((N,N),bool); g=np.asarray(im)>120; x=round(cx-w/2); a[top:top+h,x:x+w]=g[:N-top]; return a
def dist(a):
    d=np.zeros(a.shape); cur=a.copy(); k=0
    while cur.any():
        k+=1; d[cur]=k; p=np.pad(cur,1); cur=cur&p[:-2,1:-1]&p[2:,1:-1]&p[1:-1,:-2]&p[1:-1,2:]
    return d
class Icon:
    def __init__(s): s.p=np.zeros((N,N,4),np.uint8)
    def metal(s,a,lo=0.0,hi=1.0,outline=True):
        d=dist(a); g=np.pad(np.minimum(d,4),1,mode='constant'); gx=(g[1:-1,2:]-g[1:-1,:-2])/2; gy=(g[2:,1:-1]-g[:-2,1:-1])/2
        for y in range(N):
            for x in range(N):
                if not a[y,x]: continue
                v=.42+.30*(gx[y,x]*.6+gy[y,x]*.9)+.06*math.sin(x*.9+y*.6); v=lo+(hi-lo)*v
                if outline and d[y,x]==1: v=.16 if (gx[y,x]+gy[y,x])<=.2 else .55*hi
                s.p[y,x]=(*RAMP[int(np.clip(round(v*5),0,5))],255)
        return s
    def flat(s,a,c,alpha=255): s.p[a]=(*c,alpha); return s
    def light(s,x,y,r=2.4,c=ACC):
        for yy in range(N):
            for xx in range(N):
                k=math.hypot(xx+.5-x,yy+.5-y)
                if k<r*2.0 and s.p[yy,xx,3]>0:
                    m=max(0,1-k/(r*2.0)); core=k<r*.62; b=np.array(s.p[yy,xx,:3],float); t=np.array(c,float); t=t*.45+140 if core else t
                    s.p[yy,xx,:3]=np.clip(b*(1-min(1,m*1.25))+t*min(1,m*1.25),0,255)
        return s
    def im(s): return Image.fromarray(s.p)
def kern(cx,cy,rx=4.6,ry=6.4):
    m=M(); m.d.polygon([((cx+rx*(1-.32*max(0,-math.sin(t)))*math.cos(t))*Q,(cy+ry*math.sin(t))*Q) for t in np.linspace(0,2*math.pi,64)],fill=255); return m.a()
def split(ic,cx,cy,ry=6.4,c=ACC):
    a=M().curve(lambda t:(cx+math.sin(t*1.25)*1.25,cy+t),-ry*.68,ry*.68,w=1.3).a(); ic.flat(a,c); b=M().curve(lambda t:(cx+math.sin(t*1.25)*1.25,cy+t),-ry*.3,ry*.3,w=.9).a(); return ic.flat(b,tuple(min(255,int(v*.4+150)) for v in c))
def seedy(cx,cy,rx=4.6,ry=6.4,c=ACC): ic=Icon().metal(kern(cx,cy,rx,ry),.2,1); return split(ic,cx,cy,ry,c)
def over(*ics):
    b=Image.new('RGBA',(N,N)); [b.alpha_composite(i.im() if isinstance(i,Icon) else i) for i in ics]; return b
def arrow(x0,y0,x1,y1,w=1.8,h=4):
    a=math.atan2(y1-y0,x1-x0); m=M().line((x0,y0),(x1-math.cos(a)*h*.7,y1-math.sin(a)*h*.7),w=w)
    m.poly((x1,y1),(x1-h*math.cos(a-.62),y1-h*math.sin(a-.62)),(x1-h*math.cos(a+.62),y1-h*math.sin(a+.62))); return m.a()
def blob(x0,y0,x1,y1): 
    m=M().ell(x0,y0,x1,y1); m.box(x0+.6,(y0+y1)/2+.5,x1-.6,y1,r=2); return m.a()
I={}
def puddle(cx=16,cy=20): return M().ell(cx-12,cy-5,cx+8,cy+6).ell(cx-3,cy-8,cx+11,cy+3).ell(cx+7,cy+3,cx+12,cy+7).ell(cx-13,cy-7,cx-9,cy-4).a()
I['puddle']=over(Icon().metal(puddle()).light(16,19,2.8))
door=Icon().metal(M().box(6,2,15,23).a(),.25,.75).metal(M().box(17,2,26,23).a(),.25,.75); I['seep']=over(door,Icon().metal(M().ell(2,22,30,30).a()).light(16,26,2.4))
cr=Icon().metal(M().box(6,8,26,27,r=1).a()); cr.flat(M().line((8,10),(24,25),w=1.2).a()|M().line((24,10),(8,25),w=1.2).a(),RAMP[1]); cr.flat(M().ell(9,19,10.6,20.6).ell(13,12,14.6,13.6).ell(20,21,21.6,22.6).ell(22,14,23.6,15.6).a(),ACC); I['copy']=over(cr.light(16,17.5,2.4))
ms=M().ell(6,13,24,27).ell(18,14,29,25).ell(18,9,24,16).ell(23,10,28,16); ms.curve(lambda t:(8-5*t,22+4*math.sin(t*3)),0,1,w=1.4); I['animal']=over(Icon().metal(ms.a()).light(15,20,2.6))
I['bud']=over(Icon().metal(blob(3,7,21,26)).light(12,18,2.5),Icon().metal(blob(20,18,30,28)).light(25,24,1.5))
def br(a,b,c,d): return M().line((a,b+5),(a,b),(a+5,b),w=1.4).line((c-5,b),(c,b),(c,b+5),w=1.4).line((c,d-5),(c,d),(c-5,d),w=1.4).line((a+5,d),(a,d),(a,d-5),w=1.4).a()
I['focus']=over(Icon().metal(blob(9,11,23,25)).light(16,19,2.6),Icon().flat(br(3,4,29,29),PAPER))
I['return']=over(Icon().metal(blob(2,18,12,28)).light(7,24,1.5),Icon().metal(body(23,5,24)).light(23,13,2.2),Icon().flat(arrow(9,14,18,10),PAPER))
I['speak']=over(Icon().metal(blob(3,14,19,29)).light(11,23,2.2),Icon().flat(M().box(15,3,30,14,r=2.5).poly((18,13),(23,13),(17,18)).a(),PAPER),Icon().flat(M().ell(18,7.6,20,9.6).ell(21.6,7.6,23.6,9.6).ell(25.2,7.6,27.2,9.6).a(),RAMP[1]))
def shot(c,trail,big=0): return Icon().flat(M().line((4,28),(13,19),w=1.4).line((3,21),(10,15.5),w=1.2).line((11,29),(17,22),w=1.2).a(),trail).metal(M().ell(13-big,5-big,27,19).a()).light(20-big/2,12-big/2,2.6,c)
I['steady']=over(shot(ACC,RAMP[4]))
ca=shot(GREEN,GREEN); ca.flat(M().line((14,19),(13,24),w=1.6).line((19,20),(19,27),w=1.6).line((24,18),(25,22),w=1.4).a(),GREEN); I['caustic']=over(ca)
pl=M().poly((16,2),(28,6),(27,18),(16,30),(5,18),(4,6)).a(); p=Icon().metal(pl,.1,.9); p.flat(M().line((8,9),(16,12),(24,9),w=1.2).line((16,12),(16,26),w=1.2).a(),RAMP[0]); I['plate-shot']=over(p,Icon().metal(M().ell(10,9,22,21).a()).light(16,15,2.7))
def lash(w): return M().curve(lambda t:(5+t*22,24-t*13+7.5*math.sin(t*6.4)*(.35+t*.65)),0,1,w=w)
I['whip']=over(Icon().metal(lash(3.4).a()),Icon().metal(M().line((3,28),(8,22.5),w=4.2).a()).light(6,25,1.6),Icon().flat(M().ell(25.4,9.6,29,13.2).a(),RAMP[5]))
h=body(21,4,26); d=dist(h); I['double']=over(Icon().flat(h&(d==1),RAMP[4]).flat(h&(d>1),RAMP[2],110),Icon().metal(body(11,4,26)).light(11,13,2.2))
bt=Icon().metal(blob(4,7,28,28)).light(16,12,2); mo=M().poly((7,18),(25,18),(22,25),(10,25)).a(); bt.flat(mo,RAMP[0]); te=M()
for k in range(5): te.poly((7.6+k*3.6,17.6),(10.4+k*3.6,17.6),(9+k*3.6,21.4)); 
for k in range(4): te.poly((10+k*3.4,25.2),(12.6+k*3.4,25.2),(11.3+k*3.4,21.8))
bt.flat(te.a(),RAMP[5]); I['biter']=over(bt)
I['leave']=over(Icon().flat(body(10,4,26),RAMP[2]),seedy(22,13,3.6,5),Icon().flat(arrow(15,25,29,25),PAPER))
def suit(cx=16,t=2,h=28): return Icon().metal(body(cx,t,h),.05,.7)
su=suit(); su.flat(M().box(12,4.6,20,8,r=1.6).a(),ACC); I['suit']=over(su.light(16,14.5,2.6))
co=suit(16,9,22).light(16,12,2.2); co.flat(M().line((9,20),(6,3),w=.9).line((16,8),(16,3),w=.9).line((23,20),(26,3),w=.9).box(4,1.4,28,3.6,r=1).a(),PAPER); I['control']=over(co)
hand=lambda: M().box(9,15,23,28,r=3).box(8.6,6,11.6,18,r=1.5).box(12.6,4,15.6,18,r=1.5).box(16.6,4.6,19.6,18,r=1.5).box(20.4,7,23.4,18,r=1.5).line((9.6,22),(4.6,16.6),w=3).a()
I['offer']=over(Icon().metal(hand()),seedy(16,21.5,3,4.4))
fi=Icon().metal(M().box(7,11,25,26,r=4).box(8,8,12,17,r=2).box(12,7,16,17,r=2).box(16,7.4,20,17,r=2).box(20,8.6,24,17,r=2).box(6,15,16,20,r=2).a()); I['take-back']=over(fi.light(17,22,2))
I['hurry']=over(Icon().metal(M().line((17,3),(14,13),(20,19),(16,29),w=4).line((14,13),(8,18),(9,26),w=4).line((16,29),(21,29),w=3).line((9,26),(4,28),w=3).a()).light(15,11,2.2),Icon().flat(M().line((24,8),(30,8),w=1.3).line((25,14),(30,14),w=1.3).line((24,20),(30,20),w=1.3).a(),PAPER))
te=Icon().flat(M().poly((4,20),(12,13),(28,8),(21,17),(8,24)).a(),(122,28,34)).flat(M().poly((8,20),(14,15.4),(23,12),(18,17),(10,21)).a(),(58,10,18)); st=M()
for k in range(5): st.line((7+k*4.4,14-k*1.2),(8.6+k*4.2,25-k*2.4),w=1.7)
I['tend']=over(te,Icon().metal(st.a(),.35,1,False),Icon().metal(M().line((26,14),(29,24),w=2).a()).light(28.5,24,1.4))
I['fetch']=over(Icon().metal(blob(4,15,20,29)).light(12,23,2.3),Icon().flat(M().box(7,8,16,16,r=1).a(),(150,112,70)).flat(M().line((7,12),(16,12),w=1).a(),(90,62,38)),Icon().flat(M().curve(lambda t:(16+11*math.sin(t),12-9*math.cos(t)),.1,2.1,w=1.5).a()|M().poly((24,15.6),(30,16.2),(26,21)).a(),PAPER))
sc=Icon().metal(M().box(4,4,28,20,r=1.5).a(),.1,.6); sc.flat(M().box(6.6,6.6,25.4,17.4).a(),(18,44,60)); sc.flat(M().line((9,10),(17,10),w=1).line((9,13),(21,13),w=1).a(),ACC); I['console']=over(sc,Icon().metal(M().curve(lambda t:(29-t*13,31-t*15-3*math.sin(t*5)),0,1,w=3).a()).light(16,16,1.5))
ch=lambda: M().poly((9,8),(13,6),(19,6),(23,8),(27,13),(23,16),(22,26),(10,26),(9,16),(5,13)).a()
sp=Icon().metal(ch(),.1,.95); sp.flat(M().line((16,8),(16,25),w=1.1).line((10.5,17),(21.5,17),w=1.1).a(),RAMP[0]); I['shift']=over(sp,Icon().flat(M().curve(lambda t:(16+14*math.cos(t),16+13.6*math.sin(t)),-2.6,-.7,w=1.5).poly((28.8,4.4),(29.4,10.6),(23.6,8.4)).curve(lambda t:(16+14*math.cos(t),16+13.6*math.sin(t)),.55,2.45,w=1.5).poly((3.2,27.6),(2.6,21.4),(8.4,23.6)).a(),ACC))
I['lurch']=over(seedy(11,16,5,7),Icon().flat(arrow(18,16,30,16),PAPER),Icon().flat(M().line((3,26),(18,26),w=1.2).a(),RAMP[3]))
I['fold']=over(Icon().flat(body(9,3,25),RAMP[2]),seedy(23,20,4.4,6.4),Icon().flat(arrow(14,7,22,11.4),PAPER))
ti=Icon().metal(M().box(2,2,30,30,r=1).a(),.25,.6); ti.flat(M().line((16,2),(16,30),w=1).line((2,16),(30,16),w=1).a(),RAMP[1]); ti.flat(M().poly((9,8),(17,5),(24,9),(27,17),(22,25),(13,27),(6,21),(5,13)).a(),(5,5,12)); I['plug']=over(ti,Icon().metal(M().ell(7,10,20,24).ell(13,7,25,20).ell(12,14,24,25).a()).light(16,16,2.8))
ha=Icon().metal(np.roll(hand(),3,1)); I['feel']=over(Icon().flat(sum((M().curve(lambda t,r=r:(6+r*math.cos(t),9+r*math.sin(t)),-1.9,1.9 if r<6 else 1.3,w=1.1).a() for r in (3.4,6.4)),np.zeros((N,N),bool)),ACC),ha.light(19,22,2.2))
I['trace']=over(Icon().metal(M().poly((16,3),(27,10),(27,22),(16,29),(5,22),(5,10)).a()).light(16,16,3.4))
I['fresh']=over(Icon().metal(body(16,3,27),.35,1).light(16,13,3.6))
def rsi(name,states,cr,size=(32,32)):
    d=os.path.join(OUT,name); os.makedirs(d,exist_ok=True); L=[]
    for n,(im,extra) in states.items(): im.save(os.path.join(d,n+'.png'),optimize=True); L.append(dict(name=n,**extra))
    json.dump(dict(version=1,license='CC-BY-SA-3.0',copyright=cr,size=dict(x=size[0],y=size[1]),states=L),open(os.path.join(d,'meta.json'),'w',encoding='utf-8',newline='\n'),indent=2)
own='Drawn for Wolfgate by Tools/_WG/Proteans/sprites.py; body outlines from Mobs/Species/Slime/parts.rsi (tgstation)'
rsi('actions.rsi',{k:(v,{}) for k,v in I.items()},own)
S={}
S['icon']=(over(seedy(16,17,5.4,7.4)),{}); base=Icon().metal(kern(16,17,5.4,7.4),.2,1); S['seed']=(over(base),{}); gl=Icon(); split(gl,16,17,7.4,(190,190,190)); S['light']=(gl.im(),{})
rsi('seed.rsi',S,own)
# The seed's light where it shows through a body: a soft round halo to tint, and the hot middle of it.
def disc(fn): return Image.fromarray(np.array([[(255,255,255,int(255*min(1,max(0,fn(math.hypot(x-7.5,y-7.5)))))) for x in range(16)] for y in range(16)],np.uint8))
rsi('light.rsi',{'glow':(disc(lambda d:max(0,1-d/3.4)*.95+max(0,1-d/7.4)*.3),{}),'core':(disc(lambda d:1.15-d/1.7),{})},own,(16,16))
def fig(level,c=ACC):
    a=body(16,2,29); ys=np.where(a.any(1))[0]; top=ys[0]+(ys[-1]-ys[0]+1)*(1-level/10); i=Icon(); d=dist(a); i.flat(a,RAMP[0],170); i.flat(a&(d==1),RAMP[2])
    f=a.copy(); f[:int(round(top))]=False
    if f.any(): i.metal(f,.15,1,False); i.flat(a&(d==1)&f,RAMP[1]); r=int(round(top)); i.flat(f&(np.arange(N)[:,None]==r),RAMP[5])
    if level>=6: i.light(16,12.5,2.6,c)
    return i
A={f'mass{k}':(fig(k).im(),{}) for k in range(11)}; lo=fig(1); lo.flat(M().box(25,4,28,14,r=1).box(25,16,28,19,r=1).a(),(236,86,86)); A['mass-low']=(lo.im(),{})
def sd(level):
    a=kern(16,16,8,11.5); ys=np.where(a.any(1))[0]; i=Icon(); i.metal(a,0,.55); top=int(round(ys[0]+(ys[-1]-ys[0]+1)*(1-level/10))); f=M().curve(lambda t:(16+math.sin(t*.75)*2.2,16+t),-8.6,8.6,w=2.6).a(); i.flat(f,RAMP[0]); g=f.copy(); g[:top]=False; i.flat(g,ACC); return i
A.update({f'seed{k}':(sd(k).im(),{}) for k in range(11)}); A['fresh']=(I['fresh'],{}); A['traces']=(I['trace'],{}); rsi('alerts.rsi',A,own)
def fourway(front): return front
W={'icon':(I['whip'],{})}
def held(flip):
    sh=Image.new('RGBA',(64,64))
    for k,(ox,oy,mx) in enumerate(((22,15,1),(10,15,-1),(17,15,1),(15,15,-1))):
        if flip: ox,mx=32-ox,-mx
        a=M().curve(lambda t:(ox+mx*(t*8+1.6*math.sin(t*7)),oy+t*13),0,1,w=1.7).a(); sh.paste(Icon().metal(a,.2,1,False).im(),((k%2)*32,(k//2)*32))
    return sh
W['inhand-left']=(held(False),dict(directions=4)); W['inhand-right']=(held(True),dict(directions=4)); rsi('whip.rsi',W,own)
B={'glob':(Icon().metal(M().ell(12.4,12.4,19.6,19.6).a()).im(),{}),'slug':(Icon().metal(M().box(12,10,20,22,r=3.6).a()).im(),{}),'pellet':(Icon().metal(M().ell(13.8,13.8,18.2,18.2).a()).im(),{}),'spark':(over(Icon().metal(M().ell(12.4,12.4,19.6,19.6).a()),Icon().flat(M().line((8,14),(12,16),(10,19),w=1).line((24,12),(20,15),(23,18),w=1).a(),(200,232,255))),{})}; rsi('shots.rsi',B,own)
# Slimes and puddles in grey, so a tint gives the colour asked for.
def grey(p,states,name,cr):
    m=json.load(open(T+p+'/meta.json',encoding='utf-8-sig')); o={}
    for s in m['states']:
        if s['name'] not in states: continue
        a=np.asarray(Image.open(T+p+'/'+s['name']+'.png').convert('RGBA')).astype(float); v=a[...,:3].max(2)*.55+a[...,:3].mean(2)*.45; k=v[a[...,3]>200]; lo,hi=np.percentile(k,3),np.percentile(k,98); g=np.clip((v-lo)/(hi-lo),0,1)*165+82
        o[states[s['name']]]=(Image.fromarray(np.dstack([g,g,g,a[...,3]]).astype(np.uint8)),{k:v for k,v in s.items() if k!='name'})
    rsi(name,o,cr+' Original: '+m['copyright'],(m['size']['x'],m['size']['y']))
grey('Mobs/Aliens/slimes.rsi',{'blue_adult_slime':'puddle','blue_adult_slime_dead':'puddle-dead','rainbow_baby_slime':'bud','green_adult_slime':'blob','rainbow_baby_slime_dead':'bud-dead'},'goo.rsi','Greyed for Wolfgate by Tools/_WG/Proteans/sprites.py.')
grey('Fluids/puddle.rsi',{'splat0':'spill'},'spill.rsi','Greyed for Wolfgate by Tools/_WG/Proteans/sprites.py.')
names=list(I)+['seed','whip-l','mass10','mass6','mass2','mass-low','seed4','glob','slug','pellet','spark']; ims=[I[k] for k in I]+[S['icon'][0],W['inhand-left'][0].crop((0,0,32,32)),A['mass10'][0],A['mass6'][0],A['mass2'][0],A['mass-low'][0],A['seed4'][0]]+[B[k][0] for k in B]
sh=Image.new('RGB',(9*118,((len(ims)+8)//9)*132),(46,42,50)); d=ImageDraw.Draw(sh)
for i,(n,im) in enumerate(zip(names,ims)): b=im.resize((96,96),0); x,y=(i%9)*118+11,(i//9)*132+6; sh.paste(b,(x,y),b); d.text((x,y+100),n,fill=(235,230,235))
sh.save(OUT+'/_sheet.png'); print(len(I),'icons')
