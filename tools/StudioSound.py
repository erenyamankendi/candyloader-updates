"""Generate CandyLoader's original mechanical / tuned glass sound set.
Run locally with Python, NumPy and SciPy. No recording, network or game assets.
All times are seconds, decay constants are amplitude e-folding times.
"""
from pathlib import Path
import wave
import numpy as np
from scipy import signal

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "src" / "CandyLoader" / "Studio" / "Sounds"
DEMO = ROOT / "Studio" / "CandyLoader-Soundcheck.wav"
RATE = 48_000
N = lambda s: round(RATE*s)
TAU = 2*np.pi
CONTACTS = [1, 2, 4, 3, 2, 1, 4, 2, 3, 1, 2, 4]


def db(amp):
    return 20*np.log10(np.maximum(1e-12, amp))


def filt(x, cutoff, kind, order=2):
    sos = signal.butter(order, cutoff, kind, output="sos", fs=RATE)
    return signal.sosfilt(sos, x, axis=0)


def noise(rng, n, band):
    x = filt(rng.normal(size=n+800), band, "bandpass")[800:]
    return x / np.std(x)


def room():
    """Correlated early reflections and two decorrelated velvet tails."""
    rng = np.random.default_rng(483)
    t = np.arange(N(.29))/RATE
    ir = np.zeros((len(t), 2))
    for dt, level, delta in ((4.1,.086,1.5), (9.3,-.080,-1.8), (14.9,.066,.9),
                              (19.8,.058,-3.1), (25.3,-.044,2.2), (34.8,.029,-1.2)):
        ir[N(dt/1000),0] = level
        ir[N((dt+delta)/1000),1] = level*.95
    for i in range(2):
        late = noise(rng, len(t), [380, 6800]) * np.exp(-t/.042)
        late *= (1-np.exp(-np.maximum(t-.009,0)/.012))
        ir[:,i] += .118*late/np.linalg.norm(late)
    return filt(ir, 8600, "lowpass")


IR = room()


