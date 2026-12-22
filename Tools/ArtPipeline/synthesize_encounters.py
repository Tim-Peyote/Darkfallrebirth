"""Generate original mono encounter Foley. Requires numpy, scipy. No external samples."""
from pathlib import Path
import wave
import numpy as np
from scipy.signal import butter, sosfilt, fftconvolve

OUT = Path(__file__).resolve().parents[2] / "Assets/Darkfall/Resources/Audio/Fx"
SR = 48000
rng = np.random.default_rng(12857)
pi = np.pi


def time(seconds):
    return np.arange(round(seconds * SR)) / SR


def noise(t, low, high):
    a = sosfilt(butter(3, [low, high], btype="bandpass", fs=SR, output="sos"), rng.standard_normal(len(t)))
    return a / max(.001, a.std())


def ring(t, partials, decay):
    return sum(gain * np.sin(2*pi*f*t) * np.exp(-t/(decay*(.38+.62/(1+f/830))))
               for f, gain in partials)


def onset(t, attack=.002):
    return 1-np.exp(-t/attack)


def add(track, offset, event):
    i = int(offset*SR)
    n = min(len(event), len(track)-i)
    track[i:i+n] += event[:n]


def write(name, a, space=.25, tail=.68):
    impulse = time(tail)
    ir = noise(impulse, 200, 5200) * np.exp(-impulse*6/tail) * onset(impulse,.019)
    ir[:860] = 0
    a = a + space*fftconvolve(a, ir / np.linalg.norm(ir))[:len(a)]
    a = sosfilt(butter(2, 32, 'highpass', fs=SR, output='sos'), a)
    a = np.tanh(a*(1.9/max(abs(a))))
    a *= np.minimum(1, time(len(a)/SR)[::-1]/.095)
    with wave.open(str(OUT / (name+'.wav')), 'wb') as stream:
        stream.setparams((1,2,SR,0,'NONE',''))
        stream.writeframes((a*26300).astype('<i2').tobytes())
    print(name, len(a)/SR, 's, rms', round(20*np.log10(np.std(a)*.8),2), 'dBFS')


t = time(4.2)
a = ring(t, [(88,.52),(180,1),(181.3,.52),(217,.48),(267,.36),(363,.44),
             (508,.4),(734,.2),(941,.18),(1383,.09),(2031,.11)],1.65)
a += 1.5*noise(t,155,3600)*np.exp(-90*t)
write("FuneralBell",a*onset(t),.4,1.9)

t = time(.93)
a = noise(t,140,670)*np.exp(-6*t)*.15
for i, offset in enumerate([0,.058,.143,.249,.39,.57]):
    u = time(.32)
    snap = ring(u,[(319,.54),(729,1),(1217,.6),(1847,.25),(2672,.57)],.069)
    snap += noise(u,720,6200)*np.exp(-123*u)
    add(a,offset,snap*onset(u,.0005)*(1-i*.075))
write("Ratchet",a,.18)

t = time(1.48)
a = 3.1*np.sin(2*pi*(53*t+3.1*onset(t,.022)))*np.exp(-6*t)
a += 1.4*noise(t,100,525)*np.exp(-18*t) + noise(t,570,6200)*np.exp(-44*t)
a += ring(t,[(122,.53),(219,.8),(701,.4),(1192,.32),(1793,.33)],.39)
add(a,.115,noise(time(.35),350,3500)*np.exp(-15*time(.35))*.39)
write("Stamp",a*onset(t,.00068),.3,1.18)

t = time(2.84)
a = (.24*noise(t,85,530)+.085*noise(t,1000,4600))*(.58+.39*np.sin(t*5.25))**2
for i in range(54):
    u = time(.15)
    f = rng.uniform(170,1340)
    add(a,rng.uniform(0,2.4),np.sin(2*pi*f*(u+1.6*u*u))*onset(u)*np.exp(-37*u)*.27)
for offset in (.16,1.28):
    u = time(.98)
    wavelet = 2*pi*(116*u+29*u*u+.035*np.sin(155*u))
    add(a,offset,(np.sin(wavelet)+.33*np.sin(wavelet*2.94))*.34*np.sin(pi*u)**2)
write("Keel",a*onset(t,.06)*np.minimum(1,t[::-1]/.6),.21)

t = time(1.24)
env = np.clip(t/.92,0,1)**1.35*np.clip((1.12-t)/.24,0,1)
a = noise(t,280,1120)*.46+noise(t,2000,9800)*.28+np.sin(2*pi*(310*t+180*t*t))*.27
write("SporeBreath",a*env,.21)
t = time(.94)
a = 1.7*np.sin(2*pi*(65*t+4.4*onset(t,.018)))*np.exp(-11*t)+noise(t,140,2900)*np.exp(-31*t)
for i in range(40):
    u = time(.081)
    add(a,rng.exponential(.093),noise(u,890,7900)*onset(u,.0004)*np.exp(-119*u)*.58)
write("PodBurst",a*onset(t,.00085),.21)
t = time(2.64)
a = ring(t,[(146.83,.69),(220,.58),(293.66,.58),(440.9,.4),(659.26,.37),(880,.23),(932.33,.18),(1174,.22)],.76)
a *= onset(t,.012)
a += .24*noise(t,630,5500)*np.exp(-5*t)
add(a,0,a[:int(.31*SR)][::-1].copy()*.68)
write("MirrorChord",a*onset(t,.024),.52,1.75)
