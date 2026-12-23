"""Still in the Stands — original 16-bar cue. All instruments and spaces synthesized here."""
from pathlib import Path
import wave, numpy as np
from scipy.signal import butter, sosfilt, fftconvolve
from scipy.io import wavfile

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'src/CandyLoader/Studio/Music/Orbit.wav'
OUT.parent.mkdir(parents=True,exist_ok=True)
tmp=ROOT/'.local/orbit-score'
tmp.mkdir(parents=True,exist_ok=True)
sr=48000
N=48*sr
rng=np.random.default_rng(557132)
pi=np.pi
tau=pi*2
def tsec(d):return np.arange(round(d*sr))/sr
def hz(n):return 440*2**((n-69)/12)
def rms(x):return np.mean(x*x)**.5
def filt(x,f,kind='band',order=2):
    return sosfilt(butter(order,f,btype=kind,fs=sr,output='sos'),x,axis=0)
def air(t,low,high):
    v=filt(rng.standard_normal(t.size),[low,high]);return v/(rms(v)+1e-12)
def env(t,a,r):return np.minimum(1,np.minimum(t/a,np.maximum(0,(t[-1]-t)/r)))**2*(3-2*np.minimum(1,np.minimum(t/a,np.maximum(0,(t[-1]-t)/r))))
def stem():return np.zeros((N,2))
def put(bus,start,sig,pan=0):
    i=round(start*sr)%N
    for ch,amp in enumerate([np.sqrt(.5*(1-pan)),np.sqrt(.5*(1+pan))]):
        hits=sig*amp; length=min(len(hits),N-i)
        bus[i:i+length,ch]+=hits[:length]
        if length<len(hits):bus[:len(hits)-length,ch]+=hits[length:]
def level(track,db):return track*(10**(db/20)/rms(track))
def ring_filter(bus,band,mode='band',n=2):
    return filt(np.concatenate((bus[-sr:],bus)),band,mode,n)[sr:]
def save(path,x):
    with wave.open(str(path),'wb') as f:
        f.setparams((2,2,sr,0,'NONE','not compressed'))
        f.writeframes(np.rint(np.clip(x,-.999,.999)*32767).astype('<i2').tobytes())

# D add9, moving bass under a held high A. The peg and award bells live in the same mode.
chords=[
 (38,[57,62,64,66]), (37,[57,61,64,69]), (35,[54,59,62,66]), (31,[55,59,62,69]),
 (38,[57,62,66,69]), (33,[57,59,64,69]), (35,[54,59,62,66]), (31,[55,59,62,66]),
 (28,[55,59,62,66]), (30,[54,57,61,64]), (31,[55,59,62,69]), (33,[57,62,64,71]),
 (35,[54,59,62,69]), (30,[57,61,64,66]), (31,[55,59,62,66]), (33,[57,59,62,64])]
wash=stem(); bass=stem(); keys=stem(); motion=stem(); kit=stem(); airbed=stem()
for i,(root,voices) in enumerate(chords):
    st=i*3
    t=tsec(3.86)
    # The contrabass has both a pluck and a slowly settling bow.
    w=tau*hz(root)*(t+.00041*(1-np.exp(-t*9)))
    sub=(np.sin(w)+.245*np.sin(w*2+.07)+.118*np.sin(w*3-.26)+.061*np.sin(w*4+.33))
    put(bass,st-.24,sub*env(t,.38,.88)*(.7+.32*np.exp(-t*.8)))
    t=tsec(5.32)
    for j,key in enumerate(voices):
        # Separate stands, slow bow-pressure modulation and independent pitch wander.
        for side in [-1,1]:
            f=hz(key-12 if j==0 else key)*2**((side*3.7+rng.uniform(-2.2,2.2))/1200)
            phase=tau*f*t+rng.uniform(0,tau)+.13*np.sin(t*4.2+j)+.038*np.sin(tau*4.4*t+side)
            spectral=np.sin(phase)+.22*np.sin(2*phase+.48)+.085*np.sin(3*phase-.4)+.047*np.sin(5*phase)
            body=env(t,1.21,2.14)*(.85+.11*np.sin(t*4.9+st+side+j))
            put(wash,st-.88+.041*j,body*spectral*(1-.076*j),side*(.43+.13*j))
    # Nearly inaudible breaths in the galleries, blended low mechanical drone.
    for p in [-.84,.84]:
        t=tsec(5.72)
        wind=.68*air(t,150,570)+.48*air(t,620,1380)+.058*air(t,1600,5900)
        swell=(.68+.21*np.cos(t*1.4+i)+.06*np.sin(t*6.3-p))
        put(airbed,st-1.4,wind*env(t,2.,2.2)*swell,p)
        for v in range(6):
            q=hz(voices[v%4]-12)*rng.uniform(.975,1.032)
            ph=tau*q*t+.83*np.sin(t*4.0+v)+.33*np.sin(t*7.9+p)
            vox=np.sin(ph*2)+.54*np.sin(ph*3)+.33*np.sin(ph*4)+.13*np.sin(ph*6)
            put(airbed,st-1.4+rng.uniform(-.3,.3),.14*vox*env(t,2.45,2.45),p)
    # Footfalls and a distant double pulse, with rests in the final four bars.
    if i not in [3,7,13,15]:
        for off,vel in [(0,.85),(.315,.46),(1.50,.63)]:
            t=tsec(.64)
            th=tau*(55*t+1.48*(1-np.exp(-t*32)))
            put(kit,st+off,vel*np.sin(th)*np.exp(-t*8.6)*env(t,.008,.13))
    for beat in range(8):
        if i in [3,7,14,15] and beat>2:continue
        t=tsec(.16)
        body=air(t,1800,4900)*np.exp(-t*142)+.12*np.sin(tau*1225*t)*np.exp(-t*60)
        put(kit,st+beat*.375+rng.uniform(-.004,.004),body*env(t,.001,.04)*(.052 if beat%2 else .029),(-1)**beat*.37)
    for step in range(8):
        if i<4 and step not in (2,5,7):continue
        if i>=12 and step not in (0,3,6):continue
        k=voices[[0,2,1,3,2,0,3,2][step]]
        t=tsec(1.21);ph=tau*hz(k)*t
        pluck=(np.sin(ph)+.38*np.sin(2*ph+.94*np.exp(-t*12))+.12*np.sin(ph*3))*env(t,.032,.25)
        put(motion,st+step*.375+.011*(step%2),pluck*np.exp(-t*4)*(.76+.28*(step%3==0)),.55*np.sin(step*5+i*.9))

