"""Covers for the made-up games and titles of the film: each drawn as SVG by a browser, nobody's in particular.
covers.py <folder with @fontsource packages, unpacked> <out folder>"""
import math, pathlib, random, subprocess, sys

W, H = 420, 580
FONTS = dict(russo='russo-one', yeseva='yeseva-one', dela='dela-gothic-one', oswald='oswald', lobster='lobster', marck='marck-script', ruslan='ruslan-display', playfair='playfair-display',
             rubik='rubik-mono-one', kelly='kelly-slab', cormorant='cormorant', tektur='tektur', poiret='poiret-one', unbounded='unbounded', pacifico='pacifico', neucha='neucha', alegreya='alegreya-sc')
WEIGHT = dict(oswald=600, playfair=700, cormorant=700, tektur=700, unbounded=800, alegreya=800)
_n = 0


def uid():
    global _n; _n += 1; return f'i{_n}'


def fade(stops, x1=0, y1=0, x2=0, y2=1):
    i = uid()
    s = ''.join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o, c, a in [(t + (1,))[:3] for t in stops])
    return f'<linearGradient id="{i}" x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}">{s}</linearGradient>', f'url(#{i})'


def sky(*colours, at=None):
    at = at or [k / (len(colours) - 1) for k in range(len(colours))]
    d, u = fade(list(zip(at, colours)))
    return f'{d}<rect width="{W}" height="{H}" fill="{u}"/>'


def rect(x, y, w, h, fill, r=0, more=''): return f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{r}" fill="{fill}" {more}/>'
def disc(x, y, r, fill, more=''): return f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r:.1f}" fill="{fill}" {more}/>'
def oval(x, y, a, b, fill, more=''): return f'<ellipse cx="{x:.1f}" cy="{y:.1f}" rx="{a:.1f}" ry="{b:.1f}" fill="{fill}" {more}/>'
def path(d, fill='none', more=''): return f'<path d="{d}" fill="{fill}" {more}/>'
def poly(points, fill, more=''): return f'<polygon points="{" ".join(f"{x:.1f},{y:.1f}" for x, y in points)}" fill="{fill}" {more}/>'
def line(x1, y1, x2, y2, ink, w=2, more=''): return f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{ink}" stroke-width="{w}" {more}/>'
def group(inner, more=''): return f'<g {more}>{inner}</g>'


def glow(x, y, r, colour, strength=0.8):
    i = uid()
    return (f'<radialGradient id="{i}"><stop offset="0" stop-color="{colour}" stop-opacity="{strength}"/><stop offset=".45" stop-color="{colour}" stop-opacity="{strength * .38}"/>'
            f'<stop offset="1" stop-color="{colour}" stop-opacity="0"/></radialGradient><circle cx="{x}" cy="{y}" r="{r}" fill="url(#{i})"/>')


def ridge(y, high, seed, fill, steps=6, rough=0.55, below=None):
    """A line of hills: halved again and again, each time a little less wild."""
    rnd = random.Random(seed); p = [rnd.uniform(-1, 1) for _ in range(3)]; a = 1.0
    for _ in range(steps):
        a *= rough; q = []
        for u, v in zip(p, p[1:]): q += [u, (u + v) / 2 + rnd.uniform(-a, a)]
        p = q + [p[-1]]
    pts = [(W * i / (len(p) - 1), y - v * high) for i, v in enumerate(p)]
    return poly([(0, below or H)] + pts + [(W, below or H)], fill)


def stars(n, seed, to=H * .6, ink='#fff', big=1.7):
    rnd = random.Random(seed)
    return ''.join(disc(rnd.uniform(0, W), rnd.uniform(0, to), rnd.uniform(.5, big), ink, f'opacity="{rnd.uniform(.35, 1):.2f}"') for _ in range(n))


