"""HOON / Ringfall. Deterministic 20x cue, synthesized at 48 kHz without samples.
The timeline is tied to the impact, three reel stops and final title reveal.
Run this file with the same Python, NumPy and SciPy used for OrbitScore.
"""
from pathlib import Path
import wave

import numpy as np
from scipy import signal

TARGET = Path(__file__).resolve().parents[1] / "src/CandyLoader/Studio/Sounds/jackpot.wav"
RATE = 48_000
N = round(3.65 * RATE)
TAU = np.pi * 2
STOPS = (.32, .55, .78)
REVEAL = 1.12


def db(x):
    return 20 * np.log10(np.maximum(x, 1e-12))


def rms(x):
    return np.mean(x*x)**.5


def tone(midi):
    return 440 * 2**((midi-69)/12)


def curve(u):
    x = np.clip(u, 0, 1)
    return x*x*(3-2*x)


def time(duration):
    return np.arange(round(duration*RATE))/RATE


def filter_tone(x, band, mode='bandpass', order=2):
    sos = signal.butter(order, band, mode, fs=RATE, output='sos')
    return signal.sosfilt(sos, x, axis=0)


class Score:
    def __init__(self):
        self.r = np.random.default_rng(19770707)
        self.dry = np.zeros((N, 2))
        self.send = self.dry.copy()

    def noise(self, t, low, high):
        a = filter_tone(self.r.standard_normal(t.size+2048), [low, high])[2048:]
        return a/rms(a)

    def add(self, at, x, gain, pan=0, space=.35):
        start = round(at*RATE)
        size = min(len(x), N-start)
        if size <= 0:
            return
        # Two-dimensional speaker image. Keep the sub and timpani centered.
        stereo = x[:size, None]*gain*np.sqrt([1-pan, 1+pan])
        self.dry[start:start+size] += stereo
        self.send[start:start+size] += stereo*space

    def shell(self, at, power, base=49, pan=0):
        t = time(1.45)
        # Separate pressure step, damped skin modes, and delayed diffuse answer.
        launch = TAU*(base*t + 1.92*(1-np.exp(-t/.021)) + .74*(1-np.exp(-t/.18)))
        skin = np.sin(launch) + .37*np.sin(launch*1.51+.3) + .23*np.sin(launch*2.05)
        skin *= curve(t/.004)*np.exp(-t/.225)*curve((1.45-t)/.28)
        self.add(at, skin, power*.7, pan*.1, .14)
        for j, side in enumerate([pan, -.7, .71]):
            dust = self.noise(t, 85, 485) + .21*self.noise(t, 450, 2900)
            dust *= curve(t/.0025)*np.exp(-t/(.064+.057*j))
            self.add(at+[0,.037,.073][j], dust, power*[.19,.083,.076][j], side, .62)
        crack = self.noise(t, 1900, 7200)*np.exp(-t/.012)*curve(t/.00038)
        self.add(at, crack, power*.085, pan, .8)

    def bell(self, at, note, velocity, pan, sustain=1):
        t = time(1.55*sustain)
        f = tone(note)
        # A bright celesta bar over a struck brass cup, slight pitch contraction.
        for j, (ratio, level, seconds) in enumerate([
                (1.,.69,.28), (1.003,.27,.258), (2.001,.31,.165),
                (2.986,.076,.096), (4.09,.062,.059), (5.47,.033,.046)]):
            if f*ratio > 10000:
                continue
            phase = TAU*f*ratio*(t+.000052*(1-np.exp(-t/.006)))
            a = np.sin(phase+.41*j)*np.exp(-t/(sustain*seconds))
            a *= curve(t/.0017)*curve((t[-1]-t)/.065)
            self.add(at+.00072*j, a, velocity*level, np.clip(pan+(-1)**j*.115,-.96,.96), .7)

    def reel(self, i, at):
        pan = (-.48,0,.48)[i]
        # Ratchet close, return spring, then tuned gold bar. One transient per stop.
        t = time(.194)
        strike = self.noise(t, 660, 5240)*curve(t/.00072)*np.exp(-t/.006)
        self.add(at, strike, .19, pan, .4)
        shift = tone([50,54,57][i])
        self.add(at, np.sin(TAU*(t*shift+.95*(1-np.exp(-t/.005))))*curve(t/.001)*np.exp(-t/.038),
                 .61, pan*.65, .32)
        self.add(at+.021, strike, .075, -pan, .21)
        self.bell(at+.003, (74,78,81)[i], .51, pan)
        self.bell(at+.014, (62,66,69)[i], .34, -pan*.38, 1.23)
        air = self.noise(t, 790, 4150)*curve(t/.16)*curve((t[-1]-t)/.049)
        self.add(at-.193, air, .03, pan, .7)

    def players(self, at, notes, length, amplitude, attack, bowed=False):
        """Detuned players sharing attacks, with evolving harmonic balance."""
        for n, note in enumerate(notes):
            t = time(length)
            f = tone(note)
            for direction in [-1,1]:
                spread = direction*self.r.uniform(.25,.78)
                fundamental = f*2**(direction*self.r.uniform(1.8,5.9)/1200)
                ph = TAU*fundamental*(t-.00033*(1-np.exp(-t/.032)))
                ph += (.093 if bowed else .05)*np.sin(TAU*self.r.uniform(4.2,5.5)*t+n)
                ph += self.r.uniform(0,TAU)
                onset = curve(t/attack)
                grain = curve((length-t)/(length*.62))
                shape = onset*grain*(1-.32*curve(t/length))
                y = np.zeros_like(t)
                for k in range(1,10):
                    if k*f > 7600:
                        continue
                    color = (1. if k == 1 else (.62 if bowed else .91))
                    weight = k**(-1.22 if bowed else -1.07)
                    accent = 1+.47*np.exp(-((k*f-(1850 if bowed else 670))/430)**2)
                    bright = .32+.68*onset*np.exp(-t*k*.21)
                    y += color*weight*accent*np.sin(k*ph+.095*k*k)*(1 if k == 1 else bright)
                self.add(at+self.r.uniform(0,.017), y*shape, amplitude, spread, .65)

    def sparks(self, begin, length, count, strength):
        for _ in range(count):
            z = self.r.random()
            start = begin+length*z
            t = time(.082)
            v = self.r.uniform(.52,1)*strength*(1-.58*z)
            texture = self.noise(t, 1860, 8950)*curve(t/.0005)*np.exp(-t/self.r.uniform(.002,.011))
            self.add(start, texture, v, self.r.uniform(-.92,.92), .72)

    def room(self):
        # A wide hall's front wall, sides and upper balcony at different delays.
        t = time(2.12)
        stereo = np.zeros_like(self.dry)
        for j in (0,1):
            ir = self.noise(t, 180, 4570)*curve(t/.076)*np.exp(-t/.373)
            ir[:round(.022*RATE)] = 0
            ir /= np.linalg.norm(ir)
            for k,d in enumerate([.016,.032,.053,.087,.125,.23]):
                ir[round((d+self.r.uniform(-.003,.003))*RATE)] += .34*(-.84)**k
            x = self.send[:,j]*.82+self.send[:,1-j]*.28
            stereo[:,j] = signal.fftconvolve(x, ir)[:N]
        return stereo

    def render(self):
        # Opening concussion, distant sky crackle and a short bowed lift.
        self.shell(0, .82, 54)
        self.sparks(.037,.25,19,.039)
        self.players(.025,[50,57,64,66],.85,.076,.14,True)
        for i, stop in enumerate(STOPS):
            self.reel(i,stop)
        for i in range(7):
            duration = .78
            t = time(duration)
            y = np.sin(TAU*(t*tone(38)+1.09*(1-np.exp(-t/.017))))
            y *= curve(t/.006)*np.exp(-t/.085)
            self.add(.795+i*.043,y,.065+.024*i,(-1)**i*.45,.42)
        t = time(.87)
        for side in [-.86,.86]:
            swell = (self.noise(t, 185, 1120)+.32*self.noise(t, 1800, 5650))
            swell *= curve(t/.72)**2*curve((t[-1]-t)/.08)
            self.add(.25,swell,.089,side,.53)
        # Title. Major ninth sits above a low tonic with a separate octave plus fifth.
        self.shell(REVEAL, .92, 36.71)
        self.players(REVEAL,[38,45,50,54],1.58,.118,.045)
        self.players(REVEAL+.018,[57,62,66,69,76],1.79,.088,.135,True)
        self.bell(REVEAL,86,.317,.06,1.14)
        self.bell(REVEAL+.024,81,.252,-.29,1.56)
        self.bell(REVEAL+.068,78,.194,.41,1.26)
        self.sparks(1.14,.48,39,.041)
        self.sparks(1.63,1.07,50,.026)
        # Glitter and falling coins, thinning into the hall.
        notes = [86,81,78,76,74,78,81,86,88,90,93,88,86,81,78,76,74,69]
        for i,note in enumerate(notes):
            start = 1.602+.052*i+.0014*i*i+self.r.uniform(-.008,.008)
            self.bell(start,note,.137*(1-i*.039),.75*np.sin(i*1.42),.41)
        t = time(1.23)
        for side in [-.72,.72]:
            sizzle = self.noise(t, 4000, 9780)*np.exp(-t/.351)*curve(t/.033)
            self.add(REVEAL,sizzle,.038,side,.18)
        mix = self.dry+.56*self.room()
        mix = filter_tone(mix, 29, 'highpass')
        mix = filter_tone(mix, 11500, 'lowpass')
        mix *= curve((3.65-time(3.65))/.32)[:,None]
        # Smooth short-term bus compression, then a soft knee and a true-peak guard.
        energy = np.mean(mix*mix, axis=1)
        kernel = np.hanning(round(.082*RATE))
        envelope = np.sqrt(np.maximum(signal.fftconvolve(energy,kernel/kernel.sum(),mode='same'),0))
        gain = np.minimum(1,(.138/(.0001+envelope))**.48)
        mix = .48*np.tanh(mix*gain[:,None]/.48)
        peak = np.max(np.abs(signal.resample_poly(mix,4,1,axis=0)))
        mix *= min(10**(-24.2/20)/rms(mix),10**(-11.65/20)/peak)
        mix += self.r.triangular(-1,0,1,size=mix.shape)/65536
        mix[0] = mix[-1] = 0
        return np.rint(mix*32767).astype('<i2')


if __name__ == '__main__':
    pcm = Score().render()
    x = pcm/32768
    tp = db(np.max(np.abs(signal.resample_poly(x,4,1,axis=0))))
    assert pcm.shape == (175200,2) and tp < -11.5
    with wave.open(str(TARGET),'wb') as f:
        f.setparams((2,2,RATE,0,'NONE','not compressed'))
        f.writeframes(pcm.tobytes())
    print('HOON / Ringfall',len(pcm),'frames,',TARGET.stat().st_size,'bytes',
          'RMS',round(db(rms(x)),2),'dBFS, peak',round(tp,2),'dBTP')
