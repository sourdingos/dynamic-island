"""The words of a film: each caption drawn by a browser on nothing (a PNG with see-through ground). Its title and its line are
pictures of their own, both where they stand in the caption.
words.py <own5 or own8: the film> <folder with the unpacked @fontsource-variable/manrope> <out folder>"""
import html, importlib, pathlib, re, subprocess, sys

W, ROW = 1920, 440


def bound(words):
    """A short word doesn't end a line: it goes with the next one."""
    return re.sub(r'(?<!\S)(а|в|во|до|за|и|из|или|к|на|не|о|от|по|с|со|у|для)\s', lambda m: m[1] + '\u00a0', words, flags=re.I)


def draw(film, fonts, out):
    film = importlib.import_module(film)
    tab = film.TAB and film.TAB[0]
    out = pathlib.Path(out); out.mkdir(parents=True, exist_ok=True)
    face = ''.join(f"@font-face{{font-family:M;font-weight:200 800;src:url('file://{pathlib.Path(fonts).resolve()}/files/manrope-{s}-wght-normal.woff2');unicode-range:{r}}}"
                   for s, r in (('latin', 'U+0000-00FF,U+2000-206F'), ('cyrillic', 'U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116')))
    def row(kind, title, line, shown, key=''):
        key = f'<span class="key {key}">Tab</span>' if key else ''
        return f'<div class="r {kind} {shown}"><h1>{html.escape(bound(title))}</h1><p>{html.escape(bound(line))}</p>{key}</div>'
    names, rows = [], []
    for name, (kind, title, line) in film.WORDS.items():
        shown = ['title', 'line'] + (['key', 'down'] if name == tab else [])
        names += [f'{name}-{x}' for x in shown]
        rows += [row(kind, title, line, 'only-' + ('key' if x == 'down' else x), x if name == tab else '') for x in shown]
    page = out / 'words.html'
    page.write_text(f'''<!doctype html><meta charset=utf-8><style>{face}
*{{margin:0;box-sizing:border-box}} body{{width:{W}px;background:transparent;font-family:M;color:#fff}}
.r{{height:{ROW}px;width:{W}px;padding:30px 100px;overflow:hidden;display:flex;flex-direction:column}}
.r>*{{visibility:hidden}} .only-title h1,.only-line p,.only-key .key{{visibility:visible}}
h1,p{{text-shadow:0 2px 28px rgba(22,10,64,.42)}}
h1{{font-weight:800;letter-spacing:-.025em;line-height:1.1}} p{{font-weight:500;color:rgba(255,255,255,.86)}}
.mid{{align-items:center;text-align:center}} .mid h1{{font-size:88px}} .mid p{{font-size:36px;line-height:1.4;max-width:1120px;margin-top:20px;text-wrap:balance}}
.left{{align-items:flex-start;justify-content:center}} .left h1{{font-size:64px;width:560px;text-wrap:balance}} .left p{{font-size:31px;line-height:1.42;width:500px;margin-top:22px;text-wrap:balance}}
.key{{margin-top:34px;padding:0 40px;height:84px;line-height:78px;font-size:34px;font-weight:700;border-radius:19px;color:#22194a;background:linear-gradient(#fff,#e9e6f7);box-shadow:0 10px 0 #a79fd2,0 18px 34px rgba(20,8,60,.35)}}
.key.down{{transform:translateY(8px);box-shadow:0 2px 0 #a79fd2,0 6px 14px rgba(20,8,60,.35);background:linear-gradient(#e8e4fb,#dcd6f5)}}
</style>{"".join(rows)}''', encoding='utf-8')
    n = len(rows)
    sheet = out / 'sheet.png'
    subprocess.run(['google-chrome', '--headless=new', '--no-sandbox', '--disable-gpu', '--hide-scrollbars', '--disable-background-networking', '--disable-component-update', '--force-device-scale-factor=1', '--allow-file-access-from-files',
                    '--default-background-color=00000000', '--virtual-time-budget=3000', f'--window-size={W},{ROW * n}', f'--screenshot={sheet}', f'file://{page.resolve()}'],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    import cv2
    all_ = cv2.imread(str(sheet), cv2.IMREAD_UNCHANGED)
    assert all_.shape == (ROW * n, W, 4), all_.shape
    for i, name in enumerate(names): cv2.imwrite(str(out / f'{name}.png'), all_[i * ROW:(i + 1) * ROW])


if __name__ == '__main__': draw(*sys.argv[1:4])