def houses(y, seed, fill, least, most, wide=(26, 58), lit=None, chance=.3, roofs=False):
    rnd = random.Random(seed); s = ''; x = -10
    while x < W + 10:
        w, h = rnd.uniform(*wide), rnd.uniform(least, most)
        s += rect(x, y - h, w + 1, h + H - y, fill)
        if roofs: s += poly([(x - 5, y - h + 1), (x + w / 2, y - h - w * .5), (x + w + 5, y - h + 1)], fill)
        if lit:
            for i in range(int(w // 11)):
                for j in range(int(h // 15)):
                    if rnd.random() < chance: s += rect(x + 5 + i * 11, y - h + 9 + j * 15, 5, 7, lit, 1, f'opacity="{rnd.uniform(.5, 1):.2f}"')
        x += w + rnd.choice([0, 0, 3])
    return s


def words(text, y, size, font, fill='#fff', x=W / 2, anchor='middle', spacing=0, gap=1.04, more='', shade=True):
    rows = text.split('\n')
    t = ''.join(f'<tspan x="{x}" dy="{0 if i == 0 else size * gap:.1f}">{r}</tspan>' for i, r in enumerate(rows))
    dark = 'paint-order:stroke;filter:drop-shadow(0 2px 7px rgba(0,0,0,.45));' if shade else ''
    return f'<text x="{x}" y="{y}" font-size="{size}" text-anchor="{anchor}" fill="{fill}" style="font-family:{font};font-weight:{WEIGHT.get(font, 400)};letter-spacing:{spacing}px;{dark}" {more}>{t}</text>'


def sword(x, y, long, k=1.0, blade='#e9edf2', shade='#8f9aa8', hilt='#c99a4b'):
    """Point down, its guard at y."""
    w = 9 * k
    return (poly([(x - w, y), (x, y), (x, y + long), (x - w * .55, y + long - 22 * k)], blade) + poly([(x, y), (x + w, y), (x + w * .55, y + long - 22 * k), (x, y + long)], shade)
            + rect(x - 34 * k, y - 8 * k, 68 * k, 10 * k, hilt, 5 * k) + rect(x - 5 * k, y - 50 * k, 10 * k, 44 * k, '#4a2f1f', 3) + disc(x, y - 55 * k, 9 * k, hilt))


# ------------------------------------------------------------------ the games

def ash_knight():
    s = sky('#1b0f12', '#5c1f1c', '#c9552b', '#f4b46a') + glow(210, 300, 230, '#ffd9a0', .8) + disc(210, 296, 92, '#ffe7c4')
    s += ridge(400, 46, 4, '#7c2c22') + ridge(446, 40, 9, '#451a1c') + ridge(500, 26, 21, '#160b10')
    s += path('M214 292 C 262 286, 300 318, 352 300 C 334 326, 342 340, 366 352 C 316 360, 284 338, 252 352 C 236 340, 224 322, 214 318 Z', '#a5212b')
    s += sword(210, 306, 190, 1.25, '#d8dde6', '#77808f', '#d2a04e')
    s += ridge(520, 20, 3, '#0b0609')
    rnd = random.Random(5)
    s += ''.join(disc(rnd.uniform(20, 400), rnd.uniform(130, 520), rnd.uniform(.8, 2.8), '#ffb35c', f'opacity="{rnd.uniform(.4, 1):.2f}"') for _ in range(60))
    return s + words('ПЕПЕЛЬНЫЙ', 82, 45, 'alegreya', '#ffe9cf', spacing=4) + words('РЫЦАРЬ', 132, 45, 'alegreya', '#ffe9cf', spacing=10)


def orbit_tram():
    s = sky('#071a2c', '#0d3b52', '#12616a') + stars(120, 2, H)
    s += glow(300, 200, 210, '#ffb980', .5) + disc(300, 196, 104, '#f08a5d') + path('M197 180 a104 104 0 0 0 206 34 q -90 34 -206 -34', '#d2653f', 'opacity=".55"')
    s += path('M196 210 q 100 44 208 -20', 'none', 'stroke="#ffd6b0" stroke-width="7" opacity=".5"')
    s += oval(300, 200, 176, 34, 'none', 'stroke="#ffe3c2" stroke-width="9" opacity=".85" transform="rotate(-16 300 200)"')
    s += path('M212 150 a104 104 0 0 1 172 -16 q -70 26 -172 16', '#f7a879', 'opacity=".8"')
    s += path('M-20 520 C 90 470, 190 380, 250 300 S 380 150, 470 120', 'none', 'stroke="#9be7e0" stroke-width="5"') + path('M-20 540 C 100 486, 206 392, 268 308 S 396 164, 470 140', 'none', 'stroke="#4fb3ad" stroke-width="3"')
    tram = rect(-92, -72, 184, 78, '#ffe9c9', 20) + rect(-92, -22, 184, 28, '#e4573d', 10) + ''.join(rect(-78 + i * 41, -60, 32, 30, '#17323f', 6) + rect(-78 + i * 41, -60, 32, 14, '#ffd37a', 6, 'opacity=".9"') for i in range(4))
    tram += disc(-52, 10, 10, '#17323f') + disc(52, 10, 10, '#17323f') + line(-10, -72, 14, -100, '#9be7e0', 4) + line(-8, -100, 40, -100, '#9be7e0', 4)
    s += group(glow(0, -30, 150, '#ffd37a', .45) + tram, 'transform="translate(156 404) rotate(-38)"')
    return s + words('ОРБИТАЛЬНЫЙ\nТРАМВАЙ', 506, 37, 'unbounded', '#fff', gap=1.1)


def last_light():
    d, u = fade([(0, '#fff3c0', .85), (1, '#fff3c0', 0)], 0, 0, 1, 0)
    e, v = fade([(0, '#fff3c0', .7), (1, '#fff3c0', 0)], 1, 0, 0, 0)
    s = sky('#0a1430', '#1d3a66', '#3f6f93', at=[0, .55, .8]) + stars(90, 8, 300) + d + e
    s += poly([(226, 206), (470, 110), (470, 250), (226, 218)], u) + poly([(214, 206), (-60, 150), (-60, 262), (214, 218)], v)
    s += ridge(418, 12, 6, '#20466b') + rect(0, 420, W, 200, '#17365a')
    s += ''.join(path(f'M{-30 + (i * 67) % 90} {438 + i * 15} q 40 -9 80 0 t 80 0 t 80 0 t 80 0 t 80 0 t 80 0', 'none', f'stroke="#7fb4d0" stroke-width="2.4" opacity="{.55 - i * .045:.2f}"') for i in range(9))
    s += poly([(140, 470), (168, 420), (206, 404), (262, 410), (300, 446), (318, 474)], '#0b1a30')
    s += poly([(196, 412), (206, 236), (234, 236), (244, 412)], '#f4efe6') + ''.join(poly([(196 + (k * 1.42), 412 - k * 25), (244 - k * 1.42, 412 - k * 25), (243 - k * 1.42, 397 - k * 25), (197 + k * 1.42, 397 - k * 25)], '#c8463c') for k in (1, 3, 5))
    s += rect(200, 228, 40, 9, '#22334d', 2) + rect(208, 200, 24, 28, '#ffe9a6', 3) + poly([(202, 201), (220, 182), (238, 201)], '#c8463c') + glow(220, 212, 80, '#fff0b8', .95)
    return s + words('Последний', 78, 54, 'yeseva', '#fff6df') + words('маяк', 134, 60, 'yeseva', '#fff6df')


def roof_race():
    s = sky('#2b0b4a', '#8e1c78', '#ff5b6e', '#ffc06a') + disc(300, 250, 86, '#ffe08a') + ''.join(rect(200, 262 + i * 15, 200, 3 + i * 1.6, '#ff6f6c') for i in range(5))
    s += group(houses(410, 3, '#5a1766', 60, 200, (30, 56)), 'opacity=".85"') + houses(470, 12, '#2a0d3f', 50, 170, (44, 86), '#ffd76b', .28)
    s += path('M-20 420 L 70 392 L 96 336 L 176 330 L 214 384 L 286 372 L 322 300 L 440 276', 'none', 'stroke="#19f0e0" stroke-width="16" opacity=".28" stroke-linejoin="round"')
    s += path('M-20 420 L 70 392 L 96 336 L 176 330 L 214 384 L 286 372 L 322 300 L 440 276', 'none', 'stroke="#aafff6" stroke-width="5" stroke-linejoin="round"')
    man = disc(6, -46, 9, '#0f0620') + path('M2 -36 L 12 -10 L -10 12 L -26 8 M 12 -10 L 26 4 L 20 24 M 4 -30 L 24 -22 L 34 -34 M 4 -30 L -14 -24 L -22 -36', 'none', 'stroke="#0f0620" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"')
    s += group(man, 'transform="translate(330 268) rotate(8)"')
    return s + words('ГОНКИ\nПО КРЫШАМ', 500, 47, 'russo', '#fff', more='transform="translate(74 0) skewX(-9)"', gap=1.0)


def moon_farm():
    s = sky('#0b1026', '#1c2550', '#3a3f78') + stars(110, 4, 380) + glow(116, 150, 130, '#8fd0ff', .55) + disc(116, 150, 62, '#3f8fd6')
    s += path('M66 122 q 26 -22 52 -8 q 12 16 -8 24 q -30 6 -44 -16 M108 172 q 30 -16 58 -2 q -8 30 -36 38 q -22 -10 -22 -36', '#74c99a') + path('M64 158 a62 62 0 0 0 100 32 a72 72 0 0 1 -100 -32', '#1b4d86', 'opacity=".5"')
    s += ridge(372, 26, 15, '#8a8fb0') + ridge(410, 18, 6, '#c9cbdc', rough=.45)
    s += ''.join(oval(x, y, a, a * .32, '#a9acc4') + oval(x + 3, y + 2, a * .8, a * .22, '#8f93b0') for x, y, a in ((52, 440, 26), (372, 452, 34), (330, 520, 22), (90, 538, 36)))
    s += path('M120 446 a 98 98 0 0 1 196 0 Z', '#bfe9ff', 'opacity=".38"') + path('M120 446 a 98 98 0 0 1 196 0', 'none', 'stroke="#eafaff" stroke-width="5"') + path('M218 348 V 446 M150 380 Q 218 420 288 380', 'none', 'stroke="#eafaff" stroke-width="2.5" opacity=".7"')
    for i, x in enumerate(range(140, 300, 22)): s += path(f'M{x} 446 q -3 -{26 + i % 3 * 9} 2 -{38 + i % 3 * 10}', 'none', 'stroke="#3f9b52" stroke-width="4"') + oval(x - 7, 424 - i % 3 * 8, 9, 5, '#62c46b', f'transform="rotate(28 {x - 7} {424 - i % 3 * 8})"') + oval(x + 9, 418 - i % 3 * 9, 9, 5, '#7ed97f', f'transform="rotate(-28 {x + 9} {418 - i % 3 * 9})"') + disc(x + 2, 404 - i % 3 * 10, 6, ['#ff7a5c', '#ffd15c', '#ff9f6e'][i % 3])
    s += rect(110, 444, 216, 12, '#5d6388', 6)
    return s + words('ФЕРМА\nНА ЛУНЕ', 494, 44, 'rubik', '#2a2f52', shade=False, gap=1.06)


def dawn_station():
    s = sky('#03050c', '#0b1426', '#1c2a44') + stars(160, 11, 420)
    s += oval(210, 700, 420, 300, '#071224') + oval(210, 700, 420, 300, 'none', 'stroke="#ffb36b" stroke-width="5"') + glow(300, 420, 190, '#ff9a4d', .85) + disc(300, 418, 20, '#fff1d8') + glow(300, 418, 70, '#fff1d8', .9)
    ring = oval(0, 0, 122, 44, 'none', 'stroke="#cfd8e6" stroke-width="17"') + oval(0, 0, 122, 44, 'none', 'stroke="#5c6a83" stroke-width="5"')
    ring += ''.join(line(0, 0, 120 * math.cos(a), 43 * math.sin(a), '#9fadc2', 6) for a in (0.35, 1.5, 2.6, 3.5, 4.65, 5.75)) + ''.join(rect(122 * math.cos(a) - 4, 44 * math.sin(a) - 3, 8, 6, '#ffd37a', 2) for a in [k * .42 for k in range(15)])
    ring += rect(-17, -84, 34, 168, '#e6ebf3', 12) + rect(-17, -30, 34, 9, '#e8663c') + rect(-17, 26, 34, 9, '#e8663c') + rect(-6, -128, 12, 50, '#9fadc2', 4) + rect(-74, -120, 60, 26, '#2f5fa8', 3) + rect(14, -120, 60, 26, '#2f5fa8', 3)
    s += group(ring, 'transform="translate(186 262) rotate(-22) scale(1.12)"')
    return s + words('СТАНЦИЯ', 516, 40, 'tektur', '#ffe7cd', spacing=9) + words('ЗАРЯ', 558, 40, 'tektur', '#ff9a4d', spacing=24)


def quiet_port():
    s = sky('#f6c9a8', '#ee9a8c', '#8a6aa0', '#3d3f74', at=[0, .35, .62, .8]) + disc(130, 236, 44, '#fff0d2') + glow(130, 236, 130, '#ffe2b8', .6)
    s += ridge(352, 14, 8, '#6c5a92', below=372) + rect(0, 368, W, 220, '#34386b')
    for x, k in ((262, 1), (352, .8)):
        s += path(f'M{x} 372 L{x} {372 - 168 * k} M{x + 30 * k} 372 L{x + 30 * k} {372 - 168 * k} M{x - 92 * k} {372 - 148 * k} L{x + 62 * k} {372 - 148 * k} M{x + 15 * k} {372 - 196 * k} L{x - 88 * k} {372 - 148 * k} M{x + 15 * k} {372 - 196 * k} L{x + 60 * k} {372 - 148 * k} M{x - 66 * k} {372 - 148 * k} L{x - 66 * k} {372 - 92 * k}', 'none', f'stroke="#2a2550" stroke-width="{6 * k}"')
        s += rect(x - 80 * k, 372 - 92 * k, 30 * k, 18 * k, '#c4505c')
    s += path('M30 398 L 176 398 L 160 426 L 46 426 Z', '#1d1c40') + rect(66, 372, 50, 27, '#f3e3cf') + rect(74, 380, 9, 9, '#ffc65c') + rect(92, 380, 9, 9, '#ffc65c') + rect(104, 350, 8, 24, '#c4505c')
    s += ''.join(rect(40 + (i * 53) % 330, 440 + (i * 37) % 120, 30 + (i * 17) % 60, 3, '#f3b6a4', 1.5, f'opacity="{.65 - i * .022:.2f}"') for i in range(24))
    return s + words('ТИХИЙ ПОРТ', 90, 53, 'oswald', '#4a2f5e', spacing=6, shade=False)


def dream_archive():
    s = sky('#1a1040', '#4b2a86', '#9c5fb8', '#f0a8c0') + stars(110, 17, 330)
    s += ''.join(oval(x, y, a, a * .34, c, f'opacity="{o}"') for x, y, a, c, o in ((60, 448, 120, '#e9b7dd', .9), (350, 430, 130, '#d99bd0', .8), (210, 500, 210, '#f7d3e4', .95), (40, 540, 150, '#fbe5ee', 1), (380, 545, 170, '#fbe5ee', 1)))
    d, u = fade([(0, '#fff8df', .8), (1, '#fff8df', 0)])
    s += d + poly([(166, 420), (254, 420), (330, 580), (90, 580)], u) + glow(210, 330, 170, '#ffeeb8', .85) + path('M158 424 V 288 a52 52 0 0 1 104 0 V 424 Z', '#3a1f6b') + path('M168 424 V 290 a42 42 0 0 1 84 0 V 424 Z', '#fffbe8')
    s += ''.join(rect(168 + (i % 5) * 17, 316 + (i // 5) * 27, 11, 20, ['#c98bd8', '#8f7ee0', '#f2a0b8', '#f6c98a'][i % 4], 1.5, 'opacity=".62"') for i in range(20)) + path('M248 240 a26 26 0 1 0 22 44 a32 32 0 0 1 -22 -44', '#fff3c6', 'transform="translate(82 26) scale(.9)"')
    s += rect(140, 424, 140, 9, '#e9d6f2', 3) + rect(126, 436, 168, 9, '#d9bfe8', 3)
    return s + words('архив', 104, 74, 'poiret', '#fff', spacing=4) + words('снов', 172, 74, 'poiret', '#fff', spacing=12)


def smith():
    s = sky('#120a08', '#2c130c', '#0d0706') + glow(210, 330, 260, '#ff7a1f', .75) + glow(210, 320, 110, '#ffd98a', .9)
    s += path('M92 352 h 206 q 40 0 60 -28 v 40 q -30 26 -92 30 l -14 44 h 34 v 26 H 134 v -26 h 34 l -14 -46 q -46 -4 -62 -40 Z', '#1b1412') + path('M92 352 h 206 q 40 0 60 -28 v 7 q -22 28 -62 28 H 94 Z', '#6d4a35')
    s += rect(150, 330, 130, 16, '#ff9d3c', 6) + rect(160, 332, 92, 8, '#fff0b0', 4)
    s += group(rect(-9, -150, 18, 170, '#7a4a28', 6) + rect(-48, 10, 96, 48, '#4b5058', 8) + rect(-48, 10, 96, 12, '#8a919c', 6), 'transform="translate(268 226) rotate(-28)"')
    rnd = random.Random(9)
    for _ in range(80):
        a, r = rnd.uniform(math.pi * 1.02, math.pi * 1.98), rnd.uniform(26, 200); x, y = 214 + math.cos(a) * r, 330 + math.sin(a) * r * .86
        s += line(x, y, x - math.cos(a) * rnd.uniform(4, 17), y - math.sin(a) * rnd.uniform(4, 15), rnd.choice(['#ffd47a', '#ff9a3c', '#fff2c4']), rnd.uniform(1.2, 3), 'stroke-linecap="round"')
    return s + words('КУЗНЕЦ', 532, 66, 'kelly', '#ffd9a6', spacing=5)


def night_express():
    s = sky('#070d22', '#14264d', '#2f4d78') + stars(100, 23, 280) + path('M352 176 a32 32 0 1 0 30 50 a38 38 0 0 1 -30 -50', '#f4ecd2') + ridge(330, 48, 5, '#132444') + ridge(368, 30, 18, '#0c1830')
    s += ''.join(line(210, 330, x, 600, '#66789a', 3.4) for x in (90, 330)) + ''.join(rect(210 - 14 - k * k * 2.1, 352 + k * k * 3.4, 28 + k * k * 4.2, 3 + k * .9, '#3b2c2a') for k in range(1, 9)) + ''.join(line(210, 330, x, 600, '#a9b8d2', 3.4) for x in (112, 308))
    d, u = fade([(0, '#ffe9a8', .85), (1, '#ffe9a8', 0)])
    s += d + poly([(190, 372), (230, 372), (372, 590), (48, 590)], u)
    s += path('M144 404 V 270 q 0 -46 66 -46 t 66 46 V 404 Z', '#8e2331') + path('M144 404 V 270 q 0 -46 66 -46 V 404 Z', '#b23140') + rect(160, 262, 100, 46, '#0c1830', 8) + rect(160, 262, 48, 46, '#22406e', 8) + rect(144, 346, 132, 8, '#e8c46a') + rect(150, 404, 120, 18, '#1a1420', 4)
    s += glow(210, 372, 92, '#fff1be', 1) + disc(210, 372, 14, '#fffbe6') + disc(168, 330, 7, '#ffe9a8') + disc(252, 330, 7, '#ffe9a8')
    return s + words('Ночной', 84, 58, 'playfair', '#f8e6b4') + words('экспресс', 140, 58, 'playfair', '#f8e6b4')


def stone_garden():
    s = sky('#efe2c8', '#e2cfaa') + disc(298, 158, 66, '#d2452f')
    for cx, cy, n, a in ((150, 372, 13, 26), (332, 486, 9, 22)):
        s += ''.join(oval(cx, cy, a + 20 * i, (a + 20 * i) * .5, 'none', f'stroke="#b99f72" stroke-width="3.4" opacity="{.95 - i * .06:.2f}"') for i in range(1, n))
    s += path('M92 380 q 4 -78 58 -84 q 52 6 58 84 q -58 22 -116 0', '#4b4a48') + path('M100 366 q 10 -56 50 -66 q -20 40 -14 84 q -28 0 -36 -18', '#6e6c68') + path('M196 392 q 2 -36 28 -38 q 26 4 26 38 q -28 10 -54 0', '#5d5b57') + path('M296 492 q 4 -48 38 -50 q 34 6 36 50 q -38 14 -74 0', '#4b4a48')
    s += path('M120 306 q 30 -20 62 6 q -24 -4 -34 8 q -14 -14 -28 -14', '#6f8f4e')
    return s + words('Сад', 96, 78, 'neucha', '#3a332a', 34, 'start', shade=False) + words('камней', 158, 62, 'neucha', '#3a332a', 34, 'start', shade=False)


def dome_city():
    s = sky('#d9efe0', '#8fcdbb', '#2f7f7c') + ridge(300, 40, 31, '#63a99c') + ridge(360, 30, 14, '#3f8a84')
    s += path('M34 470 a 176 176 0 0 1 352 0 Z', '#e8fbf2', 'opacity=".45"') + '<clipPath id="dome"><path d="M34 470 a 176 176 0 0 1 352 0 Z"/></clipPath>'
    s += group(houses(470, 6, '#1d5a60', 60, 150, (24, 42), '#fff2b0', .4) + houses(470, 19, '#113e47', 30, 96, (28, 46), '#ffd98a', .34), 'clip-path="url(#dome)"')
    s += path('M34 470 a 176 176 0 0 1 352 0', 'none', 'stroke="#fff" stroke-width="6"') + ''.join(path(f'M210 294 Q {210 + k} 350 {210 + k * 1.28} 470', 'none', 'stroke="#fff" stroke-width="2.4" opacity=".7"') for k in (-104, -52, 0, 52, 104)) + ''.join(path(f'M{210 - w} {y} Q 210 {y - q} {210 + w} {y}', 'none', 'stroke="#fff" stroke-width="2.4" opacity=".7"') for w, y, q in ((122, 344, 22), (162, 402, 22)))
    s += rect(0, 468, W, 120, '#0d343c') + rect(20, 464, 380, 10, '#e8fbf2', 5)
    return s + words('ГОРОД', 88, 60, 'dela', '#0f4a4c', shade=False, spacing=3) + words('под куполом', 136, 38, 'dela', '#0f4a4c', shade=False)


# ------------------------------------------------------------------ manga, manhwa and the like

def lantern():
    s = sky('#0b1036', '#24246a', '#5a3c86') + stars(70, 6, 420) + ridge(500, 26, 7, '#120f38') + glow(210, 300, 270, '#ffb347', .8)
    s += line(210, 0, 210, 196, '#1a1230', 5) + rect(172, 190, 76, 15, '#2a1a30', 5) + path('M160 214 q 50 -18 100 0 q 34 84 0 170 q -50 18 -100 0 q -34 -86 0 -170', '#ff9a3d') + path('M178 212 q 32 -10 64 0 q 20 86 0 174 q -32 10 -64 0 q -20 -88 0 -174', '#ffd27a') + oval(210, 300, 26, 58, '#fff6d6')
    s += ''.join(path(f'M160 {y} q 50 {-14 + i * 5.6:.1f} 100 0', 'none', 'stroke="#c4601f" stroke-width="3" opacity=".7"') for i, y in enumerate((236, 268, 300, 332, 364))) + rect(172, 390, 76, 14, '#2a1a30', 5) + ''.join(line(196 + i * 9, 404, 194 + i * 10, 446, '#c93c3c', 3) for i in range(4))
    for x, y, a in ((96, 236, -20), (326, 206, 24), (330, 376, -12), (104, 398, 30)): s += group(path('M0 0 q -20 -22 -26 -2 q 6 14 26 2 q 20 -24 26 -2 q -6 14 -26 2', '#fff0cf'), f'transform="translate({x} {y}) rotate({a})" opacity=".9"')
    return s + words('Хранитель', 506, 62, 'marck', '#fff3da') + words('фонаря', 556, 62, 'marck', '#fff3da')


def steps():
    s = sky('#ffd9a0', '#ff9d7a', '#c4566e') + disc(210, 186, 108, '#fff2d2') + ridge(300, 50, 40, '#b0506e') + ridge(346, 40, 12, '#7b3a62')
    s += rect(150, 160, 12, 72, '#7a1f2b') + rect(258, 160, 12, 72, '#7a1f2b') + path('M126 158 q 84 18 168 0 v 12 q -84 14 -168 0 Z', '#7a1f2b') + rect(142, 182, 136, 9, '#7a1f2b')
    for i in range(17):
        w, y = 52 + i * 15.5, 230 + i * 16.4 + i * i * .28
        s += rect(210 - w / 2, y, w, 9 + i * .9, '#f6dcc4') + rect(210 - w / 2, y + 8 + i * .8, w, 9 + i * .6, '#b98290')
    s += group(disc(0, -30, 7, '#2a1730') + path('M0 -24 l -10 30 h 20 Z', '#2a1730') + line(10, -20, 16, 8, '#2a1730', 3), 'transform="translate(214 412) scale(1.25)"')
    return s + words('ТЫСЯЧА', 62, 50, 'dela', '#5d1a35', shade=False) + words('СТУПЕНЕЙ', 110, 42, 'dela', '#5d1a35', shade=False)


def court_cook():
    s = sky('#7a1420', '#b8262a', '#e8693a') + ''.join(path(f'M210 330 L {210 + 700 * math.cos(a):.0f} {330 + 700 * math.sin(a):.0f} L {210 + 700 * math.cos(a + .13):.0f} {330 + 700 * math.sin(a + .13):.0f} Z', '#ffb15a', 'opacity=".22"') for a in [k * .2618 for k in range(24)])
    s += path('M160 306 q -40 -50 6 -86 q 34 -30 2 -70 M214 300 q -34 -58 12 -98 q 30 -32 0 -78 M264 306 q -26 -42 14 -80 q 26 -28 2 -60', 'none', 'stroke="#fff1dc" stroke-width="15" stroke-linecap="round" opacity=".75"')
    s += oval(210, 322, 132, 26, '#2b1a1a') + oval(210, 318, 118, 19, '#ffcf6b') + disc(168, 316, 11, '#e4573d') + disc(236, 322, 13, '#7fbf5a') + disc(204, 312, 9, '#fff1dc') + path('M78 324 q 8 130 132 134 q 124 -4 132 -134 q -60 30 -132 30 t -132 -30', '#3a2424') + path('M78 324 q 8 130 132 134 q -90 -30 -96 -118 q -22 -6 -36 -16', '#5b3a36')
    s += path('M150 398 q 60 34 120 0', 'none', 'stroke="#e0a04a" stroke-width="7" stroke-linecap="round"') + line(300, 296, 372, 170, '#f3d9b0', 9, 'stroke-linecap="round"') + line(322, 304, 396, 184, '#d9b684', 9, 'stroke-linecap="round"')
    return s + words('Повар', 96, 82, 'lobster', '#fff0d0') + words('при дворе дракона', 520, 42, 'lobster', '#fff0d0')


def fisher():
    s = sky('#0c1c3c', '#1f4a78', '#5f9fb8', at=[0, .5, 1]) + stars(60, 3, 200) + glow(210, 250, 260, '#fff3cf', .6) + disc(210, 250, 142, '#fff4d6') + ''.join(disc(x, y, r, '#ecd9ac', 'opacity=".7"') for x, y, r in ((160, 200, 22), (250, 226, 30), (196, 292, 17), (278, 304, 14), (140, 268, 12)))
    s += rect(0, 390, W, 200, '#16395e') + ''.join(rect(210 - (90 - i * 5) / 2 + (i % 3 - 1) * 9, 402 + i * 11, 90 - i * 5, 4, '#fff0c8', 2, f'opacity="{.8 - i * .045:.2f}"') for i in range(15))
    s += path('M92 384 q 74 28 160 0 q -10 34 -40 36 h -78 q -34 -4 -42 -36', '#0a1428') + path('M150 384 q 0 -38 16 -46 q 18 8 18 46', '#0a1428') + disc(166, 326, 11, '#0a1428') + path('M144 322 h 44 l -22 -16 Z', '#0a1428') + path('M176 354 Q 250 280 316 296', 'none', 'stroke="#0a1428" stroke-width="4"') + line(316, 296, 318, 432, '#0a1428', 1.6)
    return s + words('Рыбак и луна', 84, 60, 'neucha', '#fff6de')


def north_letters():
    s = sky('#cfe6f5', '#a9cfe8', '#eaf4fa') + ridge(300, 110, 51, '#8fb6d6') + ridge(360, 80, 27, '#6d98c0') + ridge(440, 46, 33, '#e9f3fb') + ridge(500, 26, 8, '#fff')
    s += path('M-10 300 C 80 210, 130 330, 220 236 S 330 176, 352 166', 'none', 'stroke="#fff" stroke-width="3.6" stroke-dasharray="3 11" stroke-linecap="round"')
    s += group(poly([(0, 0), (92, -34), (40, 34)], '#fff') + poly([(0, 0), (92, -34), (24, 12)], '#dce9f4') + poly([(24, 12), (92, -34), (40, 34)], '#b9d0e4'), 'transform="translate(300 186) rotate(-8) scale(1.1)"')
    for x, y, k in ((70, 470, 1), (110, 486, .7), (338, 482, .9), (372, 500, .6)): s += ''.join(poly([(x, y - 78 * k + i * 20 * k), (x - (14 + i * 7) * k, y - 48 * k + i * 22 * k), (x + (14 + i * 7) * k, y - 48 * k + i * 22 * k)], '#2f5a78') for i in range(3))
    s += ''.join(disc(random.Random(i).uniform(0, W), random.Random(i + 99).uniform(0, H), 2.2, '#fff', 'opacity=".9"') for i in range(60))
    return s + words('Письма', 92, 68, 'cormorant', '#274a68', shade=False) + words('с севера', 146, 58, 'cormorant', '#274a68', shade=False)


def coin_sword():
    s = f'<rect width="{W}" height="{H}" fill="#14213d"/>' + poly([(0, 0), (W, 0), (0, H)], '#fca311')
    s += disc(132, 250, 84, '#c97b12') + disc(126, 244, 84, '#ffd166') + disc(126, 244, 66, 'none', 'stroke="#c97b12" stroke-width="6"') + path('M126 206 l 11 24 26 3 -19 18 5 26 -23 -13 -23 13 5 -26 -19 -18 26 -3 Z', '#c97b12')
    s += group(sword(0, -90, 250, 1.3, '#f1f5fb', '#9fb0c8', '#fca311'), 'transform="translate(296 330) rotate(36)"')
    return s + words('МОНЕТА', 84, 62, 'russo', '#14213d', 30, 'start', shade=False) + words('И МЕЧ', 548, 62, 'russo', '#fca311', 392, 'end', shade=False)


def river_house():
    s = sky('#fbe7b2', '#f7c98a', '#d98f72') + disc(96, 170, 40, '#fff6dc') + ridge(270, 44, 61, '#a9a06a') + ridge(330, 34, 24, '#7e8f58') + ridge(400, 24, 13, '#58774a')
    for d_, w in (('M300 300 C 250 340, 380 360, 300 420 S 340 520, 250 600', 26), ('M190 330 C 150 370, 230 400, 170 450 S 190 540, 120 600', 20), ('M60 350 C 90 390, 30 430, 70 480 S 30 560, 10 600', 15)): s += path(d_, 'none', f'stroke="#bfe0e2" stroke-width="{w}" stroke-linecap="round"') + path(d_, 'none', f'stroke="#e8f8f5" stroke-width="{w / 3.4:.1f}" stroke-linecap="round" opacity=".8"')
    s += rect(232, 356, 62, 50, '#f6e6cc') + poly([(222, 360), (263, 318), (304, 360)], '#a2402f') + rect(252, 374, 18, 32, '#5a3524') + rect(276, 370, 12, 12, '#ffd15c') + rect(284, 322, 9, 22, '#7a3a2c')
    s += ''.join(disc(x, y, r, c) + rect(x - 3, y + r - 6, 6, 22, '#5a3f2a') for x, y, r, c in ((330, 366, 22, '#3f6338'), (206, 382, 17, '#4b7040'), (356, 390, 16, '#4b7040')))
    return s + words('Дом', 78, 62, 'alegreya', '#5a3420', shade=False) + words('у третьей реки', 122, 39, 'alegreya', '#5a3420', shade=False)


def blue_bus():
    s = sky('#9fdcf5', '#d9f3f7', '#fff3c4') + ''.join(oval(x, y, a, a * .36, '#fff', 'opacity=".95"') + oval(x - a * .4, y - a * .16, a * .5, a * .34, '#fff') + oval(x + a * .3, y - a * .22, a * .46, a * .36, '#fff') for x, y, a in ((92, 190, 66), (330, 230, 76), (220, 130, 0)))
    s += path('M-10 400 Q 200 300 430 380 V 600 H -10 Z', '#f4c247') + path('M-10 450 Q 200 356 430 430', 'none', 'stroke="#5b6472" stroke-width="44"') + path('M-10 450 Q 200 356 430 430', 'none', 'stroke="#fff" stroke-width="3.4" stroke-dasharray="20 16"') + path('M-10 520 Q 220 420 430 500 V 600 H -10 Z', '#e09a2f')
    bus = rect(-104, -98, 208, 92, '#2a6fdb', 22) + rect(-104, -34, 208, 28, '#1f56b0', 12) + ''.join(rect(-90 + i * 40, -84, 33, 34, '#dff4ff', 7) for i in range(4)) + rect(72, -84, 25, 58, '#dff4ff', 7) + rect(-104, -44, 208, 7, '#ffd84d')
    bus += ''.join(disc(x, -4, 19, '#23293a') + disc(x, -4, 8, '#c9d2de') for x in (-58, 58)) + rect(-60, -112, 96, 15, '#8a4b2a', 4) + rect(-46, -128, 46, 17, '#d94f3d', 4)
    s += group(bus, 'transform="translate(196 396) rotate(-3)"')
    return s + words('Синий', 92, 70, 'pacifico', '#1d4f9e', shade=False) + words('автобус', 548, 60, 'pacifico', '#fff')


def long_winter():
    s = sky('#e7eef7', '#c3d3e8', '#f6f9fd') + disc(300, 160, 48, '#fff') + ridge(420, 26, 44, '#d5e1f0') + ridge(470, 20, 9, '#fff')
    def branch(x, y, a, long, w, deep, rnd):
        if deep == 0 or long < 9: return ''
        x2, y2 = x + math.cos(a) * long, y + math.sin(a) * long
        return line(x, y, x2, y2, '#2c3550', w, 'stroke-linecap="round"') + ''.join(branch(x2, y2, a + t + rnd.uniform(-.12, .12), long * rnd.uniform(.68, .8), w * .68, deep - 1, rnd) for t in (-.48, .42))
    s += branch(150, 484, -1.5, 98, 16, 7, random.Random(12))
    s += path('M250 254 q 26 -26 50 -4 l 22 -2 -17 12 q -6 26 -38 24 l -34 10 14 -20 q -6 -12 3 -20', '#d22f36', 'transform="translate(-10 34)"') + disc(282, 284, 2.6, '#1c1420')
    s += ''.join(disc(random.Random(i).uniform(0, W), random.Random(i + 77).uniform(0, H), random.Random(i + 7).uniform(1.4, 4), '#fff', 'opacity=".95"') for i in range(90))
    return s + words('Песня', 74, 56, 'playfair', '#2c3550', 32, 'start', shade=False) + words('о долгой зиме', 114, 33, 'playfair', '#2c3550', 32, 'start', shade=False)


def tower():
    s = sky('#2a1b4d', '#6a3a7c', '#e07a7a', '#ffd0a0') + stars(50, 9, 200) + glow(210, 420, 240, '#ffd9a8', .6)
    s += poly([(164, 600), (186, 96), (234, 96), (256, 600)], '#1d1233') + poly([(210, 600), (210, 96), (234, 96), (256, 600)], '#120a24') + poly([(178, 100), (210, 40), (242, 100)], '#1d1233') + rect(174, 150, 72, 9, '#1d1233', 3) + rect(170, 270, 80, 10, '#1d1233', 3) + rect(164, 400, 92, 11, '#1d1233', 3)
    s += ''.join(rect(204 + (i % 2) * 9 - 6, 122 + i * 44, 8, 15, '#ffd27a', 3) for i in range(10)) + ''.join(oval(x, y, a, a * .2, '#fff', f'opacity="{o}"') for x, y, a, o in ((92, 330, 120, .55), (330, 372, 140, .6), (60, 440, 130, .75), (352, 470, 150, .8), (200, 540, 230, .85)))
    s += ''.join(path(f'M{x} {y} q 7 -8 13 0 q 7 -8 13 0', 'none', 'stroke="#fff" stroke-width="2.4"') for x, y in ((70, 210), (104, 192), (320, 236), (290, 200)))
    return s + words('БАШНЯ', 552, 70, 'dela', '#2a1b4d', shade=False, spacing=4)


def salt():
    s = sky('#f4f1ea', '#dfe9ec', '#9cc3cf', '#3f7d92', at=[0, .4, .62, 1]) + rect(0, 352, W, 3, '#fff') + disc(210, 330, 34, '#f0885a')
    rnd = random.Random(4)
    for x, y, k in ((116, 470, 1.25), (238, 500, 1.6), (338, 462, 1.05), (178, 520, .8), (300, 536, .9)): s += poly([(x - 40 * k, y), (x - 16 * k, y - 62 * k), (x + 12 * k, y - 46 * k), (x + 38 * k, y + 4 * k), (x, y + 24 * k)], '#fff') + poly([(x - 16 * k, y - 62 * k), (x + 12 * k, y - 46 * k), (x, y + 24 * k)], '#d5e8ee') + poly([(x + 12 * k, y - 46 * k), (x + 38 * k, y + 4 * k), (x, y + 24 * k)], '#a9cfda')
    s += ''.join(rect(rnd.uniform(-20, 400), 366 + i * 9, rnd.uniform(30, 110), 2.4, '#fff', 1, f'opacity="{rnd.uniform(.3, .7):.2f}"') for i in range(20))
    return s + words('СОЛЬ', 168, 146, 'oswald', '#2b5566', shade=False, spacing=6)


def old_town():
    s = sky('#101a3a', '#2f3f73', '#8a6a90') + stars(70, 14, 260) + disc(300, 236, 58, '#f8ecc6') + glow(300, 236, 150, '#f8ecc6', .45)
    s += group(houses(420, 21, '#3b3a6c', 70, 150, (44, 70), roofs=True), 'opacity=".9"') + houses(500, 8, '#171a3a', 60, 150, (62, 96), '#ffcf6a', .36, True)
    s += path('M250 330 q -4 -28 14 -34 l 2 -12 9 9 9 -9 2 14 q 10 12 4 34 q 24 4 22 -22 q 10 34 -22 34 h -42 Z', '#0b0d22', 'transform="translate(-6 14)"')
    return s + words('СТАРЫЙ', 88, 50, 'ruslan', '#ffe6b0') + words('ГОРОД', 144, 58, 'ruslan', '#ffe6b0')


GAMES = [ash_knight, orbit_tram, last_light, roof_race, moon_farm, dawn_station, quiet_port, dream_archive, smith, night_express, stone_garden, dome_city]
TITLES = [lantern, steps, court_cook, fisher, north_letters, coin_sword, river_house, blue_bus, long_winter, tower, salt, old_town]


def draw(fonts, out):
    fonts, out = pathlib.Path(fonts).resolve(), pathlib.Path(out); out.mkdir(parents=True, exist_ok=True)
    face = ''.join(f"@font-face{{font-family:{n};font-weight:{WEIGHT.get(n, 400)};src:url('file://{fonts}/{p}/files/{p}-{s}-{WEIGHT.get(n, 400)}-normal.woff2');unicode-range:{r}}}"
                   for n, p in FONTS.items() for s, r in (('latin', 'U+0000-00FF,U+2000-206F'), ('cyrillic', 'U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116')))
    all_ = [(f'g{i + 1:02}', f) for i, f in enumerate(GAMES)] + [(f'm{i + 1:02}', f) for i, f in enumerate(TITLES)]
    grain = ('<filter id="grain" x="0" y="0" width="1" height="1"><feTurbulence type="fractalNoise" baseFrequency=".9" numOctaves="2" seed="4"/><feColorMatrix values="0 0 0 0 .5  0 0 0 0 .5  0 0 0 0 .5  0 0 0 1.1 -.2"/></filter>')
    cards = ''.join(f'<svg class="c" width="{W}" height="{H}" viewBox="0 0 {W} {H}" xmlns="http://www.w3.org/2000/svg"><defs>{grain if k == 0 else ""}</defs>{f()}<rect width="{W}" height="{H}" filter="url(#grain)" style="mix-blend-mode:soft-light" opacity=".5"/></svg>' for k, (_, f) in enumerate(all_))
    page = out / 'covers.html'
    page.write_text(f'<!doctype html><meta charset=utf-8><style>{face}*{{margin:0}}body{{width:{W * 6}px;display:flex;flex-wrap:wrap}}.c{{display:block}}</style>{cards}', encoding='utf-8')
    sheet = out / 'sheet.png'
    subprocess.run(['google-chrome', '--headless=new', '--no-sandbox', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--allow-file-access-from-files', '--virtual-time-budget=4000',
                    f'--window-size={W * 6},{H * ((len(all_) + 5) // 6)}', f'--screenshot={sheet}', f'file://{page.resolve()}'], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    import cv2
    img = cv2.imread(str(sheet))
    for k, (name, _) in enumerate(all_):
        x, y = k % 6 * W, k // 6 * H
        cv2.imwrite(str(out / f'{name}.jpg'), img[y:y + H, x:x + W], [cv2.IMWRITE_JPEG_QUALITY, 88])
    page.unlink()
    return sheet


if __name__ == '__main__': print(draw(*sys.argv[1:3]))
