"""CandyLoader | Midnight Copper
Original 15 s score, tactile effects and stereo mix. No sample libraries.
The intro is four beats, followed by two five-beat phrases at 66 2/3 bpm.
Run after PulseSound.py with NumPy and SciPy. Only Trailer.wav is written.
"""
from pathlib import Path
import numpy as np
from scipy import signal
from scipy.io import wavfile


ROOT = Path(__file__).resolve().parents[1]
SOUNDS = ROOT / "src" / "CandyLoader" / "Studio" / "Sounds"
OUTPUT = ROOT / ".local" / "cinema" / "Trailer.wav"
SR = 48000
N = lambda s: int(round(s*SR))
times = lambda dur: np.arange(N(dur))/SR
TAU = np.pi*2
hz = lambda key: 440*2**((key-69)/12)
db = lambda level: 20*np.log10(np.maximum(1e-10,level))
amp = lambda level: 10**(level/20)
rng = np.random.default_rng(761969)

T = times(15)
def bus():
    return np.zeros((len(T),2))

pad, keys, motif, bass, kit, top, air, foley = [bus() for _ in range(8)]


def filt(x,cut,mode="low",order=2):
    return signal.sosfilt(signal.butter(order,cut,mode,fs=SR,output="sos"),x,axis=0)


def noise(t,band):
    x=filt(rng.normal(size=len(t)+960),band,"bandpass")[960:]
    return x/x.std()


def envelope(t,a,d,hold=0):
    return -np.expm1(-t/a)*np.exp(-np.maximum(0,t-hold)/d)


def plonk(track,at,wave,gain=1.,pan=0):
    k=N(at)
    n=min(len(wave),len(T)-k)
    if wave.ndim==1:
        wave=wave[:,None]
    if np.ndim(pan):
        pan=pan[:n]
    # Center-unity equal-power stereo.
    track[k:k+n]+=gain*wave[:n]*np.sqrt(np.stack((1-pan,1+pan),axis=-1))


def velvet(at,chord,length,gain):
    """An evolving low-pass string bed with two independent analog oscillators on each side."""
    t=times(length+.92)
    for i,note in enumerate(chord):
        for side in [-1,1]:
            q=rng.uniform(0,TAU,4)
            drift=.0018*side+.00175*np.sin(TAU*.46*t+q[2])+.00049*np.sin(TAU*4.62*t+q[3])
            phase=TAU*hz(note)*np.cumsum(1+drift)/SR+q[0]
            trim=(.70+.30*np.sin(TAU*.57*t+q[3]))
            x=np.sin(phase)+.39*np.sin(phase*2+q[1])+.19*trim*np.sin(phase*3)
            for k in (4,5,7,9):
                x+=.64/k*trim**1.6*np.sin(phase*k+q[2])
            env=envelope(t,.24 if at else .42,.273,length)*np.minimum(1,(t[-1]-t)/.097)
            pan=side*.56+.22*np.sin(i+q[3]+t*.62)
            plonk(pad,at,x*env,.18*gain,pan)


def rhodes(at,chord,length,gain,spread=.011):
    """Felt hammer, paired detuned tine and bar, plus transient bell overtone."""
    for i,note in enumerate(chord):
        delay=i*spread+rng.uniform(0,.004)
        t=times(length+.72)
        f=hz(note)*rng.uniform(.99952,1.00048)
        p=TAU*f*(t+.000069*np.sin(TAU*4.91*t+.58*i))
        bright=(.67+.13*gain)*np.exp(-t/.048)+.11*np.exp(-t/.56)
        x=np.sin(p+bright*np.sin(2.004*p))
        x+=.38*np.sin(p*1.004+.31)+.18*np.sin(p*2.003)*np.exp(-t/.317)
        x+=.069*np.sin(3.927*p+.37)*np.exp(-t/.13)+.066*np.sin(6.04*p)*np.exp(-t/.078)
        x+=.126*noise(t,[280,2850])*np.exp(-t/.009)
        x*=envelope(t,.0028,1.23)*np.exp(-np.maximum(0,t-length)/.108)
        x=np.tanh(.925*x)
        x*=.955+.045*np.cos(TAU*4.23*t+.5*i)
        plonk(keys,at+delay,x,.372*gain*(1-i*.055),(-.34,.14,-.11,.29,.36,-.15)[i])


