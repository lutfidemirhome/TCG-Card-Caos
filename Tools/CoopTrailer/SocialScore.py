"""Stack Attack. 20 bars, 150 BPM, B-flat major. Music stem only, no player audio.

Synth voices are generated at render time. The VCSL CC0 percussion uses
the same local resources as the 60 second film.
"""
import numpy as np
from scipy.io import wavfile
from scipy import signal
from Score import sr, sample, lab, lev, meter, ease, filt, tap, speed

N = 32 * sr
rng = np.random.default_rng(5125130)
tau = 2 * np.pi
kick, snare, tops, bass, keys, pads, lead, answer = (
    np.zeros((N, 2), dtype='f') for _ in range(8))
duck = np.zeros(N)


def timeline(duration):
    return np.arange(round(duration * sr)) / sr


def pitch(n):
    return 440 * 2 ** ((n - 69) / 12)


def put(bus, t, y, vol, pan=0):
    # Keep the transient natural and level the first 80 ms of each instrument.
    scale = np.sqrt(np.mean(y[:3840] ** 2)) + .00001
    tap(bus, t, y, vol / scale, pan)


def drum(t, vel):
    x = timeline(.28)
    ph = tau * (53 * x + 1.73 * (1 - np.exp(-55 * x)) + .19 * (1 - np.exp(-385 * x)))
    skin = np.sin(ph) + .30 * np.sin(2 * ph) * np.exp(-19 * x)
    click = filt(rng.standard_normal(len(x)), [900, 5100], 'bandpass') * .6
    y = np.tanh(1.85 * (skin * np.exp(-12.6*x) + click * np.exp(-154*x)))
    tap(kick, t, ease(y, .0005, .064), vel)
    i = round(t * sr)
    duck[i:i+len(x)] = np.maximum(duck[i:i+len(x)], vel * np.exp(-10.3*x))


def hit(bus, t, name, vel, pan, dur, rate=1., hp=205):
    y = speed(sample(name), rate * rng.uniform(.976, 1.024))
    y = filt(y[:round(sr*dur)], hp)
    put(bus, t, ease(y, .0006, min(dur*.45, .076)), vel, pan)


def pluck(t, n, dur, v):
    x = timeline(dur + .041)
    ph = tau * pitch(n) * (x + .0013 * (1 - np.exp(-83*x)))
    base = np.sin(ph) + .42 * np.sin(2*ph) + .23*np.sin(3*ph)
    # Snapped fret attack, with a closing filter as the note sustains.
    for k in range(4, 15):
        base += 1.14/k * np.sin(k*ph) * np.exp(-(2*k-1)*x)
    y = np.tanh(1.56*base) * (.47+.53*np.exp(-8.3*x))
    put(bass, t, ease(y, .0025, .043), v)


def poly(t, chord, dur, v, pad=False):
    x = timeline(dur + (.26 if pad else .065))
    for i, n in enumerate(chord):
        for side in (-1, 1):
            freq = pitch(n)*(1+side*(.0021 if pad else .0014))
            phase = tau * (x*freq + .007 * np.sin(tau*x*3.7)) + rng.uniform(-.9, .9)
            # Bright staccato synth keys against a slower, detuned pad.
            y = np.zeros_like(x)
            for k in range(1, 10):
                gain = (.65 if k%2 == 0 else 1.) / k
                y += gain*np.sin(phase*k) * (np.exp(-k*.16) if pad else np.exp(-k*2.55*x))
            if pad:
                y = ease(y, .063, .28)
            else:
                y = ease(y + .28*np.sin(phase)*np.exp(-8*x), .002, .067)
            tap(pads if pad else keys, t + i*.004, y, v, side*.68)


def hook(t, n, dur, v, pan, slide=0, reply=False):
    x = timeline(dur+.056)
    freq = pitch(n)
    w = x + (2**(slide/12)-1)*.017*(1-np.exp(-x/.017))
    w += .000136*np.sin(tau*5.6*x)*np.clip((x-.08)*6, 0, 1)
    ph = tau*freq*w
    # Slight pulse-width motion, fifth harmonic decays before the vowel.
    y = np.sin(ph) + (.38+.13*np.cos(19*x))*np.sin(2*ph-.35)
    y += .31*np.sin(3*ph)*np.exp(-4*x) + .16*np.sin(5*ph)*np.exp(-17*x)
    y += .27*np.sin(1.004*ph+.25) + .30*np.sin(.5*ph)
    y *= .65*np.exp(-4.4*x)+.35
    if reply:
        y = (.75*y+.55*np.sin(ph+.75*np.sin(2*ph)*np.exp(-15*x))) * np.exp(-3*x)
    put(answer if reply else lead, t, ease(y, .005, .063), v, pan)


