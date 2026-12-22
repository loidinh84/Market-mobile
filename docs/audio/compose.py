"""Market mobile | Original procedural score & sound effects.
Run python compose.py [output_directory]. No sound files are read.
Python 3.13 / numpy 2.5.5 / scipy 1.18.1 / soundfile 0.14.0.
"""
import sys
from pathlib import Path
import numpy as np
from scipy.signal import butter, sosfilt
import soundfile as sf

ROOT = Path(sys.argv[1] if len(sys.argv)>1 else "audio")
for folder in ["music","sfx"]: (ROOT/folder).mkdir(parents=True,exist_ok=True)
R = 32000
rng = np.random.default_rng(361205)
tau = 2*np.pi
def time(d): return np.arange(round(d*R))/R
def noise(t,l,h):
    x=sosfilt(butter(2,[l,h],btype="bandpass",fs=R,output="sos"),rng.standard_normal(t.size))
    return x/(x.std()+1e-9)*.35
def env(t,a=.003,dec=4,rel=.06):
    return (1-np.exp(-t/a))*np.exp(-dec*t)*np.clip((t[-1]-t)/rel,0,1)
def sweep(d,f,g,k,dec=7):
    t=time(d)
    return np.sin(tau*(g*t+(f-g)*(1-np.exp(-k*t))/k))*env(t,.001,dec,.035)
def air(d,l,h,peak=.32):
    t=time(d)
    return noise(t,l,h)*np.interp(t/d,[0,peak,1],[0,1,0])**1.6
def bell(f,d=.5,ratios=(1,2.71,4.14),dec=7):
    t=time(d)
    return sum(.48**i*np.sin(tau*f*r*t)*env(t,.0015,dec*(1+i*.55)) for i,r in enumerate(ratios) if f*r<15000)
def drum(f=88):
    return mix((0,sweep(.38,f*2.7,f,53,11)),(0,.32*bell(f*1.64,.22,(1,1.32,2.4),20)),(0,.39*air(.055,440,3100,.06)))
def mix(*events):
    x=np.zeros(max(round(s*R)+len(y) for s,y in events))
    for s,y in events:
        n=round(s*R)
        x[n:n+len(y)]+=y
    return x
def pitch(n): return 440*2**((n-69)/12)
def voice(kind,n,d):
    f=pitch(n)
    t=time(d)
    p=tau*f*t
    if kind=="wood": return bell(f,d,(1,3.01,4.2),9)+.24*air(d,700,2000,.04)*np.exp(-t*35)
    if kind=="pluck":
        q=p+.0009*tau*f*(1-np.exp(-t*105))+.025*np.sin(tau*5*t)
        return (np.sin(q)+.43*np.sin(2.004*q)*np.exp(-t*3)+.27*np.sin(3.008*q)*np.exp(-t*7)+.14*np.sin(5.04*q)*np.exp(-t*12)+.15*noise(t,1800,6200)*np.exp(-t*55))*env(t,.0018,4.3)
    if kind=="bass":
        return (np.sin(p)+.52*np.sin(p*2)+.19*np.sin(p*3)+.1*np.sin(p*4))*env(t,.006,3.7)
    if kind=="flute":
        q=p+.0024*tau*f*np.exp(-t*34)+.16*np.sin(tau*5.3*t)*np.minimum(1,t*4)
        return (np.sin(q)+.24*np.sin(q*2)+.064*np.sin(q*3)+.08*noise(t,1100,4200))*env(t,.032,.63,.103)
    return (np.sin(.998*p)+np.sin(1.002*p)+.27*np.sin(2*p))*.48*env(t,.18,.42,.36)