def note(at,key,life,gain,pan,fall=0):
    # A plucked glass-harp phrase with a slow flutter beneath the short, airy attack.
    t=times(life+.51)
    f=hz(key)
    p=TAU*f*(t-.000098*np.sin(TAU*4.86*t)*(-np.expm1(-t/.13))
             -.052*fall*np.expm1(-t/.052))
    x=np.sin(p+.18*np.sin(2*p)*np.exp(-t/.1))
    x+=.31*np.sin(p*2.004)*np.exp(-t/.42)
    x+=.11*np.sin(2.998*p)*np.exp(-t/.135)
    x+=.206*np.sin(p*1.006+.1)*np.exp(-t/.38)
    x+=.084*noise(t,[650,8230])*np.exp(-t/.012)
    x*=envelope(t,.006,.575)*np.exp(-np.maximum(0,t-life)/.069)
    plonk(motif,at,x,gain,pan)


def low(at,key,hold,gain=1.,glide=0):
    """Round finger bass with a short pitch dive, softened fret attack and bridge harmonics."""
    t=times(hold+.23)
    f=hz(key)
    p=TAU*f*(t-.026*(.051+glide)*np.expm1(-t/.026))+.006*np.sin(TAU*4*t)
    env=envelope(t,.004,1.1)*np.exp(-np.maximum(0,t-hold)/.032)
    x=.88*np.sin(p)+.31*np.sin(p*2.001+.03)*np.exp(-t/.41)
    x+=.22*np.sin(p*3.004+.08)*np.exp(-t/.226)+.12*np.sin(p*4.011)*np.exp(-t/.19)
    for k in [5,7,8,10,14,17]:
        x+=.58/k*np.sin(p*k*(1+.000021*k*k)+.4)*np.exp(-t/.058)
    x+=.092*noise(t,[590,2300])*np.exp(-t/.007)
    x=np.tanh(1.31*x)*env
    plonk(bass,at,x,gain)


def kick(at,gain=1.):
    t=times(.425)
    p=TAU*(51*t-93*.023*np.expm1(-t/.023)-411*.0026*np.expm1(-t/.0026))
    x=np.sin(p)+.24*np.sin(2*p)*np.exp(-t/.036)
    x+=.26*noise(t,[680,5200])*np.exp(-t/.0029)
    x=np.tanh(x*1.48)*envelope(t,.00034,.075)
    plonk(kit,at,x,gain)


def rim(at,gain,pan=.03):
    t=times(.352)
    p=TAU*(181*t-.012*94*np.expm1(-t/.012))
    x=np.sin(p)*envelope(t,.00035,.033)*.59
    x+=np.sin(p*2.11)*envelope(t,.00029,.026)*.35
    x+=np.sin(p*4.63)*envelope(t,.00032,.013)*.21
    x+=noise(t,[840,9400])*envelope(t,.00033,.04)*.31
    plonk(kit,at,x,gain,pan)
    for k in range(3):
        x=noise(t,[1290,7850])*envelope(t,.001,.063 if k==2 else .006)
        plonk(kit,at+.006+.007*k,x,.151*gain,(-.29,.31,-.08)[k])


def hat(at,weight,pan,release=.028):
    t=times(min(release*7,.493))
    x=noise(t,[6600,13750])*.64+noise(t,[3700,7800])*.27
    for n in [4337,5521,7130,8531,10977,14291]:
        x+=.19*np.sin(TAU*n*rng.uniform(.995,1.006)*t+rng.random()*TAU)
    x*=envelope(t,.0017,release)
    plonk(top,at,x,weight,pan)


def arc(at,duration,level,direction=1.):
    """A reversed brushed swell leading into the next cut."""
    t=times(duration+.35)
    w=np.minimum(1,t/duration)
    env=w**2*np.exp(-np.maximum(0,t-duration)/.059)
    pan=(1.41*w-.79)*direction
    a=noise(t,[270,1450])*(1.2-w*.69)
    b=noise(t,[1430,6120])*(.2+w*.46)
    c=noise(t,[6730,12500])*(.11+w*.12)
    plonk(air,at,env*(a+b+c),level,pan)
    plonk(air,at,env*noise(t,[1700,9800])*.34,level,-pan)


def dust():
    for side in (-.72,.72):
        bed=.55*noise(T,[135,600])+.25*noise(T,[1250,5430])+.095*noise(T,[6280,12500])
        plonk(air,0,bed*(.38+.19*np.sin(TAU*.272*T+side)),.075,side)
    for _ in range(107):
        t=times(.009)
        d=rng.uniform(.00027,.00121)
        plonk(air,rng.uniform(.02,14.61),noise(t,[1240,7720])*envelope(t,.00007,d),
              rng.uniform(.015,.146),rng.uniform(-.86,.86))