# Chord shells leave the root free for the bass. Most phrases anticipate
# the next downbeat with a two-sixteenth pickup or a chromatic passing note.
voicing = {
    'E': (39, [55, 58, 62, 65]),       # Ebmaj9
    'F': (41, [57, 60, 62, 67]),       # F6/9
    'd': (38, [53, 57, 60, 65]),
    'g': (31, [53, 58, 62, 69]),
    'c': (36, [55, 58, 63, 67]),
    'B': (34, [53, 58, 62, 67]),
    'D': (38, [54, 57, 60, 62]),
}
changes = 'B E F d g E c D E F d g E F d g c E F B'.split()
# 16th offset, pitch, duration in 16ths. A few tied notes carry over the bar.
motif = [
    [(0,67,1.3),(2,70,1.2),(9,65,.8),(10,67,1.6),(12,70,1.4),(14,72,1.6)],
    [(0,74,3.3),(4,70,1.4),(6,67,3),(10,65,1.5),(12,67,1.8),(14,70,2.6)],
    [(2,69,1.6),(4,65,1.6),(6,72,3.7),(11,69,1.5),(14,67,1.4)],
    [(0,65,3.3),(4,69,1.4),(6,72,3.2),(10,69,1.4),(12,70,1.5),(14,74,2.5)],
    [(2,72,1.3),(4,70,1.6),(6,67,4.2),(12,62,1.4),(14,65,1.3)],
    [(0,67,3),(4,70,1.7),(6,74,2.6),(10,77,1.6),(12,74,2.3)],
    [(0,72,3.5),(6,67,3.3),(10,63,4.8)],
    [(0,66,3.2),(6,69,3),(10,72,1.6),(12,74,1.4),(14,72,1.5)],
]
motif += motif[1:4] + [
    [(2,72,1.3),(4,70,1.7),(6,67,2.4),(10,70,1.2),(12,74,1.2),(14,77,1.3)],
    [(0,79,3.1),(4,77,1.4),(6,74,3.3),(10,70,1.5),(12,72,1.5),(14,74,2.4)],
    [(2,72,1.4),(4,69,1.6),(6,65,3.9),(12,67,1.7),(14,69,1.3)],
    [(0,72,3.2),(4,69,1.4),(6,65,2.9),(10,69,1.5),(12,72,1.6),(14,74,2.4)],
    [(2,77,1.5),(4,74,1.3),(6,70,4.2),(12,67,1.7),(14,65,1.5)],
    [(0,63,3.1),(4,67,1.5),(6,70,3.4),(10,72,1.7),(12,75,3.4)],
    [(0,74,3.1),(6,70,2.7),(10,67,3.3)],
    [(0,69,3.2),(8,65,1.6),(10,69,1.6),(12,72,1.5),(14,77,1.5)],
    [(0,74,3.2),(4,72,1.4),(6,70,8.4)],
]


