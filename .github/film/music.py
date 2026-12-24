"""A film's own music, made of sums: soft chords, plucked notes, a bass and quiet drums, 100 beats a minute.
music.py <cues.json> <out.wav>: the cues say how long it is, where a scene opens up, where it makes room for the program's own sound, what clicks,
and which tune it is."""
import json, sys, wave
import numpy as np
from scipy.signal import butter, sosfilt, fftconvolve

RATE = 48000
BEAT = 0.6
BAR = 4 * BEAT
rng = np.random.default_rng(7)


def midi(n): return 440.0 * 2 ** ((n - 69) / 12)
def times(seconds): return np.arange(int(seconds * RATE)) / RATE
def low(x, hz, order=2): return sosfilt(butter(order, hz, 'low', fs=RATE, output='sos'), x, axis=0)
def high(x, hz, order=2): return sosfilt(butter(order, hz, 'high', fs=RATE, output='sos'), x, axis=0)


# the chords: the bass note, then the notes above it
D, BM, G, A = (38, [54, 57, 61, 64, 69]), (35, [54, 57, 59, 62, 66]), (43, [54, 57, 59, 62, 66]), (45, [52, 57, 59, 62, 64])
LOOP = [D, BM, G, A]
# what is plucked in a bar: the sixteenth, which note of the chord, how loud
PLUCKED = [(2 * i, k, 1 if i % 4 == 0 else 0.72) for i, k in enumerate((0, 2, 4, 1, 3, 2, 4, 3))]
KICKS = ((0, 8), (0, 8, 10))   # in turn


class Tape:
    """Two channels things are laid on, each at its time."""
    def __init__(self, seconds): self.x = np.zeros((int(seconds * RATE) + RATE * 4, 2))
    def lay(self, at, sound, gain=1.0, pan=0.0):
        i = int(round(at * RATE)); n = min(len(sound), len(self.x) - i)
        if i < 0 or n <= 0: return
        l, r = np.cos((pan + 1) * np.pi / 4) * 1.414, np.sin((pan + 1) * np.pi / 4) * 1.414
        s = sound[:n] * gain
        if s.ndim == 1: s = np.stack([s * l, s * r], 1)
        self.x[i:i + n] += s


def pad(notes, seconds):
    t = times(seconds + 1.4)
    env = np.minimum(1, t / 0.7) * np.minimum(1, np.maximum(0, seconds + 1.4 - t) / 1.4)
    out = np.zeros((len(t), 2))
    for n in notes:
        for side, cents in ((0, -5), (1, 5), (0, 3), (1, -3)):
            f = midi(n) * 2 ** (cents / 1200); ph = rng.random() * 6.28
            v = sum(np.sin(6.28318 * f * k * t + ph * k) / k ** 1.9 for k in range(1, 7))
            out[:, side] += v
    slow = 0.85 + 0.15 * np.sin(6.283 * 0.21 * t + rng.random() * 6)
    return out * (env * slow)[:, None] / len(notes) / 4


def pluck(n, seconds=1.6, bright=1.0):
    t = times(seconds); f = midi(n)
    v = np.sin(6.28318 * f * t + 1.3 * bright * np.exp(-9 * t) * np.sin(6.28318 * 2 * f * t)) + 0.22 * np.sin(6.28318 * 4 * f * t) * np.exp(-16 * t)
    return v * np.exp(-4.6 * t) * np.minimum(1, t / 0.004) * np.minimum(1, (seconds - t) / 0.05)


def bell(n, seconds=3.2):
    t = times(seconds); f = midi(n)
    v = sum(a * np.sin(6.28318 * f * k * t) * np.exp(-d * t) for k, a, d in ((1, 1, 1.5), (2, .42, 2.4), (3.01, .18, 4), (4.2, .10, 6)))
    return v * np.minimum(1, t / 0.003) * np.minimum(1, (seconds - t) / 0.1)


def bass(n, seconds):
    t = times(seconds); f = midi(n)
    v = np.sin(6.28318 * f * t) + 0.32 * np.sin(6.28318 * 2 * f * t) * np.exp(-5 * t) + 0.08 * np.sin(6.28318 * 3 * f * t) * np.exp(-9 * t)
    return v * np.minimum(1, t / 0.008) * np.exp(-1.5 * t) * np.minimum(1, (seconds - t) / 0.06)


def kick():
    t = times(0.34)
    return np.sin(6.28318 * (46 * t + 74 / 34 * (1 - np.exp(-34 * t)))) * np.exp(-11 * t) * np.minimum(1, t / 0.002) * np.minimum(1, (0.34 - t) / 0.05)


def snap():
    t = times(0.22); x = rng.standard_normal(len(t))
    return high(low(x, 5200), 1100) * (np.exp(-26 * t) + 0.35 * np.exp(-120 * np.abs(t - 0.012)))


def hat(open_=False):
    t = times(0.16 if open_ else 0.06); x = rng.standard_normal(len(t))
    return high(x, 7600, 4) * np.exp(-(26 if open_ else 75) * t)


def swell(seconds):
    t = times(seconds); x = rng.standard_normal((len(t), 2))
    a, b = low(x, 900), high(low(x, 6000), 700)
    u = (t / seconds)[:, None]
    return (a * (1 - u) + b * u) * u ** 2.4


def tick():
    t = times(0.03)
    return (np.sin(6.28318 * 2100 * t) * 0.5 + high(rng.standard_normal(len(t)), 2500) * 0.6) * np.exp(-210 * t)


def key():
    t = times(0.07)
    return low(rng.standard_normal(len(t)), 2600) * np.exp(-70 * t) + 0.7 * np.sin(6.28318 * 210 * t) * np.exp(-60 * t)