def perform():
    dust()
    for slide in [(.02, .531,.224,1), (1.49,.81,.498,-1), (3.07,.49,.238,1),
                  (6.96,1.106,.445,1),(10.46,.631,.312,-1),(12.115,.683,.477,1)]:
        arc(*slide)

    # Rootless electric-piano voicings leave room for the bass and the game effects.
    bm=(50,57,61,64,66)
    g=(47,54,57,62,66)
    em=(50,55,59,66)
    a=(49,55,59,62,66)
    fm=(52,57,61,68)
    d=(49,54,57,64,66)
    for event in [
        (0,bm,1.7,.92),(1.997,g,1.03,.77),(3.29,bm,1.84,.69),
        (5.13,g,1.16,.62),(6.423,em,.594,.49),(7.06,a,.605,.57),
        (7.893,fm,1.77,.68),(9.645,g,.97,.63),(10.905,d,1.56,.75),
        (12.5,(50,54,59,64,69),1.021,.72)]:
        velvet(*event)
    for event in [
        (.169,bm,1.51,.76,.025),(2.295,g,.7,.93),(3.143,(54,57,62),.14,.34),
        (3.635,bm,1.07,.86),(4.871,(61,64,69),.22,.48),
        (5.434,g,.61,.71),(6.66,em,.37,.64),(7.24,a,.28,.69),
        (7.885,(49,55,58,64),.063,.34),(8.141,fm,.8,.85),
        (9.322,(57,61,64),.26,.49),(9.92,g,.605,.88),
        (10.627,(55,61,64),.16,.49),(11.537,d,.68,.91,.017),
        (12.812,(50,54,59,64,69),.792,.79,.022)]:
        rhodes(*event)
    for event in [
        (.201,78,.43,.33,-.19,-.016),(.664,76,.291,.23,.012),
        (1.208,73,.77,.252,.19), (2.342,71,.42,.298,-.17),
        (2.805,69,.233,.16,.12),
        (4.273,66,.21,.215,-.22), (4.533,69,.37,.23,.22,-.023),
        (5.88,71,.38,.199,-.18), (6.196,69,.182,.19,.13),
        (7.235,64,.271,.161,.21),
        (8.77,69,.236,.191,-.2),(9.006,73,.38,.198,.17,-.018),
        (10.171,71,.34,.193,-.16),(10.595,69,.186,.141,.17),
        (11.556,78,.523,.288,-.117),(12.008,76,.299,.224,.131),
        (12.811,74,.83,.367,-.07,-.012),(12.887,81,.706,.181,.14), (13.078,88,.782,.082,-.277)]:
        note(*event)
    for event in [
        (.089,35,1.11,.63), (2.287,31,.59,.86),(2.997,38,.135,.48),
        (3.606,35,.586,1.),(4.33,35,.114,.49),(4.735,42,.289,.68),
        (5.392,31,.629,.98),(6.219,35,.18,.52),
        (6.636,28,.346,.79),(7.213,33,.33,.91),(7.882,37,.139,.55),
        (8.104,30,.695,.992),(9.264,37,.261,.71),
        (9.902,31,.387,.86),(10.384,33,.254,.78,.092),
        (11.493,38,.683,.88),(12.81,26,.782,.971,.097)]:
        low(*event)
    for at,gain in [(.08,.6),(2.3,.76),(3.6,.94),(4.771,.52),
                    (5.4,.89),(6.141,.42),(7.2,.61),(7.892,.44),
                    (8.1,.953),(9.262,.579),(9.9,.87),(10.37,.55),
                    (11.51,.812),(12.80,.93)]:
        kick(at,gain)
        bass[:] *= (1-.624*gain*np.exp(-np.maximum(0,T-at)/.072)*np.clip((T-at+.006)/.006,0,1))[:,None]
    for at,weight in [(1.834,.19),(2.72,.41),(3.422,.186),(4.524,.65),(5.21,.121),
                      (6.316,.41),(6.987,.176),(7.413,.43),(7.79,.22),
                      (9.026,.654),(9.704,.121),(10.802,.281),(12.395,.22)]:
        rim(at,weight)
    for j in range(46):
        at=2.25+.225*j+.039*(j%2)+rng.uniform(-.007,.007)
        weight=(.341,.19,.651,.278,.35,.25,.734,.18)[j%8]*rng.uniform(.8,1.09)
        if 10.73 < at < 11.48 or 6.44 < at < 6.93:
            continue
        hat(at,weight,-.4 if j%2 else .22,.067 if j%8==6 else .024)
        if j in [5,15,20,25,31,36,40]:
            hat(at+.106,weight*.792,.48,.013)