def arrange():
    for bar, (name, phrase) in enumerate(zip(changes, motif)):
        def at(j):
            return bar*1.6 + .1*j + (.009 if j%2 else 0)
        root, chord = voicing[name]
        final = bar == 19
        air = bar in (0, 6, 7, 17, 18)
        active = bar in (3, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16)
        pattern = [0, 4, 8, 12]
        if bar in (2, 9, 13): pattern = [0, 4, 7, 8, 12, 14]
        if bar in (0, 7, 17): pattern = [0, 10]
        if bar in (5, 11, 16): pattern = [0, 4, 8, 11, 14]
        if bar == 6: pattern = [0]
        if bar == 18: pattern = [0, 8, 12, 14]
        if final: pattern = [0, 6]
        for j in pattern:
            drum(at(j), (1 if j%4==0 or final else .62) * (.77 if air else 1))
        for j in ([6] if final else [8] if air else [4, 12]):
            t = at(j)+.005+rng.uniform(-.002, .002)
            gain = (.54 if air else 1.)
            hit(snare, t, 'Snare3M_HitSN_v3', gain, .05, .217, 1.14, 146)
            hit(snare, t+.008, 'Clap_rr'+str(bar%3+1), gain*.75, -.22, .24, .96)
            hit(snare, t+.014, 'Clap_rr'+str((bar+1)%3+1), gain*.57, .26, .235, 1.12)
        if bar in (5, 7, 11, 15, 18):
            for j in [13,14,15]:
                hit(snare, at(j), 'Snare2_HitSN_v3', .28+.13*(j-13), .26-(j-13)*.26, .126, 1.15+(j-13)*.06)
        for j in range(0, 7 if final else 16, 2):
            if air and j%4==0 or bar==0 and j<8: continue
            off = j%4 == 2
            loose = off and (bar%2==1 or j==14)
            hit(tops, at(j)+.003, 'HiHat_HitLoose' if loose else 'HiHat_HitC_v2',
                (.95 if off else .39)*(.52 if air else 1), -.19, .168 if loose else .085, 1.06, 3100)
            if active:
                hit(tops, at(j+1)-.008, 'Mid_ShakerLowFaster_Up', rng.uniform(.23,.39), .32, .099, 1., 2100)
                if off: hit(tops, at(j), 'Tamb2_Hit', .36, .38, .165, 1., 1200)
        # Bassline, clipped octave pops and octave-displaced pickups.
        nxt = voicing[changes[(bar+1)%20]][0]
        if nxt-root>7: nxt-=12
        if nxt-root<-7: nxt+=12
        line = [(0,root,2.6),(3,root+12,.85),(5,root,1),(6,root+7,1.5),
                (8,root,2.3),(11,root+12,1),(13,root+7,.9),(14,nxt-1,1.4)]
        if bar%2==0:
            line = [(0,root,1.6),(2,root+12,1.7),(5,root,1.3),(7,root+7,.8),
                    (8,root+12,1.6),(10,root,2.4),(14,nxt+1,1.3)]
        if air: line = [(0,root,6.4),(10,root+7,2.7),(14,nxt-1,1.6)]
        if final: line = [(0,root,3.1),(4,root+7,1.4),(6,root,7.7)]
        for j,n,length in line:
            pluck(at(j)+.005, n, length*.1, (1 if j%2==0 else .74)*(.74 if air else 1.))
        if bar != 0:
            poly(at(0), chord, 1.46 if not final else 1.2, .78 if air else 1., True)
        stabs = [0,3,6,10,14] if bar%2 else [0,2,6,11,14]
        if air: stabs = [0,10]
        if final: stabs = [0,4,6]
        for j in stabs:
            length = .17 if j%2==0 else .10
            if final and j==6: length=.77
            if air: length=.36
            poly(at(j), chord, length, 1 if j==0 or final else .76)
        for i,(j,n,length) in enumerate(phrase):
            v = (1 if j%4==0 else .85)*(.62 if bar in (17,18) and (bar==17 or j<8) else 1.)
            glide = -2 if i==0 or length>=3 and bar%2 else 0
            hook(at(j)+.005, n, length*.1, v, -.045, glide, bar in (6,7,17))
            if bar in (8,9,10,11,12,13,14,15,16,19):
                harmony = max(k for k in range(n-4,n-2) if k%12 in (0,2,3,5,7,9,10))
                if name=='d' and n==74: harmony=69
                if name=='F' and n==65: harmony=60
                hook(at(j)+.016, harmony, length*.1, v*.61, .23, 0, True)


def space(bus, amount, length):
    out = bus.copy()
    t = timeline(length)
    for c in (0,1):
        impulse = filt(rng.normal(size=len(t)), [255,6300], 'bandpass') * np.exp(-6.7*t/length)
        impulse[:920]=0
        impulse/=np.linalg.norm(impulse)
        out[:,c] += amount*signal.oaconvolve(bus[:,c], impulse)[:N]
    return out


def render():
    assert len(changes)==len(motif)==20
    arrange()
    for track, target in [(kick,-21.), (snare,-23.6), (tops,-29.2), (bass,-22.),
                           (keys,-24.7), (pads,-28.4), (lead,-21.8), (answer,-28.3)]:
        track[:] = lev(track,target)
    direct = kick + space(snare+tops, .115, .47)
    echo = lead+answer
    tap(echo,.3,lead[:-round(.3*sr),::-1],.126,.49)
    tap(echo,.6,lead[:-round(.6*sr),::-1],.073,-.47)
    synth = space(echo,.19,1.07)+space(keys+pads,.17,.89)
    synth += .125*(synth-synth[:,::-1])
    side = signal.sosfilt(signal.butter(1,50,fs=sr,output='sos'), duck)[:,None]
    output = direct+bass*(1-.48*side)+synth*(1-.34*side)
    output = filt(output,31)
    output = ease(np.tanh(output*1.22),.002,.28)
    y = lev(output,-21).astype('f')
    assert np.isfinite(y).all() and y.shape==(1536000,2) and abs(y).max()<.96
    print('LUFS',meter.integrated_loudness(y),'peak',20*np.log10(abs(y).max()))
    print('Bar RMS',np.round(10*np.log10(np.mean(y.reshape(20,-1)**2,axis=1)),1))
    dest = lab/'social5'/'dance.wav'
    dest.parent.mkdir(exist_ok=True)
    wavfile.write(dest,sr,y)


if __name__ == '__main__':
    render()
