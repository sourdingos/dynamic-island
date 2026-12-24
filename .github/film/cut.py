"""A film put together: the scenes one into another, the words over them, the music under them.
cut.py <own5 or own8: the film> <folder with film-*.mp4, its .f32 and log.txt> <folder with the words (words.py)> <out.mp4> [stills: seconds to look at instead]"""
import importlib, json, pathlib, re, subprocess, sys
import cv2
import numpy as np
from scipy.signal import resample_poly

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import music
from words import ROW

FPS, OVER = 30, 8


def scene_starts(film):
    at, starts = 0, {}
    for name, seconds in film.SCENES: starts[name] = round(at, 3); at += seconds
    return starts, round(at, 3)


def ease(u): u = min(1, max(0, u)); return 1 - (1 - u) ** 3


class Stamp:
    """A picture with a see-through ground, only as large as what is on it."""
    def __init__(self, path, k):
        p = cv2.imread(str(path), cv2.IMREAD_UNCHANGED)
        if k != 1: p = cv2.resize(p, None, fx=k, fy=k, interpolation=cv2.INTER_AREA)
        x, y, w, h = cv2.boundingRect((p[..., 3] > 0).astype(np.uint8))
        self.x, self.y, self.w, self.h = x, y, w, h
        p = cv2.cvtColor(p, cv2.COLOR_BGRA2RGBA)[y:y + h, x:x + w].astype(np.float32)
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
    p = subprocess.Popen(['ffmpeg', '-v', 'error', '-i', str(path), '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-'], stdout=subprocess.PIPE)
    n = size[0] * size[1] * 3
    while len(b := p.stdout.read(n)) == n: yield np.frombuffer(b, np.uint8).reshape(size[1], size[0], 3).copy()
    p.wait()


def scenes(film, folder, size, stills):
    """Every frame of the film and its time: a scene fades in over the end of the one before. Of the stills only the scenes they are in."""
    left = []
    for name, seconds in film.SCENES:
        start = round(scene_starts(film)[0][name] * FPS); n = round(seconds * FPS)
        if stills and not any(start - 1 <= s * FPS < start + n + 1 for s in stills): left = []; continue
        it = frames(folder / f'film-{name}.mp4', size)
        for i in range(n):
            f = next(it)
            if i < len(left):
                u = (i + 1) / (len(left) + 1); u = u * u * (3 - 2 * u)
                f = cv2.addWeighted(f, u, left[i], 1 - u, 0)
            yield (start + i) / FPS, f
        left = [f for f in it][:OVER]


def words(film, folder, k):
    """Each piece of the words: from when to when, its row's upper edge, how late it comes, its picture (and the pressed one, of a key)."""
    starts, said = scene_starts(film)[0], []
    pressed = [starts[film.TAB[0]] + s for s in film.TAB[1]] if film.TAB else []
    for scene, name, a, b, *only in film.SAID:
        top = (460 - ROW / 2 if film.WORDS[name][0] == 'left' else 725 if name in film.LOWER else 545) * k   # beside the open island, or under the capsule
        for i, x in enumerate(only or ('title', 'line')):
            said.append((starts[scene] + a, starts[scene] + b, top, 0 if only else 0.12 * i, Stamp(folder / f'{name}-{x}.png', k), None, ()))
        if film.TAB and name == film.TAB[0]:
            said.append((starts[scene] + a, starts[scene] + b, top, 0.24, Stamp(folder / f'{name}-key.png', k), Stamp(folder / f'{name}-down.png', k), pressed))
    return said


