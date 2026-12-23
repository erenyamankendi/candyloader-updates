"""Pulse edition. Run after or instead of StudioSound.py, with Python, NumPy and SciPy.

Synthesize from the original score's instruments, never from a previous mix.
All events retain their original length and trigger. No continuous music bed.
"""
import sys
sys.dont_write_bytecode = True
import wave
import numpy as np
from scipy import signal
import StudioSound as base
from StudioSound import RATE, ROOT, ASSETS, N, TAU, Voice, db, filt, noise

DEMO = ROOT / 'Studio' / 'Pulse-Soundcheck.wav'


def sweep(v, start, seconds, power, reverse=False):
    """Air through the brass guide. The moving noise is well below the direct attack."""
    t = np.arange(N(seconds))/RATE
    u = t/seconds
    for i, band in enumerate(([235,960], [700,2200], [1350,4450], [4500,9700])):
        travel = 1-u if reverse else u
        env = np.sin(np.pi*u)**2 * np.exp(-((travel-(.25+.15*i))/.223)**2)
        x = noise(v.rng,len(u),band)*env*(.82,.79,.52,.3)[i]
        v.add(start,x*power,travel*.86-.43)


def rim(v, at, root, level, detune=1.):
    """Modal bank for a short, damped drumhead and its wooden case."""
    for i,(ratio,amp,decay) in enumerate(((1,.71,.041),(1.585,.39,.027),
                                         (2.143,.18,.021),(2.66,.11,.012),
                                         (3.18,.083,.012),(4.51,.053,.008))):
        hz=root*ratio*detune
        v.mode(at+i*.00009,hz,level*amp,decay,(i%2-.5)*.14,
               attack=.00047,bend=.081+.03*i,flex=.004)
    v.touch(at,[690,3430],.16*level,.0027,attack=.00019)
    v.touch(at+.00028,[3770,11100],.067*level,.00185,attack=.00024)


def spring():
    v=Voice(.33,908)
    rim(v,0,181,.66)
    # A dispersive metal coil. High modes cross the spring before low ones.
    for i in range(1,24):
        f=156*i*np.sqrt(1+.00091*i*i)
        start=.0015+.022/(1+.22*i)
        v.mode(start,f,.27/(1+i*.35),.067/(1+.095*i),
               pan=.27*np.sin(i*2.32),attack=.00072,bend=.185,flex=.031)
    for dt,f,a,pan in ((.008,2740,.077,-.24),(.018,1850,.070,.20),(.035,737,.082,.24)):
        v.mode(dt,f,a,.025,pan,bend=-.21,flex=.009)
    # Sine punch with a real second harmonic for laptop speakers.
    v.mode(.002,83,.51,.052,attack=.0011,bend=1.62,flex=.006)
    v.mode(.0022,166,.206,.042,attack=.00097,bend=1.62,flex=.006)
    sweep(v,.01,.172,.098)
    return v.render(-10,1.08)


def pin(i):
    v=Voice(.22,809+i)
    # Same note family as Nocturne. A low tuned knock and a swept glass tine.
    f=(220,246.942,220,277.183)[i]
    pan=(-.12,.155,.1,-.14)[i]
    rim(v,0,f,.77,(1.,.998,1.003,1.)[i])
    v.mode(.00035,f*.5,.341,.021,attack=.00069,bend=1.44,flex=.0028)
    v.mode(.00053,2*f,.14,.027,-pan,bend=.038)
    v.glass(.00064,4*f,.42,.043,pan)
    v.touch(.0011,[6100,10500],.052,.006,-pan)
    v.touch(.0042,[590,2570],.063,.009,pan)
    v.mode(.007,8.015*f,.033,.039,-pan,bend=-.01)
    return v.render(-13.5,1.32)


def impact():
    v=Voice(.49,213)
    rim(v,0,147,.85)
    v.mode(0,58,.67,.073,attack=.0018,bend=2.7,flex=.0067)
    v.mode(0,116,.335,.064,attack=.0011,bend=2.7,flex=.0067)
    v.shell(.001,.041,.134,.09,.81)
    v.touch(.001,[1100,9700],.117,.004,-.16)
    v.touch(.003,[210,1340],.116,.024,.11)
    v.touch(.018,[3800,9300],.053,.016,.21)
    # A single return of the tray, tucked under the original rebound.
    v.mode(.041,298,.23,.015,.18,bend=.12)
    v.touch(.041,[710,2760],.091,.005,-.18)
    sweep(v,.009,.161,.063,True)
    return v.render(-8.5,1.49)


def chord():
    v=Voice(1.17,409)
    # Brushed strings behind the existing three notes. Used only on a positive net.
    for start,hz,side in ((.042,369.994,-.46),(.143,440,.25),(.258,659.255,.41)):
        v.mode(start,hz*.9986,.41,.18,side,attack=.007,bend=.004)
        v.mode(start,hz*1.999,.19,.134,-side,attack=.004,bend=.003)
        v.mode(start+.014,hz*2.004,.158,.138,side,attack=.012,bend=-.001)
        v.touch(start,[3400,11600],.054,.009,side)
    sweep(v,.032,.33,.021)
    return v.render(-12,1.7)