# A close, double-strung felt instrument, key body and quiet damper noise.
def piano(note,st,vel=1):
    t=tsec(5.45);freq=hz(note)
    for side in (-1,1):
        base=freq*(1+side*.00085)
        phase=tau*base*(t+.00012*(1-np.exp(-26*t)))
        sig=np.zeros_like(t)
        for h,amp in enumerate([1,.51,.148,.089,.046,.023,.015,.009],start=1):
            p=phase*h*np.sqrt(1+.000135*h*h)+.17*h
            sig+=amp*np.sin(p)*np.exp(-t*(.65+.25*h+.036*h*h)*(freq/480)**.3)
        put(keys,st+.0027*side,sig*env(t,.009,.52)*vel,side*.35+(note-71)*.017)
    t=tsec(.27)
    put(keys,st-.004,air(t,410,2380)*np.exp(-t*61)*vel*.09*env(t,.003,.1))
# A reversible two-note question; the high E comes into focus once every four bars.
for bar,phrase in enumerate([
 [(0,69,.91),(1.5,76,.7),(2.5,74,.64)],[(.5,73,.55),(3,69,.58)],
 [(0,66,.72),(1.5,71,.72),(2.5,74,.85)],[(1,69,.78)],
 [(0,66,.75),(1.5,69,.88),(2.5,76,.78)],[(0,71,.72),(2.5,69,.5)],
 [(.5,66,.61),(1.5,62,.55),(3,66,.57)],[(1,64,.72)],
 [(0,67,.77),(1.5,71,.88),(2.5,76,.82)],[(0,78,.81),(2,76,.76),(3,73,.48)],
 [(0,74,.86),(1.5,81,.82),(3,78,.68)],[(0,76,.79),(1.5,74,.67),(3.5,69,.48)],
 [(0,71,.84),(2.5,69,.67)],[(1,66,.73),(3,64,.49)],
 [(0,62,.55),(2,69,.65),(2.5,71,.49)],[(.5,64,.65),(2,61,.48)]]):
    for beat,n,v in phrase:piano(n,bar*3+beat*.75+rng.uniform(-.009,.011),v)
    if bar%4 in (0,2):piano(chords[bar][1][1],bar*3+.027,.38)

def hall(x):
    # Reflections arrive from a standing-room balcony, then a diffuse three-second tail.
    t=tsec(3.54);out=stem()
    for ch in range(2):
        ir=air(t,160,5450)*np.exp(-t*2.13)*env(t,.082,.43)
        ir[:1040]=0;ir/=np.linalg.norm(ir)
        for k,d in enumerate([.024,.042,.069,.093,.152,.203]):
            ir[round((d+rng.uniform(-.006,.006))*sr)]+=.34*(-1)**(k+ch)*(.82**k)
        y=fftconvolve(x[:,ch]*.86+x[:,1-ch]*.25,ir)
        out[:,ch]=y[:N];out[:len(y)-N,ch]+=y[N:]
    return out
wash=level(ring_filter(wash,2900,'low'),-23.2)
bass=level(bass,-24.4);keys=level(keys,-24.3);motion=level(motion,-30.5)
kit=level(kit,-29.2);airbed=level(airbed,-39.8)
room=level(hall(wash*.28+keys+motion*.81),-26.9)
echo=np.roll(keys[:,::-1],round(.5625*sr),axis=0)*.19+np.roll(keys,round(1.125*sr),axis=0)*.086
mix=ring_filter(wash+bass+keys+motion+room+kit+airbed+echo,27,'high')
mix=ring_filter(mix,11500,'low')
mix=level(mix,-20.5)
mix=.8*np.tanh(mix/.8)
mix+=rng.triangular(-1,0,1,size=mix.shape)/65536
save(OUT,mix)
save(tmp/'sample.wav',mix[:sr*9])
print('Orbit 48s',OUT.stat().st_size,'bytes. rms dB / peak dB / loop delta / L-R corr',
      20*np.log10(rms(mix)),20*np.log10(abs(mix).max()),max(abs(mix[0]-mix[-1])),np.corrcoef(mix.T)[0,1])
assert OUT.stat().st_size==44+N*4 and max(abs(mix[0]-mix[-1]))<.024
