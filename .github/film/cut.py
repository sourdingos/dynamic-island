"""The film put together: the scenes one into another, the words over them, the music under them.
cut.py <folder with film-*.mp4, timer.f32 and log.txt> <folder with the words (words.py)> <out.mp4> [stills: seconds to look at instead]"""
import json, pathlib, re, subprocess, sys
import cv2
import numpy as np
from scipy.signal import resample_poly

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import music
from words import WORDS, ROW

FPS, OVER = 30, 8
SCENES = [('home', 10.8), ('tabs', 7.2), ('sides', 6.0), ('like', 4.8), ('files', 4.8), ('timer', 8.4), ('reminder', 6.0), ('looks', 10.8), ('ghost', 6.0), ('end', 3.6)]
STARTS = dict(zip([s for s, _ in SCENES], np.cumsum([0] + [n for _, n in SCENES]).round(3).tolist()))
LENGTH = round(sum(n for _, n in SCENES), 3)
# which words, in which scene, from and to which second of it
SAID = [('home', 'intro', 0.7, 3.25), ('home', 'home', 4.5, 10.6), ('tabs', 'tabs', 0.25, 6.2), ('sides', 'sides', 0.5, 5.8), ('like', 'like', 0.45, 4.6),
        ('files', 'files', 0.45, 4.6), ('timer', 'timer', 1.0, 3.55), ('timer', 'rings', 6.75, 8.25), ('reminder', 'reminder', 0.3, 5.8),
        ('looks', 'behind', 0.3, 5.7), ('looks', 'decor', 6.5, 10.6), ('ghost', 'ghost', 0.35, 4.0), ('ghost', 'opens', 4.75, 5.95), ('end', 'end', 0.35, 9)]
TURNS = [round(STARTS['tabs'] + 0.6 * i, 2) for i in range(1, 9)]   # Tab is pressed
RINGS = STARTS['timer'] + 6.6


def ease(u): u = min(1, max(0, u)); return 1 - (1 - u) ** 3


class Stamp:
    """A picture with a see-through ground, only as large as what is on it."""
    def __init__(self, path, k):
        p = cv2.imread(str(path), cv2.IMREAD_UNCHANGED)
        if k != 1: p = cv2.resize(p, None, fx=k, fy=k, interpolation=cv2.INTER_AREA)
        x, y, w, h = cv2.boundingRect((p[..., 3] > 0).astype(np.uint8))
        self.x, self.y, self.w, self.h = x, y, w, h
        ink = cv2.boundingRect((p[..., 3] > 200).astype(np.uint8))   # the letters, without their shadow
        self.top, self.bottom = ink[1], ink[1] + ink[3]
        p = p[y:y + h, x:x + w].astype(np.float32)
        self.a = p[..., 3:] / 255
        self.c = p[..., :3] * self.a

    def on(self, frame, top, strength):
        """Its row's upper edge at this height."""
        y = top + self.y; i = int(np.floor(y)); part = y - i
        a, c = self.a, self.c
        if part > 0.01:   # between two rows of points
            m = np.float32([[1, 0, 0], [0, 1, part]])
            a = cv2.warpAffine(a, m, (self.w, self.h))[..., None]; c = cv2.warpAffine(c, m, (self.w, self.h))
        y0, y1 = max(0, i), min(frame.shape[0], i + self.h)
        if y1 <= y0: return
        a, c = a[y0 - i:y1 - i], c[y0 - i:y1 - i]
        there = frame[y0:y1, self.x:self.x + self.w]
        there[:] = np.clip(there * (1 - a * strength) + c * strength + 0.5, 0, 255).astype(np.uint8)


def frames(path, size):
    p = subprocess.Popen(['ffmpeg', '-v', 'error', '-i', str(path), '-f', 'rawvideo', '-pix_fmt', 'bgr24', '-'], stdout=subprocess.PIPE)
    n = size[0] * size[1] * 3
    while len(b := p.stdout.read(n)) == n: yield np.frombuffer(b, np.uint8).reshape(size[1], size[0], 3).copy()
    p.wait()


def scenes(folder, size):
    """Every frame of the film: a scene fades in over the end of the one before."""
    left = []
    for name, seconds in SCENES:
        it = frames(folder / f'film-{name}.mp4', size)
        for i in range(round(seconds * FPS)):
            f = next(it)
            if i < len(left):
                u = (i + 1) / (len(left) + 1); u = u * u * (3 - 2 * u)
                f = cv2.addWeighted(f, u, left[i], 1 - u, 0)
            yield f
        left = [f for f in it][:OVER]


def words(folder, k):
    said = []
    for scene, name, a, b in SAID:
        kind = WORDS[name][0]
        title, line = (Stamp(folder / f'{name}-{x}.png', k) for x in ('title', 'line'))
        t0 = STARTS[scene]
        if kind == 'mid': at = (740 if name == 'ghost' else 560) * k - title.top; under = at + title.bottom + 34 * k - line.top
        else: at = 360 * k - title.top; under = at + title.bottom + 34 * k - line.top
        said.append((t0 + a, min(LENGTH + 9, t0 + b), title, at, line, under))
    return said


