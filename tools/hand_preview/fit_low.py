"""Finds DeviceUnit.LowGrip: the left hand lower on the back, away from the lens: wrist, turn, fingers, thumb, and the elbow at the hold and with the back up. Run with PDA_THUMBS set to the thumbs of the field PDA:
python fit_low.py Pda 40 26 ; writes low_Pda.json here, the best of seven searches first."""
import sys,os,json,math,numpy as np
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import hands as h, units, fit_grip
from fit_grip import Hand, joints, LIMITS, lines, order
LEFT=np.array((-.7,-1,.3)); BACK=np.array((-1.05,-.8,.1)); HOLD=(np.array((0,-.032,.245)),(7,0,0))
def device(name):
    h.CLOSED=[(4,10,8),(8,13,8),(8,13,8),(8,10,8)]; h.use(name); U=units.ALL[name]; T=U.get("thumbs") or json.load(open(os.environ["PDA_THUMBS"])); T={k:(np.array(v[0]),v[1],v[2]) for k,v in T.items()}
    C=[(tuple(c)+(0.,))[:4] for c in h.CLOSED]; base=(h.wrist_from_device(1),h.m2q(h.hand_in_device(1)),np.array(C,float),T["RestL"]); return U,T,base
ROOM=dict(Pda=0,Rugged=.008,Console=.034)
def mix(a,b,t): return a[0]+(b[0]-a[0])*t, h.slerp(a[1],b[1],t), a[2]+(b[2]-a[2])*t, (h.slerp(a[3][0],b[3][0],t),a[3][1]+(b[3][1]-a[3][1])*t,a[3][2]+(b[3][2]-a[3][2])*t)
def place(arms,U,look,shape,elbow=None):
    """look: x y z pitch yaw roll over. Returns the device's place and turn."""
    look=np.asarray(look,float); over=look[6]; p=HOLD[0]+np.array((U.get("shift",[0])[0],0,0)); d=h.in_game(p+look[:3]); r=h.turn(look[3:6])@h.euler(*HOLD[1]); arms.reset(); h.CLOSED=[tuple(c) for c in shape[2]]
    e=LEFT+((BACK if elbow is None else np.asarray(elbow))-LEFT)*over; arms.touch(1,d,r,shape[0],h.q2m(shape[1]),1,shape[3],1,e); return d,r
def right(arms,U,T,d,r,off=0.):
    at,lies=h.wrist_from_device(-1),h.hand_in_device(-1); arms.touch(-1,d,r,at+np.array(U.get("join",(.105,-.030,.004)))*off,lies,1,T["RestR"],1,U.get("right_elbow",(-.8,-1,-.3)))
