"""Draws a seam mask for every modsuit plate: thin dark lines between lighter panels, never the outline or a flat dark area.

    python Tools/_WG/Proteans/seams.py . Resources/Textures/_WG/Proteans/Seams

Rerun it after adding or changing a plate's sprites. Needs Pillow. Writes _plates.json beside the masks; don't commit it.
"""
import json,os,re,glob,sys
from PIL import Image
R=sys.argv[1].rstrip('/')+'/Resources/'; T=R+'Textures/'; OUT=sys.argv[2]
PARTS=[('helmet','head','HELMET'),('gloves','gloves','HAND'),('outerClothing','outerClothing','OUTERCLOTHING'),('shoes','shoes','FEET')]
ents={}
for f in glob.glob(R+'Prototypes/**/*.yml',recursive=True):
    t=open(f,encoding='utf-8-sig',errors='replace').read()
    if 'odsuit' not in t: continue
    for b in re.split(r'(?m)^- type: ',t):
        m=re.match(r'entity\b.*?\n  id: (\S+)',b,re.S)
        if m: ents[m.group(1)]=b
def rsi(e,d=0):
    b=ents.get(e)
    if not b or d>6: return None
    m=re.search(r'- type: Clothing\b(?:(?!- type:).)*?sprite: (\S+)',b,re.S) or re.search(r'- type: Sprite\b(?:(?!- type:).)*?sprite: (\S+)',b,re.S)
    if m: return m.group(1)
    p=re.search(r'\n  parent:\s*(\[[^\]]*\]|\S+|(?:\n  - \S+)+)',b)
    for q in re.findall(r'[A-Za-z]\w+',p.group(1)) if p else []:
        r=rsi(q,d+1)
        if r: return r
pats={}
for b in re.split(r'(?m)^- type: modPattern',open(R+'Prototypes/_WG/Modsuits/patterns.yml',encoding='utf-8').read())[1:]:
    i=re.search(r'id: (\w+)',b).group(1); pats[i]=dict(re.findall(r'(head|gloves|outerClothing|shoes): (\w+)',b))
def lum(p): return (p[0]*.3+p[1]*.59+p[2]*.11)
def mask(im,w,h):
    c,r=im.width//w,im.height//h; out=Image.new('RGBA',im.size); px=im.load(); o=out.load(); cov=[0,0]
    for fy in range(r):
        for fx in range(c):
            ox,oy=fx*w,fy*h
            def a(x,y): return 0<=x<w and 0<=y<h and px[ox+x,oy+y][3]>200
            L={(x,y):lum(px[ox+x,oy+y]) for y in range(h) for x in range(w) if a(x,y)}
            if not L: continue
            cand=[]
            for (x,y),v in L.items():
                if not all(a(x+dx,y+dy) for dx,dy in ((1,0),(-1,0),(0,1),(0,-1))): continue
                near=[L[q] for q in ((x+dx,y+dy) for dx in (-2,-1,0,1,2) for dy in (-2,-1,0,1,2)) if q in L]; mean=sum(near)/len(near)
                # darker than both sides on at least one axis: a line, not an area
                hz=min(L[x-1,y],L[x+1,y])-v; vt=min(L[x,y-1],L[x,y+1])-v; s=max(hz,vt)
                if s>0 or mean-v>9: cand.append((max(s,0)*2+(mean-v),x,y))
            cand.sort(reverse=True); k=int(len(L)*.13)
            for s,x,y in cand[:k]:
                if s<4: break
                o[ox+x,oy+y]=(255,255,255,255 if s>14 else 190); cov[0]+=1
            cov[1]+=len(L)
    return out,cov
done={}; rep=[]
for pid,parts in pats.items():
    for key,slot,suf in PARTS:
        e=parts.get('head' if key=='helmet' else key); r=rsi(e) if e else None
        if not r: rep.append((pid,key,'NO RSI',e)); continue
        meta=json.load(open(T+r+'/meta.json',encoding='utf-8-sig')); w,h=meta['size']['x'],meta['size']['y']
        names=[s for s in meta['states'] if re.match(r'equipped-(HELMET|HEAD|HAND|OUTERCLOTHING|FEET)',s['name']) and not re.search(r'-(vox|vulpkanin|avali|resomi|reptilian|moth|arachnid|diona|thaven|harpy|rodentia|feroxi|digi)\b|sealed',s['name'],re.I)]
        if not names: rep.append((pid,key,'NO STATE',r)); continue
        slug=re.sub(r'\.rsi$','',r).replace('/','_').lower().strip('_')
        if (slug) in done: continue
        d=os.path.join(OUT,slug+'.rsi'); os.makedirs(d,exist_ok=True); st=[]
        for s in names:
            im=Image.open(T+r+'/'+s['name']+'.png').convert('RGBA'); o,c=mask(im,w,h); o.save(os.path.join(d,s['name']+'.png'),optimize=True)
            st.append({k:v for k,v in s.items() if k in('name','directions','delays')}); rep.append((pid,s['name'],round(100*c[0]/max(1,c[1])),r))
        json.dump(dict(version=1,license=meta.get('license'),copyright='Seam mask drawn over '+r+' for Wolfgate. Original: '+(meta.get('copyright') or 'see that file'),size=dict(x=w,y=h),states=st),open(os.path.join(d,'meta.json'),'w',encoding='utf-8',newline='\n'),indent=2,ensure_ascii=False); done[slug]=r
bad=[x for x in rep if isinstance(x[2],str)]; ok=[x for x in rep if not isinstance(x[2],str)]
print(len(done),'mask rsis;','problems:',bad[:12]); vals=sorted(x[2] for x in ok if 'OUTER' in x[1]); print('chest coverage % min/median/max',vals[0],vals[len(vals)//2],vals[-1])
json.dump({p:{k:rsi(v) for k,v in q.items()} for p,q in pats.items()},open(OUT+'/_plates.json','w'))