def film(folder, words_folder, out, stills=()):
    probe = subprocess.run(['ffprobe', '-v', 'error', '-select_streams', 'v', '-show_entries', 'stream=width,height', '-of', 'csv=p=0', str(folder / 'film-home.mp4')], capture_output=True, text=True).stdout
    size = tuple(int(v) for v in probe.strip().split(',')[:2]); k = size[0] / 1920
    said = words(words_folder, k)
    keys = [Stamp(words_folder / f'key-{x}.png', k) for x in ('up', 'down')]
    tabs = next(w for w, s in zip(said, SAID) if s[1] == 'tabs')
    key_top = tabs[5] + tabs[4].bottom + 56 * k - keys[0].top
    if not stills:
        part = out.with_name('part-' + out.name)
        enc = subprocess.Popen(['ffmpeg', '-y', '-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'bgr24', '-s', f'{size[0]}x{size[1]}', '-r', str(FPS), '-i', '-', '-i', str(folder / 'sound.wav'),
                                '-vf', 'scale=out_color_matrix=bt709:out_range=tv,format=yuv420p', '-c:v', 'libx264', '-crf', '17', '-preset', 'medium', '-tune', 'animation',
                                '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-c:a', 'aac', '-b:a', '192k', '-movflags', '+faststart', '-shortest', str(part)], stdin=subprocess.PIPE)
    for i, f in enumerate(scenes(folder, size)):
        t = i / FPS
        if stills and not any(abs(t - s) < 0.5 / FPS for s in stills): continue
        for a, b, title, at, line, under in said:
            if not a <= t < b + 0.25: continue
            gone = min(1, max(0, (t - b) / 0.25))
            for s, y, late in ((title, at, 0), (line, under, 0.12)):
                u = ease((t - a - late) / 0.5)
                if u > 0: s.on(f, y + (1 - u) * 22 * k, u * (1 - gone))
        shown = min(1, max(0, (t - tabs[0] - 0.2) / 0.3)) * (1 - min(1, max(0, (t - tabs[1]) / 0.25)))
        if shown > 0: keys[any(0 <= t - x < 0.17 for x in TURNS)].on(f, key_top, shown)
        dark = min(1, (i + 1) / (0.3 * FPS)) * min(1, max(0, (LENGTH - t - 1 / FPS) / 0.7))
        if dark < 1: f = cv2.convertScaleAbs(f, alpha=dark)
        if stills: cv2.imwrite(str(out.with_name(f'still-{t:05.2f}.png')), f)
        else: enc.stdin.write(f.tobytes())
    if stills: return
    enc.stdin.close()
    assert enc.wait() == 0
    part.rename(out)


def sound(folder):
    log = (folder / 'log.txt').read_text(encoding='utf-8', errors='replace')
    clicks, scene = [], None
    # the log of each scene ends with its name: its clicks come before
    held = []
    for line in log.splitlines():
        if m := re.search(r'film: click at ([\d.,]+)', line): held.append(float(m[1].replace(',', '.')))
        if m := re.search(r'film: (\w+): \d+ frames', line): clicks += [STARTS[m[1]] + c for c in held]; held = []
    cues = dict(length=LENGTH, end=STARTS['end'], start=3.6, swells=[3.6, STARTS['looks'], STARTS['end']], quiet=[[STARTS['timer'] + 4.6, STARTS['timer'] + 8.4]],
                full=[[STARTS['tabs'], STARTS['tabs'] + 7.2], [STARTS['looks'], STARTS['looks'] + 10.8]],
                level=[[0, 1], [RINGS - 0.25, 1], [RINGS, 0.3], [RINGS + 1.7, 0.3], [RINGS + 2.6, 1], [LENGTH, 1]], clicks=clicks, keys=TURNS)
    (folder / 'cues.json').write_text(json.dumps(cues))
    x = music.make(cues)
    x *= 0.5 / np.abs(x).max()
    ring = np.fromfile(folder / 'timer.f32', '<f4').reshape(-1, 2)
    ring = resample_poly(ring, 160, 147, axis=0)
    at = int(RINGS * music.RATE); n = min(len(ring), len(x) - at)
    x[at:at + n] += ring[:n] * 0.42 / np.abs(ring).max()
    music.save(str(folder / 'sound.wav'), x)
    print(f'{len(clicks)} clicks, loudest {np.abs(x).max():.2f}')


if __name__ == '__main__':
    folder, words_folder, out = (pathlib.Path(p) for p in sys.argv[1:4])
    stills = [round(float(s) * FPS) / FPS for s in sys.argv[4:]]
    if not stills: sound(folder)
    film(folder, words_folder, out, stills)