def shutter():
    """Of a camera: it opens and closes."""
    t = times(0.05); x = high(rng.standard_normal(len(t)), 1800) * np.exp(-150 * t) + 0.5 * np.sin(6.28318 * 900 * t) * np.exp(-180 * t)
    both = np.zeros(int(0.16 * RATE))
    both[:len(x)] += x; i = int(0.075 * RATE); both[i:i + len(x)] += x * 0.8
    return both


def room(x, seconds=1.9):
    n = int(seconds * RATE); t = np.arange(n) / RATE
    ir = low(rng.standard_normal((n, 2)), 4200) * np.exp(-3.4 * t)[:, None]
    ir[:int(0.012 * RATE)] = 0
    ir /= np.sqrt((ir ** 2).sum(0))
    return np.stack([fftconvolve(x[:, c], ir[:, c])[:len(x)] for c in (0, 1)], 1)


def make(cues):
    total = cues['length']; end = cues['end']; start = cues['start']
    tune = cues.get('tune') or {}
    loop, plucked, kicks = tune.get('loop', LOOP), tune.get('plucked', PLUCKED), tune.get('kicks', KICKS)
    tape = lambda: Tape(total)
    pads, notes, low_end, drums, wet, clicks = (tape() for _ in range(6))
    bars = int(np.ceil(end / BAR))
    quiet = lambda at: any(a <= at < b for a, b in cues['quiet'])
    full = lambda at: any(a <= at < b for a, b in cues['full'])
    for b in range(bars):
        root, up = loop[b % len(loop)]; at = b * BAR
        long = min(BAR, end - at)
        pads.lay(at, pad(up, long), 1.0)
        for i, (sixteenth, which, loud) in enumerate(plucked):
            when = at + sixteenth * BEAT / 4
            if when >= end - 0.01: continue
            if when < start and sixteenth % 4: continue
            n = up[which] + 12
            g = 0.34 * loud * (0.55 if quiet(when) else 1)
            notes.lay(when, pluck(n, bright=0.7 + 0.3 * (i % 3 == 0)), g, pan=[-0.35, 0.3, -0.1, 0.4][i % 4])
            if full(when) and i in (0, 3, 6):
                wet.lay(when, bell(up[{0: 4, 3: 3, 6: 2}[i]] + 24, 2.2), 0.10, pan=0.25)
        if at < start - 0.01 and at + BAR <= start + 0.01: continue
        for i, (beat, long_) in enumerate(((0, 1.0), (1.5, 0.45), (2, 0.85), (3.5, 0.4))):
            when = at + beat * BEAT
            if when < start or when >= end or quiet(when): continue
            low_end.lay(when, bass(root + (12 if root < 38 and beat == 3.5 else 0), long_), 0.62 if beat == 0 else 0.46)
        for q in range(16):
            when = at + q * BEAT / 4 + (0.018 if q % 2 else 0)
            if when < start or when >= end or quiet(when): continue
            if q in kicks[b % len(kicks)]: drums.lay(when, kick(), 0.80 if q == 0 else 0.62)
            if q in (4, 12): drums.lay(when, snap(), 0.15); wet.lay(when, snap(), 0.05)
            if q % 2 == 0 or full(when): drums.lay(when, hat(q % 8 == 6), 0.050 if q % 4 == 2 else 0.028, pan=0.2)
    # the way into a new part, and the last chord
    for at in cues['swells']: wet.lay(at - 1.0, swell(1.0), 0.05)
    root, up = tune.get('last', D)
    pads.lay(end, pad(up, total - end + 1.2), 1.05); low_end.lay(end, bass(root, 2.6), 0.6)
    for i, n in enumerate([up[0], up[2], up[4], up[1] + 12, up[3] + 12]): wet.lay(end + i * 0.075, bell(n + 12, 3.4), 0.16, pan=-0.4 + i * 0.2)

    # the chords and the notes give way to the drum
    n = len(pads.x); t = np.arange(n) / RATE
    duck = np.ones(n)
    for b in range(bars):
        for beat in (0, 2):
            at = (b * 4 + beat) * BEAT
            if start <= at < end and not quiet(at): duck = np.minimum(duck, np.where(t >= at, 1 - 0.42 * np.exp(-(t - at) * 7.5), 1))
    notes.x[int(0.45 * RATE):, ::-1] += 0.30 * notes.x[:-int(0.45 * RATE)]
    notes.x[int(0.9 * RATE):] += 0.13 * notes.x[:-int(0.9 * RATE)]
    dry = low(pads.x, 2300) * 0.62 * duck[:, None] + notes.x * 0.50 * (0.4 + 0.6 * duck[:, None]) + low_end.x * 0.42 + drums.x * 0.55 + wet.x * 0.55
    x = dry + room(pads.x * 0.22 + notes.x * 0.30 + wet.x * 0.75 + drums.x * 0.05) * 0.55
    x = high(x, 32)
    # room for the program's own sound
    level = np.interp(t, *zip(*cues['level']))
    x *= level[:, None]
    for at in cues['clicks']: clicks.lay(at, tick(), 0.11)
    for at in cues['keys']: clicks.lay(at, key(), 0.17)
    for at in cues.get('typed', ()): clicks.lay(at, key(), 0.055 + 0.02 * rng.random())
    for at in cues.get('shots', ()): clicks.lay(at, shutter(), 0.16)
    x += clicks.x
    x = np.tanh(x * 1.15) / 1.15
    x *= np.interp(t, [0, 0.3, total - 1.1, total], [0, 1, 1, 0])[:, None]
    return x[:int(total * RATE)]


def save(path, x):
    with wave.open(path, 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())


if __name__ == '__main__':
    cues = json.load(open(sys.argv[1]))
    save(sys.argv[2], make(cues))