def peak(x):
    return np.max(abs(signal.resample_poly(x,4,1,axis=0)))


def finish(old, layer, proportion, peak_db, width):
    assert old.shape == layer.shape
    x = old*(1-proportion) + layer*proportion
    mid=x.mean(axis=1,keepdims=True)
    # Mid/side cuts only. Center the bass, spread the reflected air.
    side=(x-mid)
    x=mid+width*filt(side,215,'highpass')
    x=filt(x,38,'highpass')
    x=filt(x,12300,'lowpass',3)
    x=np.tanh(.9*x/np.max(abs(x)))
    x[-N(.009):]*=np.linspace(1.,0.,N(.009))[:,None]**2
    x*=10**(peak_db/20)/peak(x)
    return x


def synth():
    a=Voice(.68,335)
    sweep(a,.003,.211,.18)
    rim(a,.176,146.83,.8)
    a.glass(.177,440,.65,.09,.26)
    b=Voice(.13,645)
    rim(b,0,293.665,.61)
    b.touch(.014,[2500,8130],.11,.0017,-.06)
    b.mode(.014,967,.21,.007,.09)
    bank={
        'open':finish(base.opening(),a.render(-10,1.1),.25,-11.8,1.27),
        'click':finish(base.click(),b.render(-14,.71),.27,-15.7,1.14),
        'launch':finish(base.launch(),spring(),.57,-11.3,1.34),
        'land':finish(base.land(),impact(),.49,-9.6,1.34),
        'lift':finish(base.lift(),chord(),.31,-13.6,1.28),
    }
    for i in range(4):
        bank['peg'+str(i+1)]=finish(base.peg(i+1),pin(i),.53,
                                     (-14.6,-15.1,-15.,-14.9)[i],1.39)
    return bank


def pan_web(x,p):
    # Web Audio stereo-in pan, including the one-third-width hard-edge trajectory.
    angle=abs(p)*np.pi*.5
    y=x.copy()
    side=int(p>=0)
    y[:,side]+=x[:,1-side]*np.sin(angle)
    y[:,1-side]*=np.cos(angle)
    return y


def shot(bank,path,index):
    assert len(path)==12 and set(path)<=set("LR")
    y=np.zeros((N(4.20),2))
    def play(at,key,p=0):
        data=pan_web(bank[key],p)
        y[N(at):N(at)+len(data)] += data
    play(0,'launch')
    pos=0
    for i,c in enumerate(path):
        play((i+1)*3/13,'peg'+str(base.CONTACTS[(i+3*index)%12]),pos/36)
        pos+=1 if c=='R' else -1
    play(3,'land',pos/36)
    # With the standard demo stakes, the three central slots have no net win.
    if abs(pos)>2:
        play(3,'lift')
    return y


def demo(bank):
    mix=np.zeros((N(9.12),2))
    for start,x in ((.06,bank['open']),(.54,bank['click']),
                    (.81,shot(bank,'LRRLLRLLRRRL',0)),(4.29,bank['click']),
                    (4.70,shot(bank,'RRLRRRLRRRRL',1))):
        mix[N(start):N(start)+len(x)]+=x
    return mix


def check(bank):
    assert len(bank)==9
    for name,x in bank.items():
        base.stats(name,x)
        assert len(x)<=N(4) and x.shape[1]==2 and np.isfinite(x).all()
        assert db(peak(x)) < -8.9
        assert np.corrcoef(x.T)[0,1]>.57
        assert db(np.std(x.mean(axis=1))/np.std(x))>-1.1
    highest=max(peak(shot(bank,path,index))
                for index in range(4) for path in ('L'*12,'R'*12,'LR'*6,'RRLRRRLRRRRL'))
    print("16 trajectories, max dBTP before game gain",round(db(highest),2))
    assert db(highest)<-4


def main():
    bank=synth()
    check(bank)
    x=demo(bank)
    base.stats('demo',x)
    assert db(peak(x)) < -4
    rng=np.random.default_rng(492)
    for key,y in [*bank.items(),('demo',x)]:
        path=DEMO if key=='demo' else ASSETS/(key+'.wav')
        base.write(path,y,rng)
        with wave.open(str(path),'rb') as w:
            assert w.getparams()[:5]==(2,2,RATE,len(y),'NONE')
            buf=np.frombuffer(w.readframes(len(y)),dtype='<i2').reshape(-1,2)
            assert not buf[[0,-1]].any() and abs(buf.astype('int32')).max()<32767
            assert np.max(abs(buf/32767.-y))<2/32767.


if __name__=='__main__':
    main()
