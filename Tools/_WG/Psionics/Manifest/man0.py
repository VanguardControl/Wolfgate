from look import *
import numpy as np
M='_WG/Psionics/Manifest/'
COL=(193,123,255)
def tint(im,c):
    a=np.array(im).astype(float); a[...,:3]*=np.array(c)/255; return Image.fromarray(a.astype(np.uint8))
def cur(n,pre,d=0,c=COL):
    o=frames(M+n+'.rsi',pre,d).copy()
    for s,t in (('-1-c1',c),('-2-c1',c),('-core',None)):
        f=frames(M+n+'.rsi',pre+s,d); o.alpha_composite(tint(f,t) if t else f)
    return o
def human(d,shoes=True):
    P='Mobs/Species/Human/parts.rsi'; o=Image.new('RGBA',(32,32))
    for s in ('l_leg','r_leg','torso_f','l_foot','r_foot','l_arm','r_arm','l_hand','r_hand','head_f'): o.alpha_composite(tint(frames(P,s,d),(226,184,160)))
    C='_WG/Psionics/Clothing/esper_current.rsi'
    o.alpha_composite(frames(C,'female-equipped-INNERCLOTHING',d))
    for s in ('-1-c1','-2-c1'): o.alpha_composite(tint(frames(C,'female-equipped-INNERCLOTHING'+s,d),COL))
    o.alpha_composite(frames('Clothing/Shoes/Boots/jackboots.rsi','equipped-FEET',d))
    o.alpha_composite(tint(frames('Mobs/Customization/human_hair.rsi','bob',d),(120,92,150)))
    return o
if __name__=="__main__":
    N=['knife','probe','driver','spanner','cutters','pry','ward','sabre','twin']
    st=[('Objects/Weapons/Melee/combat_knife.rsi','icon'),('Objects/Tools/multitool.rsi','icon'),('Objects/Tools/screwdriver.rsi','screwdriver'),('Objects/Tools/wrench.rsi','icon'),('Objects/Tools/wirecutters.rsi','cutters'),('Objects/Tools/crowbar.rsi','icon'),('Objects/Weapons/Melee/e_shield.rsi','icon'),('Objects/Weapons/Melee/e_sword.rsi','e_sword'),('Objects/Weapons/Melee/e_sword_double.rsi','icon')]
    S=6; o=Image.new('RGBA',(9*34*S,7*34*S),(98,104,120,255))
    for i,(n,(r,s)) in enumerate(zip(N,st)):
        try:
            m=json.load(open(R+r+'/meta.json')); nm=[q['name'] for q in m['states']]
            if i in (0,1,2,3,4,5,6,7,8): print(r,[(q['name'],q.get('directions',1),len(q.get('delays',[[1]])[0])) for q in m['states']][:16],m['size'])
            im=frames(r,s if s in nm else nm[0])
        except Exception as e: print(r,e); im=Image.new('RGBA',(32,32))
        o.alpha_composite(im.resize((im.width*S,im.height*S),0),(i*34*S,0))
        o.alpha_composite(cur(n,'icon').resize((192,192),0),(i*34*S,34*S))
        for d in range(4):
            h=human(d); h.alpha_composite(cur(n,'inhand-right',d)) if d!=1 else None
            if d==1: q=cur(n,'inhand-right',d); q.alpha_composite(h); h=q
            o.alpha_composite(h.resize((192,192),0),(i*34*S,(2+d)*34*S))
        o.alpha_composite(cur(n,'inhand-left',0).resize((192,192),0),(i*34*S,6*34*S))
    o.save('m0.png'); print(o.size)