class Voice:
    def __init__(self, duration, seed):
        self.rng = np.random.default_rng(seed)
        self.y = np.zeros((N(duration), 2))

    def add(self, start, x, pan=0.):
        i = N(start)
        end = min(len(x), len(self.y)-i)
        if end <= 0:
            return
        p = np.asarray(pan)
        if p.ndim:
            p = p[:end]
        self.y[i:i+end,0] += x[:end]*np.sqrt(1-p)
        self.y[i:i+end,1] += x[:end]*np.sqrt(1+p)

    def mode(self, start, hz, gain, decay, pan=0., attack=.00036, bend=.012, flex=.004):
        t = np.arange(min(len(self.y)-N(start), N(8*decay)))/RATE
        phase = TAU*hz*(t-bend*flex*np.expm1(-t/flex))
        env = -np.expm1(-t/attack)*np.exp(-t/decay)
        self.add(start, np.sin(phase)*env*gain, pan)

    def touch(self, start, band, gain, decay, pan=0., attack=.00015):
        t = np.arange(min(len(self.y)-N(start), N(8*decay)))/RATE
        env = -np.expm1(-t/attack)*np.exp(-t/decay)
        self.add(start, noise(self.rng,len(t),band)*env*gain, pan)

    def shell(self, start, duration, level, pan, tune=1.):
        # Distributed vibration in the chute, including a close pair of beating modes.
        for i, root in enumerate([312, 479, 624, 806, 990, 1367, 1580, 1894, 1904, 2142, 2786, 3270, 3794, 5055, 6173]):
            freq = tune*root*self.rng.uniform(.993,1.007)
            t = np.arange(min(len(self.y)-N(start),N(6*duration)))/RATE
            decay = duration*self.rng.uniform(.48,1.16)/(1+freq/2700)
            env = -np.expm1(-t/.0003)*np.exp(-t/decay)
            amp = level*self.rng.uniform(.45,1.)/(1+freq/7500)
            vpan = pan+self.rng.uniform(-.21,.21)
            self.add(start,np.sin(TAU*freq*t+self.rng.uniform(-2,2))*env*amp,vpan)

    def glass(self, start, root, level, time, pan=0.):
        # Body, rim and much shorter, inharmonic high modes. No oscillator loops.
        for ratio, gain, tail, delay, spread in (
            (1.,.48,1.,.00015,-.025), (2.006,.29,.83,0.,.04),
            (2.789,.098,.49,.00023,.07), (3.977,.092,.41,.0004,-.065),
            (5.424,.058,.28,.0001,.035), (7.193,.031,.21,0.,-.09)):
            hz = root*ratio*self.rng.uniform(.998,1.002)
            self.mode(start+delay,hz,gain*level,tail*time,pan+spread,
                      attack=.00048,bend=self.rng.uniform(.006,.022))

    def render(self, peak_db, wet=1.):
        x = filt(self.y, 44, "highpass")
        x = .97*np.tanh(1.05*x/max(.001,np.max(abs(x))))
        # A subtly diffused room response. Mix direct sound before mono fold-down.
        mid = np.mean(x,axis=1)
        x += wet*signal.fftconvolve(mid[:,None], IR, axes=0)[:len(x)]
        x = filt(x, 13200, "lowpass", 3)
        x[:N(.00024)] *= np.linspace(0,1,N(.00024))[:,None]
        n = min(N(.029),len(x)//4)
        x[-n:] *= np.cos(np.linspace(0,np.pi/2,n))[:,None]**2
        tp = np.max(abs(signal.resample_poly(x,4,1,axis=0)))
        # Additional headroom for coincident UI, launch and impact transients.
        return x*(10**((peak_db-1.5)/20)/tp)


def peg(number):
    v = Voice(.22, 240+number)
    i = number-1
    body = (380., 402., 367., 390.)[i]
    pin = (873., 985., 885., 1101.)[i]
    pan = (-.045,.052,.025,-.033)[i]
    v.touch(0,[1100,7100],.19,.00235,pan)
    v.shell(.00062,.053,.082,pan, (.932,1.036,1.,1.073)[i])
    v.touch(.00065,[520,1950],.185,.0043,-pan)
    v.touch(.0024,[3750,8670],.046,.009,-pan)
    v.mode(0,body*.47,.39,.014,pan,bend=.75,flex=.0023)
    v.mode(.00056,body,.36,.017,-pan,bend=.065)
    v.glass(.0003,pin,.47,(.037,.034,.042,.035)[i],pan)
    v.mode(.00087, (2120,2189,1940,2090)[i],.124,.043,pan,bend=.044)
    v.mode(.0038, (718,632,591,807)[i],.069,.053,-pan)
    # Secondary glancing contact develops the texture, not an extra audible beat.
    v.mode(.0026,1580+32*i,.117,.009,-pan,bend=.08)
    v.touch(.0048,[2500,5550],.028,.0026,pan)
    return v.render(-13.9, 1.32)


def click():
    v = Voice(.13,108)
    for start, gain, p in [(0.,1.,-.024),(.014,.43,.03)]:
        v.touch(start,[1180,8900],.16*gain,.0018,p)
        v.mode(start,660,.42*gain,.004,p,bend=.78,flex=.0015)
        v.mode(start,232,.37*gain,.008,p,bend=.12)
        v.mode(start,2533,.18*gain,.005,p)
        v.mode(start,1175,.16*gain,.009,p)
    v.shell(.00045,.026,.078,.04)
    v.touch(.004,[2600,6800],.055,.008)
    return v.render(-14.6,.83)


def launch():
    v = Voice(.33,222)
    # Release catch, spring arm, then the ceramic rim rolling off the guide.
    v.touch(0,[1600,7400],.195,.0045,-.04)
    v.shell(.003,.048,.116,-.062)
    v.mode(0,1089,.32,.009,-.04,bend=.11)
    v.mode(0,330,.32,.015,.04,bend=.2)
    v.mode(.009,112,.68,.036,.01,attack=.0013,bend=1.25,flex=.011)
    v.touch(.012,[240,1180],.17,.017,attack=.0012)
    v.mode(.022,476,.27,.029,-.055,bend=.46,flex=.013)
    v.glass(.033,735,.37,.040,.05)
    v.touch(.012,[1480,4750],.105,.053,-.08,attack=.012)
    v.touch(.037,[290,1310],.124,.056,.04,attack=.027)
    v.shell(.028,.087,.056,.037,1.18)
    for j, start in enumerate((.042,.055,.067,.077,.086,.094,.101,.107)):
        v.touch(start,[1160,4600],.065*(1-.085*j),.003,.06-.018*j)
        v.mode(start,531+j*22,.136*(1-.09*j),.004)
    return v.render(-10.5,1.24)


def land():
    v = Voice(.49,214)
    # Solid base, short felt and brass contact, then one small rebound.
    v.shell(.001,.073,.139,0)
    v.mode(0,73.42,.83,.087,attack=.0019,bend=1.1,flex=.0082)
    v.mode(.00075,146.83,.48,.043,attack=.0008,bend=.62,flex=.005)
    v.mode(.0012,286,.28,.021,.036,bend=.18)
    v.touch(0,[400,2350],.26,.006)
    v.touch(.002,[2200,6800],.082,.0034,.08)
    v.glass(.001,587.33,.52,.021,-.04)
    v.touch(.039,[384,1600],.123,.008,-.05)
    v.shell(.042,.045,.065,-.075)
    v.mode(.049,973,.114,.068,.09,bend=.008)
    v.touch(.069,[950,5350],.092,.005,.097)
    v.touch(.074,[180,890],.075,.022,.08)
    v.mode(.072,317,.14,.016,.079,bend=.07)
    v.mode(.039,214,.21,.009,.04,bend=.36)
    v.mode(.041,903,.12,.018,-.01)
    return v.render(-8.4,1.12)


def lift():
    v = Voice(1.17,318)
    # Dadd9 bed with F#, A and E articulated above it. Soft attack leaves space for land.
    v.mode(.036,146.832,.247,.25,attack=.025,bend=0)
    v.mode(.036,293.665,.116,.164,.07,attack=.016,bend=0)
    for j,(start,freq,pan) in enumerate(((.042,369.994,-.17),(.143,440,.06),(.258,659.255,.19))):
        amount=(.96,1.,.87)[j]
        for ratio, amp, decay, width, attack in [(1,.496,.186,0.,.0031),
              (1.004,.18,.117,.17,.012),(2.0004,.286,.126,.076,.0018),
              (3.002,.079,.074,-.14,.0016),(4.067,.044,.066,.12,.00094),
              (5.495,.039,.031,-.08,.00051)]:
            v.mode(start, freq*ratio, amp*amount, decay*(1+j*.09), pan+width,attack,bend=.003)
        v.touch(start,[1750,7200],.064*amount,.0051,pan,attack=.00075)
        v.mode(start+.013,freq*4,.044,.158,-pan,attack=.004,bend=.004)
        v.mode(start+.064,freq*2.001,.062,.148,-pan,attack=.034,bend=.002)
        v.shell(start,.042,.032,pan,1.3)
        v.mode(start+.155,freq*2,.056,.139,-pan,attack=.016,bend=0)
    v.touch(.034,[4300,12650],.021,.13,.08,attack=.115)
    return v.render(-12.,2.45)


def opening():
    v = Voice(.68,812)
    t = np.arange(N(.24))/RATE
    u = t/.24
    # Soft sliding rail and airbrush motion with a moving spectral focus.
    for i, band in enumerate(([140,820],[420,1960],[1550,4500],[4300,9650])):
        env = np.sin(np.pi*u)**1.6 * np.exp(-((u-(.38+.106*i))/.236)**2)
        v.add(0,noise(v.rng,len(t),band)*env*(.139,.097,.058,.041)[i],u*.84-.42)
    v.mode(0,155,.194,.059,-.12,.009,bend=.48,flex=.036)
    v.mode(.046,220,.295,.105,.02,.021,bend=-.18,flex=.045)
    v.mode(.079,440,.21,.099,-.14,.043,bend=-.26,flex=.018)
    v.mode(.097,587.33,.19,.116,.18,.03,bend=-.13,flex=.018)
    for i in range(7):
        v.touch(.073+i*.012,[1400+123*i,4600],.035,.004,-.12+i*.045)
    v.touch(.176,[1480,6100],.087,.003,.15)
    v.mode(.176,146.83,.55,.042,.04,bend=.41)
    v.glass(.178,878,.218,.063,.15)
    v.shell(.171,.083,.068,.09)
    return v.render(-10.3,1.73)


def write(path, x, rng):
    path.parent.mkdir(parents=True,exist_ok=True)
    # TPDF dither at one LSB. Explicit zero edges keep loop-free imports silent at rest.
    pcm = np.rint(x*32767 + rng.random(x.shape)-rng.random(x.shape))
    if np.max(abs(pcm)) > 32767:
        raise ValueError("overload")
    pcm[0] = pcm[-1] = 0
    with wave.open(str(path),'wb') as dest:
        dest.setparams((2,2,RATE,0,'NONE','not compressed'))
        dest.writeframes(pcm.astype('<i2').tobytes())


def stats(name,x):
    w = N(.055)
    power = np.cumsum(np.mean(x*x, axis=1))
    level = db(np.sqrt(np.max(power[w:]-power[:-w])/w))
    peak = db(np.max(abs(signal.resample_poly(x,4,1,axis=0))))
    corr = np.corrcoef(x.T)[0,1]
    print(f"{name:>8s} {len(x)/RATE:.3f} s | {peak:6.2f} dBTP | {level:6.2f} dBFS RMS-55 | L/R {corr:.2f}")


def main():
    sounds = dict(open=opening(), click=click(), launch=launch(), land=land(), lift=lift())
    sounds.update({f"peg{i}":peg(i) for i in range(1,5)})
    rng = np.random.default_rng(194)
    mix = np.zeros((N(8.9),2))

    def play(start,name,gain=1.,pan=0.):
        x = sounds[name]
        mix[N(start):N(start)+len(x)] += x*gain*np.sqrt([1-pan,1+pan])

    play(.06,"open")
    play(.54,"click")
    for j, (start, path) in enumerate(((.81,"LRRLLRLLRRRL"),(4.61,"RRLRRRLLRRRL"))):
        play(start,"launch")
        pos = 0
        for i, step in enumerate(path):
            p = pos/36
            play(start+(i+1)*3/13, "peg"+str(CONTACTS[(i+3*j)%12]), (1.,.93,.985,.95)[i%4], p)
            pos += 1 if step=="R" else -1
        play(start+3,"land",pan=pos/36)
        if j: play(start+3,"lift")
    play(4.24,"click")
    for name, x in sounds.items():
        stats(name,x)
        write(ASSETS/(name+".wav"),x,rng)
    stats("demo",mix)
    write(DEMO,mix,rng)


if __name__ == "__main__":
    main()