def cut(film, folder, words_folder, out, stills=()):
    probe = subprocess.run(['ffprobe', '-v', 'error', '-select_streams', 'v', '-show_entries', 'stream=width,height', '-of', 'csv=p=0', str(folder / f'film-{film.SCENES[0][0]}.mp4')], capture_output=True, text=True).stdout
    size = tuple(int(v) for v in probe.strip().split(',')[:2]); k = size[0] / 1920
    said = words(film, words_folder, k)
    length = scene_starts(film)[1]
    # a hair of noise, the same in every frame: soft slopes of colour keep from showing steps
    grain = np.rint(np.random.default_rng(3).normal(0, 0.9, (size[1], size[0], 1))).astype(np.int8).repeat(3, 2)
    lighter, darker = np.maximum(grain, 0).astype(np.uint8), np.maximum(-grain, 0).astype(np.uint8)
    if not stills:
        unfinished = out.with_name('part-' + out.name)
        enc = subprocess.Popen(['ffmpeg', '-y', '-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{size[0]}x{size[1]}', '-r', str(FPS), '-i', '-', '-i', str(folder / 'sound.wav'),
                                '-vf', 'scale=out_color_matrix=bt709:out_range=tv,format=yuv420p', '-c:v', 'libx264', '-crf', '18', '-preset', 'medium', '-x264-params', 'aq-mode=3:aq-strength=1.0:deblock=-1,-1',
                                '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-c:a', 'aac', '-b:a', '192k', '-movflags', '+faststart', '-shortest', str(unfinished)], stdin=subprocess.PIPE)
    for t, f in scenes(film, folder, size, stills):
        if stills and not any(abs(t - s) < 0.5 / FPS for s in stills): continue
        for a, b, top, late, part, down, pressed in said:
            if not a <= t < b + 0.25: continue
            if down and any(0 <= t - x < 0.17 for x in pressed): part = down   # the key goes down
            u = ease((t - a - late) / 0.5)
            if u > 0: part.on(f, top + (1 - u) * 22 * k, u * (1 - min(1, max(0, (t - b) / 0.25))))
        f = cv2.subtract(cv2.add(f, lighter), darker)
        dark = min(1, max(0, (length - t - 1 / FPS) / 0.7))
        if dark < 1: f = cv2.convertScaleAbs(f, alpha=dark)
        if stills: cv2.imwrite(str(out.with_name(f'still-{t:05.2f}.png')), cv2.cvtColor(f, cv2.COLOR_RGB2BGR))
        else: enc.stdin.write(f.tobytes())
    if stills: return
    enc.stdin.close()
    assert enc.wait() == 0
    unfinished.rename(out)


def sound(film, folder):
    starts, length = scene_starts(film)
    at = lambda place: round(starts[place[0]] + place[1], 3)
    log = (folder / 'log.txt').read_text(encoding='utf-8', errors='replace')
    # the log of each scene ends with its name: what is heard in it comes before
    heard, held = dict(click=[], key=[], shot=[]), []
    for line in log.splitlines():
        if m := re.search(r'film: (click|key|shot) at ([\d.,]+)', line): held.append((m[1], float(m[2].replace(',', '.'))))
        if m := re.search(r'film: (\w+): \d+ frames', line):
            for what, second in held: heard[what].append(round(starts[m[1]] + second, 3))
            held = []
    file, scene, second, loud, under, for_ = film.OWN_SOUND
    own = at((scene, second))
    cues = dict(length=length, end=at(film.END), start=at(film.START), swells=[at(p) for p in film.SWELLS], quiet=[[at(a), at(b)] for a, b in film.QUIET], full=[[at(a), at(b)] for a, b in film.FULL],
                level=[[0, 1], [own - 0.25, 1], [own, under], [own + for_, under], [own + for_ + 0.9, 1], [length, 1]],
                clicks=heard['click'], keys=[at((film.TAB[0], s)) for s in film.TAB[1]] if film.TAB else [], typed=heard['key'], shots=heard['shot'], tune=film.TUNE)
    (folder / 'cues.json').write_text(json.dumps(cues))
    x = music.make(cues)
    x *= 0.5 / np.abs(x).max()
    ring = resample_poly(np.fromfile(folder / file, '<f4').reshape(-1, 2), 160, 147, axis=0)
    i = int(own * music.RATE); n = min(len(ring), len(x) - i)
    x[i:i + n] += ring[:n] * loud / np.abs(ring).max()
    music.save(str(folder / 'sound.wav'), x)
    print(f"{len(heard['click'])} clicks, {len(heard['key'])} letters, loudest {np.abs(x).max():.2f}")


if __name__ == '__main__':
    film = importlib.import_module(sys.argv[1])
    folder, words_folder, out = (pathlib.Path(p) for p in sys.argv[2:5])
    stills = [round(float(s) * FPS) / FPS for s in sys.argv[5:]]
    if not stills: sound(film, folder)
    cut(film, folder, words_folder, out, stills)
