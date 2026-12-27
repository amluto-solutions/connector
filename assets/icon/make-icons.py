"""Makes the app icon and the tray icons from the Amluto monogram. Needs Python, Pillow and Chrome.
Use: python assets/icon/make-icons.py [path of chrome.exe]"""
import pathlib, re, subprocess, sys, tempfile
from PIL import Image
HERE = pathlib.Path(__file__).parent
CHROME = sys.argv[1] if len(sys.argv) > 1 else 'C:/Program Files/Google/Chrome/Application/chrome.exe'
code = (HERE / '../../src/AmlutoConnector/UI/ConnectorMark.cs').read_text(encoding='utf-8')
pieces = re.findall(r'"(M\d+ \d+ c[^"]+)"', code); assert len(pieces) == 3
# Middle tones, because the Windows taskbar can be light or dark.
STATES = {'tray-disconnected': '#8494A7', 'tray-connecting': '#E5A11B', 'tray-connected': '#22B06A', 'tray-error': '#EF5560'}
# On the taskbar the monogram has the navy background of the app. White means not connected.
TASKBAR = {'app-connecting': '#F5B841', 'app-connected': '#5FDD96', 'app-error': '#FF7D87'}

def svg(colour, bold=0, plate=False):
    # "bold" makes the band thicker for the smallest sizes.
    shape = ''.join(f'<path d="{d}"/>' for d in pieces); line = f' stroke="{colour}" stroke-width="{bold}" stroke-linejoin="round"' if bold else ''
    if plate: return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img"><rect width="256" height="256" rx="56" fill="#0E2542"/><g fill="{colour}" transform="translate(25,222) scale(.0344,-.0344)">{shape}</g></svg>\n'
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 600 600" role="img"><g fill="{colour}"{line} transform="translate(0,588) scale(.1,-.1)">{shape}</g></svg>\n'

def picture(text, folder, n):
    page, out = folder / f'{n}.html', folder / f'{n}.png'
    page.write_text(f'<body style="margin:0"><div style="width:1280px;height:1280px">{text}</div>', encoding='utf-8')
    subprocess.run([CHROME, '--headless=new', '--disable-gpu', f'--user-data-dir={folder / "p"}', '--window-size=1280,1280', '--hide-scrollbars', '--default-background-color=00000000', f'--screenshot={out}', page.as_uri()], check=True, stderr=subprocess.DEVNULL, stdout=subprocess.DEVNULL)
    return Image.open(out).convert('RGBA')

def save(name, big, small, sizes):
    all_ = [(small if s <= 20 else big).resize((s, s), Image.LANCZOS) for s in sizes]
    all_[-1].save(HERE / f'{name}.ico', sizes=[(s, s) for s in sizes], append_images=all_[:-1], bitmap_format='bmp')

with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
    t = pathlib.Path(t)
    for name, colour in STATES.items():
        (HERE / f'{name}.svg').write_text(svg(colour), encoding='utf-8', newline='\n')
        save(name, picture(svg(colour), t, name), picture(svg(colour, 60), t, name + '-s'), [16, 20, 24, 28, 32, 40, 48])
    text = svg('#FFFFFF', plate=True); (HERE / 'app.svg').write_text(text, encoding='utf-8', newline='\n')
    app = picture(text, t, 'app'); app.resize((256, 256), Image.LANCZOS).save(HERE / 'app-256.png'); save('app', app, app, [16, 20, 24, 32, 40, 48, 64, 128, 256])
    for name, colour in TASKBAR.items():
        text = svg(colour, plate=True); (HERE / f'{name}.svg').write_text(text, encoding='utf-8', newline='\n'); pic = picture(text, t, name); save(name, pic, pic, [16, 20, 24, 32, 40, 48, 64])
    # A preview on a dark and a light taskbar, at real size and four times larger.
    icons = [Image.open(HERE / f'{n}.ico') for n in [*STATES, 'app', *TASKBAR]]; w = Image.new('RGB', (1436, 400), '#1C1C1C'); w.paste('#EEF1F5', (0, 200, 1436, 400))
    for row in (0, 200):
        for i, ic in enumerate(icons):
            for size, x in ((16, 0), (24, 70)):
                ic.size = (size, size); p = ic.copy().convert('RGBA'); w.paste(p, (12 + i * 178 + x, row + 12), p)
                q = p.resize((size * 4, size * 4), Image.NEAREST); w.paste(q, (12 + i * 178 + x, row + 60), q)
    w.save(HERE / 'preview.png')
