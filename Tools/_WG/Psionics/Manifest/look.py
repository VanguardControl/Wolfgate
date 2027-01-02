from PIL import Image
import json,os,sys
R='/home/user/wolfgate/Resources/Textures/'
def frames(rsi,state,d=0,f=0):
    m=json.load(open(R+rsi+'/meta.json'));w,h=m['size']['x'],m['size']['y']
    im=Image.open(R+rsi+'/'+state+'.png').convert('RGBA');cols=im.width//w
    s=[x for x in m['states'] if x['name']==state][0]
    dl=s.get('delays') or [[1]]*s.get('directions',1)
    i=sum(len(dl[k]) for k in range(d))+f
    return im.crop(((i%cols)*w,(i//cols)*h,(i%cols)*w+w,(i//cols)*h+h))
def comp(rsi,states,d=0,f=0):
    o=None
    for s in states:
        fr=frames(rsi,s,d,f if s!=states[0] else 0)
        o=fr if o is None else Image.alpha_composite(o,fr)
    return o
if __name__=='__main__':
    C='Structures/Machines/computers.rsi'
    rows=[[comp(C,['computer','generic_keyboard',scr,k],d) for d in range(4)] for scr,k in(('rdcomp','rd_key'),('shuttle','generic_keys'),('medcomp','med_key'))]
    L='_WG/Psionics/Lab/'
    E='_WG/Psionics/Equipment/'
    rows.append([comp(L+'instruments.rsi',['terminal','terminal-1-c1']),comp(L+'calibration_coil.rsi',['base','field-c1']),comp(L+'cradle.rsi',['closed']),comp(L+'reservoir.rsi',['base','level-3-c1']),comp(L+'relay_pad.rsi',['icon','idle-c1'])])
    rows.append([comp(E+'mind_scanner.rsi',['base','overlay','scan-1-c1'],d) for d in range(4)]+[comp(E+'isolation_chamber.rsi',['closed','pulse-1-c1'])])
    S=6
    W=max(sum(i.width+4 for i in r) for r in rows)*S;H=sum(max(i.height for i in r)+4 for r in rows)*S
    o=Image.new('RGBA',(W,H),(70,74,82,255));y=0
    for r in rows:
        x=0
        for i in r:
            b=i.resize((i.width*S,i.height*S),0);o.alpha_composite(b,(x,y));x+=(i.width+4)*S
        y+=(max(i.height for i in r)+4)*S
    o.save('look.png');print(o.size)