import time
from concurrent.futures import ProcessPoolExecutor
LOOKS=[(0,)*7,(-.020,-.020,-.002,-7,-19,-3,0),(.008,.005,.036,-100,-82,-11,1),(.010,.007,.025,-97,-43,-12,.65)]      # both holds, the back up, and on the way there
def run(job):
    name,seed,secs,TOP=job; rng=np.random.default_rng(seed); U,T,base=device(name); room=units.Room(name); hand=Hand(1,2); pads,palm=hand.pads(); a=h.Arms(); bw,bq=base[0],h.q2m(base[1]); C0=base[2]; half=U["size"][0]/2
    looks=[np.array(l,float) for l in LOOKS[:4 if name=='Rugged' else 3]]; looks[2][2]+=.5*ROOM[name]
    b0=hand(bw,bq,C0,base[3]); dd=room(b0); f=hand.bone>3; nt=(hand.bone==0)|f; base_deep=max(.0015,-dd[nt].min()); tv,tip=hand.thumb(bw,bq,base[3]); t0=tv[tip]; rest=t0[np.argsort(t0[:,2])[-8:]].mean(0)
    own=[]
    for l in looks: place(a,U,l,base); own.append(joints(a))
    def shape(x):
        q=bq@h.axis((0,0,1),0)
        r=h.axis((0,0,1),-x[3])@h.axis((0,1,0),x[4])@h.axis((1,0,0),x[5]); p=np.array([-half,-.042,.030]); w=p+r@(bw-p)+x[:3]/1000; c=np.c_[x[6:18].reshape(4,3),C0[:,3]]
        t=h.m2q(h.q2m(base[3][0])@h.axis((1,0,0),x[18])@h.axis((0,1,0),x[19])@h.axis((0,0,1),x[20])); return w,h.m2q(r@bq),c,(t,x[21],x[22])
    def cost(x,full=False):
        s=shape(x); v=hand(s[0],h.q2m(s[1]),s[2],s[3]); d=room(v); deep=np.maximum(0,-d-.0020)*nt; th=(hand.bone>=1)&(hand.bone<=3); tdeep=np.maximum(0,-d-.0022)*th
        touch=[max(0,d[p].min()-.0005) if len(p) else 0 for p in pads]; hold=max(0,np.sort(d[palm])[len(palm)//12]-.002)
        inner=f&(v[:,0]>-.062); top=np.maximum(0,v[inner,1]-TOP).max() if inner.any() else 0
        tv,tip=hand.thumb(s[0],h.q2m(s[1]),s[3]); near=tv[tip]; at=near[np.argsort(near[:,2])[-8:]]; miss=abs(at[:,2].max()-rest[2]); goal=np.array((rest[0],min(rest[1],.02))); off=np.maximum(0,np.hypot(*(at.mean(0)[:2]-goal))-.012)
        c=s[2][:,:3]; k=10*deep.max()+30*deep.mean()+8*tdeep.max()+1.0*sum(touch[1::2])+.3*sum(touch[0::2])+1.2*hold+1.6*top+1.2*max(0,(-half+.080)-v[f,0].max())+3*miss+2*off
        k+=.0010*(np.maximum(0,c-(58,68,45))+np.maximum(0,(-4,0,0)-c)).sum()+.00005*np.abs(np.diff(c,axis=0)).sum()+.00005*np.maximum(0,np.abs(c[:,1]*.62-c[:,2])-8).sum()+.001*(max(0,-x[21])+max(0,-x[22])+max(0,x[21]-50)+max(0,x[22]-60))+.00002*np.abs(x[18:21]).sum()
        if name=='Rugged': side=order(lines(hand.bones(s[0],h.q2m(s[1]),s[2],s[3])[1],hand,v)); k+=4*sum(max(0,.017-q) for q in side)      # no finger across another
        if len(np.nonzero(nt)[0]): k+=2*np.maximum(0,-.004-v[nt,2]).max()
        js=[]
        for i,l in enumerate(looks):
            e=LEFT if i<2 else x[26:29]
            old=LEFT.copy(); globals()["LEFT"]=e if i<2 else old; place(a,U,l,s,e); globals()["LEFT"]=old; j=joints(a); js.append(j)
            k+=.0012*sum(max(0,min(lo+3,o)-q)+max(0,q-max(hi-3,o)) for q,o,(lo,hi) in zip(j[:4],own[i],LIMITS))+.02*max(0,a.pulled-.02)
            el=a.world(a.B("LForearm1"))[1]; ey=(el-a.eye)@a.eye_rot; k+=.10*max(0,ey[1]+.13)          # the elbow stays out of the view
        k+=.0015*(np.linalg.norm(x[23:26]-LEFT)+np.linalg.norm(x[26:29]-BACK))
        if full: return k,dict(deep=round(deep.max()*1000+2,1),thumb_deep=round(tdeep.max()*1000+2.2,1),base_deep=round(base_deep*1000,1),touch=[round(t*1000,1) for t in touch],palm=round(hold*1000,1),top=round(v[inner,1].max()*1000,1) if inner.any() else None,reach=round(v[f,0].max()*1000),thumb=(at.mean(0)*1000).round(1).tolist(),rest=(rest*1000).round(1).tolist(),order=[round(q*1000,1) for q in side] if name=='Rugged' else None,joints=[[round(q) for q in j[:4]] for j in js],was=[[round(q) for q in j[:4]] for j in own])
        return k
    x=np.r_[rng.normal(0,4,3)+(0,-4,0),rng.uniform(4,26),0,0,C0[:,:3].ravel()+rng.uniform(0,8),0,0,0,base[3][1],base[3][2],LEFT,BACK]; b=now=cost(x); top=x; step=np.r_[[8]*3,[10]*3,[9]*12,[12]*3,[10]*2,[.4]*6]; t=time.time(); n=0
    while (g:=(time.time()-t)/secs)<1:
        y=x+rng.normal(size=29)*step*.02**g*(rng.random(29)<(.25 if n%3 else .7)); c=cost(y); n+=1
        if c<now or rng.random()<math.exp(min(0,(now-c)/(.008*.01**g))): x,now=y,c
        if c<b: top,b=y,c
    return cost(top,True),top.tolist(),n,seed
if __name__=="__main__":
    name,secs,TOP=sys.argv[1],float(sys.argv[2]),float(sys.argv[3])/1000
    with ProcessPoolExecutor(7) as ex: D=sorted(ex.map(run,[(name,i,secs,TOP) for i in range(7)]),key=lambda q:q[0][0])
    out=[]
    U,T,base=device(name); half=U["size"][0]/2
    for (k,i),x,n,seed in D[:3]: print(name,round(k,4),n,i,"slide",np.round(x[:6],1).tolist(),"elbows",np.round(x[23:],2).tolist(),flush=True)
    for (k,i),x,n,seed in D:
        x=np.array(x); r=h.axis((0,0,1),-x[3])@h.axis((0,1,0),x[4])@h.axis((1,0,0),x[5]); p=np.array([-half,-.042,.030]); bq=h.q2m(base[1])
        out.append(dict(cost=k,wrist=(p+r@(base[0]-p)+x[:3]/1000).tolist(),hand=h.m2q(r@bq).tolist(),closed=np.c_[x[6:18].reshape(4,3),base[2][:,3]].tolist(),thumb=[h.m2q(h.q2m(base[3][0])@h.axis((1,0,0),x[18])@h.axis((0,1,0),x[19])@h.axis((0,0,1),x[20])).tolist(),x[21],x[22]],elbow=x[23:26].tolist(),back=x[26:29].tolist(),x=x.tolist()))
    json.dump(out,open(f"low_{name}.json","w"))