# Each phrase spans two bars. (eighth-note offset, scale degree, duration in eighths).
A=[(0,2,2),(3,4,1),(4,5,2),(6,4,1),(8,2,3),(12,1,1),(13,0,2)]
B=[(1,1,1),(2,2,1),(4,4,2),(7,5,1),(8,6,3),(11,5,1),(12,4,3)]
C=[(0,7,3),(3,6,1),(5,5,2),(8,4,1),(9,2,2),(12,4,2),(15,2,1)]
D=[(0,1,2),(2,2,1),(4,1,2),(7,-1,1),(8,0,5)]
E=[(0,5,2),(2,4,1),(3,2,1),(6,4,2),(8,1,2),(11,2,1),(12,4,2)]
F=[(0,2,1),(2,0,1),(3,1,1),(4,2,2),(7,4,1),(10,5,2),(13,4,1),(14,2,1)]
G=[(1,4,2),(4,6,2),(6,7,1),(8,6,2),(10,4,1),(11,5,1),(12,4,3)]
H=[(0,2,1),(1,1,1),(3,0,2),(6,-1,1),(8,0,3),(12,0,1),(14,1,1)]
I=[(0,0,3),(4,2,3),(8,4,4),(13,5,2)]
J=[(0,6,3),(4,5,1),(5,4,2),(8,2,5)]
K=[(0,4,1),(3,4,1),(4,5,2),(7,6,1),(8,7,2),(11,6,1),(12,5,2),(14,4,1)]
L=[(0,1,2),(3,2,2),(6,4,2),(8,2,1),(9,1,1),(10,0,4)]
def score(name,bpm,tonic,degree,chords,phrases):
    battle=name=="battle"
    prep=name=="prep"
    calm=name=="summary"
    beat=60/bpm
    length=round(len(phrases)*8*beat*R)
    x=np.zeros((length,2))
    def note(b,y,amp,pan=0):
        j=round((b*beat+rng.uniform(-.006,.006))*R)%length
        v=y[:,None]*amp*np.sqrt([1-pan,1+pan])
        m=min(len(y),length-j)
        x[j:j+m]+=v[:m]
        x[:len(y)-m]+=v[m:]
    def key(i): return tonic+degree[i%5]+12*(i//5)
    def play(b,kind,n,d,v,pan):
        note(b,voice(kind,n,d*beat),v*rng.uniform(.89,1.07),pan)
    for i,phrase in enumerate(phrases):
        b=i*8
        section=i//4
        lead="flute" if (section%2==1 or calm) else "pluck"
        if phrase:
            for j,(s,n,d) in enumerate(phrase):
                pos=b+s/2+(.038 if s%2 and not battle else 0)
                if j==2 and i%3==1:
                    play(pos-.15,"pluck",key(n-1),.20,.155,-.18)
                play(pos,lead,key(n),d*.49+(.36 if lead=="pluck" else .035),.275 if lead=="flute" else .46,-.09)
                if (i%4==2 or battle and section==4) and d>=2:
                    play(pos+.04,"wood",key(n)-12,.85,.20,.31)
        for bar in range(2):
            start=b+bar*4
            root,third,fifth=chords[(i*2+bar)%len(chords)]
            chord=[tonic-12+q for q in (root,third,fifth)]
            for p,k in enumerate(chord):
                if not battle or section%2 or i%4==3:
                    play(start,"pad",k,4.47,.095,[-.42,.08,.46][p])
            for j,off in enumerate([0,1.5,2,3.5] if battle else [0,2.5] if calm else [0,1.75,3]):
                play(start+off,"bass",chord[2 if j==1 else 0]-12,1.35 if j==0 else .83,.37 if j==0 else .27,0)
            for j,off in enumerate([.5,1,1.5,2.5,3,3.5] if battle or prep else [.5,1.5,2,3.5]):
                if calm and j==1: continue
                idx=([1,2,0,2,1,2] if bar else [2,1,2,0,1,2])[j]
                play(start+off,"wood" if section%2==0 else "pluck",chord[idx]+(12 if j==3 else 0),.86,.15 if j%2 else .18,(-1)**j*.41)
            if not calm or i>=2:
                for offset in ([0,1.5,2,2.75] if battle else [0,2.5]):
                    note(start+offset,drum(87 if offset==0 else 113),.48 if offset==0 else .31)
                for off in [1,3]:
                    note(start+off,air(.16,850,4800,.05)+.58*bell(354,.16,(1,1.59),24),.32 if battle else .18,-.23)
                for j in range(8):
                    note(start+j*.5,air(.088,4700,10000,.19),(.14 if j%2 else .065)*(.7 if calm else 1),.32)
            if i%4==3 and bar and not calm:
                for j in range(4):
                    note(start+3+j*.25,drum(205-28*j),.18+.05*j,.16)
                note(start+3.12,air(1.16,2800,8900,.78),.15)
    # Circular echoes keep the release of the last bar audible at the loop seam.
    dry=x.copy()
    for dt,g in [(.023,.065),(.047,.05),(.081,.043),(beat*.75,.126),(beat*1.5,.057)]:
        x+=np.roll(dry[:,::-1],round(R*dt),axis=0)*g
    x=np.tanh(x*.163/np.std(x))*.94
    with sf.SoundFile(ROOT/"music"/(name+".ogg"),"w",R,2,format="OGG",subtype="VORBIS",compression_level=.48) as dest:
        for j in range(0,len(x),2048): dest.write(x[j:j+2048])
    print(name,len(x)/R,flush=True)
maj=[0,2,4,7,9]
minor=[0,3,5,7,10]
a=(0,4,7); b=(-3,0,4); c=(-5,-1,2); d=(-7,-3,0); e=(2,5,9)
m=(0,3,7); h=(-4,0,3); k=(-2,2,5); u=(-5,-2,2); w=(3,7,10)
score("lobby",100,62,maj,[a,a,b,b,d,a,c,a,b,d,a,c,d,b,c,a],[A,B,C,D,I,J,G,L,A,E,C,L,None,B,G,D])
score("prep",112,62,minor,[m,h,w,k,m,u,h,m],[F,None,E,H,I,J,K,L,F,E,G,H])
score("battle",136,62,minor,[m,m,h,k,w,k,u,m,h,k,w,m,h,u,k,m],[F,E,K,H,I,J,G,L,None,F,E,H,K,G,C,L,F,K,E,H])
score("summary",84,62,maj,[d,a,b,c,d,b,c,a],[I,J,None,D,A,B,J,L])

# Non-looping cues. Voices are synthesized from scratch at the same sample rate.
def fx(name,x,peak=.64):
    x=x-x.mean()
    x[:16]*=np.linspace(0,1,16)
    x[-192:]*=np.linspace(1,0,192)
    x=np.tanh(x*1.35/np.max(np.abs(x)))*peak
    sf.write(ROOT/"sfx"/(name+".wav"),x,R,subtype="PCM_16")
def chime(notes,gap=.09,d=.46):
    return mix(*[(i*gap,bell(pitch(n),d,(1,2.005,3.001),3/d)) for i,n in enumerate(notes)])
def drops(n,d,f):
    return mix(*[(rng.uniform(0,d),rng.uniform(.25,.85)*sweep(.075,f*rng.uniform(.55,1.5),f*.45,67,52)) for _ in range(n)])
def crackle(n,d,l,h):
    return mix(*[(rng.uniform(0,d),air(rng.uniform(.023,.069),l,h,.07)) for _ in range(n)])
fx("ui_click",mix((0,air(.028,900,4800,.08)),(0,sweep(.079,1030,520,85,46)),(.011,.37*bell(1090,.06,(1,1.5),48))))
fx("error",mix((0,sweep(.12,308,206,25,17)),(.102,sweep(.16,244,152,29,15))))
fx("message",chime([76,81],.083,.29))
fx("tick",mix((0,air(.044,1100,3800)),(0,bell(781,.13,(1,1.51),32))))
fx("ready",chime([69,74],.064,.26))
fx("match",mix((0,drum()),(0,chime([62,69,74,81],.116,.69)),(.37,.34*air(.62,2200,8100,.05))))
fx("start",mix((0,drum(117)),(.16,.74*drum(141)),(.31,drum(87)),(.29,.54*bell(294,1.35,(1,1.497,2.13,3.57),2.6))))
fx("urgent",mix(*[(i*.145,drum(f)) for i,f in enumerate([157,157,186,197,93])],(.52,.5*air(.64,500,8500,.12))))
fx("spawn",mix((0,.48*air(.22,380,3000)),(.031,sweep(.23,235,675,17,12)),(.076,.58*drum(168))))
fx("hit",mix((0,.88*air(.083,500,4200,.086)),(.004,sweep(.145,337,93,43,24)),(.006,.36*bell(245,.081,(1,1.67),36))))
fx("slash",mix((0,air(.226,730,6300,.47)),(.078,.44*sweep(.109,965,137,20,21))))
fx("throw",mix((0,air(.193,300,1800,.45)),(.008,.27*sweep(.16,830,256,9,11))))
fx("flower",mix((0,crackle(12,.133,2100,7400)),(.02,.46*chime([83,88],.05,.21))))
fx("rustle",mix((0,crackle(20,.26,1400,6700)),(0,air(.29,470,2600))))
fx("ice",mix((0,crackle(11,.103,2300,7900)),(0,.68*chime([90,97,93],.027,.29))))
fx("freeze",mix((0,air(.36,600,7700,.26)),(.051,crackle(25,.28,2800,9800)),(.07,chime([81,88,95,100],.057,.62))))
fx("splat",mix((0,.83*air(.167,480,2900,.09)),(0,drops(17,.112,630)),(0,drum(128))))
fx("burst",mix((0,drum(69)),(0,air(.386,120,3900,.057)),(.062,crackle(19,.2,410,3400)),(.014,.58*sweep(.45,154,61,14,8))))
fx("alarm",mix((0,drum(98)),(0,bell(368,.49,(1,1.34,1.78),7)),(.23,bell(308,.64,(1,1.34,1.78),6))))
fx("base_hit",mix((0,drum(76)),(.014,crackle(9,.089,320,1550))))
fx("flag",chime([62,66,69,74],.078,.47))
fx("lost",chime([69,65,62],.126,.39))
fx("cash",mix((0,bell(1250,.19,(1,1.52),21)),(.051,bell(1667,.26,(1,1.52),17))))
fx("shop",mix((0,crackle(6,.089,1700,7300)),(0,chime([74,81,86],.081,.405))))
fx("upgrade",mix((0,air(.3,360,4100,.8)),(.04,chime([62,69,74,78],.089,.53)),(.302,.6*drum(144))))
fx("shield",mix((0,drum(162)),(0,bell(494,.65,(1,1.33,2.43,3.8),6))))
fx("heal",mix((0,drops(10,.24,1174)),(.067,chime([74,78,81,86],.092,.38))))
fx("boost",mix((0,air(.48,500,4700,.71)),(.05,.48*sweep(.44,269,1254,2.9,3)),(.28,chime([69,76],.075,.28))))
fx("chest",mix((0,air(.94,500,7000,.86)),(0,crackle(22,.62,430,3000)),(.062,.3*sweep(.76,91,745,1.14,1)),(.71,drum(108))))
fx("flip",mix((0,air(.14,670,6500,.42)),(.083,.43*bell(754,.12,(1,1.8),26))))
fx("reward",mix((0,chime([74,78,81,86],.096,.61)),(.31,.45*chime([93,90,86],.069,.47))))
def fanfare(name,notes,chord):
    layers=[]
    for s,n,d in notes:
        layers.extend([(s,voice("flute",n,d)),(s,voice("pluck",n-12,d+.17)),(s,.55*drum(116))])
    end=notes[-1][0]
    for n in chord:
        layers.extend([(end,.72*voice("pad",n,1.5)),(end,.46*bell(pitch(n+12),1.19,(1,2,3),3.4))])
    layers.extend([(end,.78*drum(77)),(end,.44*air(1.06,1500,8300,.05))])
    fx(name,mix(*layers),.79)
fanfare("unlock",[(0,69,.12),(.14,74,.125),(.28,81,.14),(.44,78,.14),(.62,86,.67)],[50,57,66,74])
fanfare("victory",[(0,62,.15),(.17,69,.1),(.285,74,.23),(.56,78,.12),(.71,76,.12),(.89,81,.3),(1.23,86,.88)],[50,57,66,74])
fanfare("defeat",[(0,74,.32),(.37,69,.22),(.64,65,.32),(1.04,62,.88)],[50,57,65,69])
fanfare("draw",[(0,69,.25),(.28,76,.19),(.54,74,.73)],[50,57,64,69])
fx("poof",mix((0,air(.25,220,2300,.12)),(.03,.48*sweep(.245,415,114,17,10)),(.064,.42*drops(5,.12,470))))
fx("drawer",mix((0,air(.155,630,3600,.59)),(.094,.58*bell(418,.096,(1,1.67),24))))
fx("pause",mix((0,bell(659,.22,(1,2.004),15)),(.097,bell(494,.27,(1,2.004),13))))