def plate(x,length,decay,tone,seed):
    rr=np.random.default_rng(seed)
    t=times(length)
    ir=rr.normal(size=(len(t),2))*envelope(t,.036,decay)[:,None]
    ir=filt(ir,tone,"bandpass")
    ir*=np.minimum(1,(t[-1]-t)/.105)[:,None]
    ir/=np.sqrt(np.sum(ir*ir,axis=0))
    ir=np.pad(ir,((N(.016),0),(0,0)))
    return signal.fftconvolve(x,ir,axes=0)[:len(T)]


def tape(x):
    y=np.zeros_like(x)
    for i in range(1,5):
        offset=N(.3375*i)
        sample=x[:-offset,::-1] if i%2 else x[:-offset]
        y[offset:]+=filt(sample,[290,4760/i**.26],"bandpass")*(.306*.505**(i-1))
    return y


def cue(at,name,gain,pan=0.):
    rate,x=wavfile.read(SOUNDS/(name+".wav"))
    assert rate==SR and x.dtype==np.int16
    plonk(foley,at,x.astype("float64")/32768.,gain,pan)


def mix():
    cue(.36,"open",.856)
    cue(2.14,"open",.643,-.095)
    duck=np.ones(len(T))
    for j,(start,path) in enumerate([(3.60,"LRRLLRLLRRRL"),(8.10,"RRLRRRLRRRRL")]):
        cue(start-.5,"click",1.59,.04)
        cue(start,"launch",1.354)
        pos=0
        variants=[1,2,4,3,2,1,4,2,3,1,2,4]
        for i,step in enumerate(path):
            at=start+(i+1)*3/13
            voice=variants[(i+3*j)%12]
            cue(at,"peg"+str(voice),1.598*(1.,.978,.921,.952)[voice-1],pos/18)
            pos+=1 if step=="R" else -1
            duck*=1-.158*np.exp(-np.maximum(0,T-at)/.066)*np.clip((T-at+.017)/.017,0,1)
        cue(start+3,"land",1.138,pos/23)
        if j:
            cue(start+3,"lift",1.587)
        for spot in (start-.50,start,start+3):
            duck*=1-.34*np.exp(-np.maximum(0,T-spot)/.154)*np.clip((T-spot+.021)/.021,0,1)

    bed=filt(pad,[174,3090],"bandpass")*.075
    harp=motif*.243+keys*.226
    verb=plate(harp+.37*bed,1.987,.369,[318,5600],38)
    harmony=harp+bed+.391*verb+tape(motif*.354+keys*.111)
    drums=filt(kit,42,'high')*.203+top*.063
    beats=drums+.141*plate(drums,.56,.076,[367,7100],197)
    music=beats+filt(bass,32,'high')*.213+harmony+air*.107
    music*=duck[:,None]
    out=music+foley+.165*plate(foley,.785,.104,[375,7100],197)
    out=filt(out,[29,17600],"bandpass")
    out=np.tanh(out*1.48)
    out*=np.sin(np.minimum(1,T/.056)*np.pi/2)[:,None]**2
    out*=np.sin(np.clip((14.977-T)/1.11,0,1)*np.pi/2)[:,None]**2
    peak=np.max(abs(signal.resample_poly(out,4,1,axis=0)))
    out*=amp(-1.68)/peak
    print("premaster music, effects RMS",db(np.std(music)),db(np.std(foley)))
    print("dBTP / RMS / correlation",db(np.max(abs(signal.resample_poly(out,4,1,axis=0)))),db(np.std(out)),np.corrcoef(out.T)[0,1])
    OUTPUT.parent.mkdir(exist_ok=True,parents=True)
    pcm=np.rint(out*32767+rng.random(out.shape)-rng.random(out.shape))
    pcm[:8]=pcm[-N(.023):]=0
    assert np.max(abs(pcm))<32767
    wavfile.write(OUTPUT,SR,pcm.astype("<i2"))


if __name__=="__main__":
    perform()
    mix()

