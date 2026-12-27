"""Makes languages.nsh from languages/setup.json:  python -X utf8 packaging/languages.py  (build.ps1 calls it)"""
import json, os
here = os.path.dirname(os.path.abspath(__file__))
NSIS = dict(en='English', bg='Bulgarian', ca='Catalan', cs='Czech', da='Danish', de='German', et='Estonian', el='Greek', es='Spanish', fr='French', ga='Irish', hr='Croatian', id='Indonesian', it='Italian', ja='Japanese', ko='Korean', lv='Latvian', lt='Lithuanian', hu='Hungarian', nl='Dutch', nb='Norwegian', pl='Polish', ro='Romanian', ru='Russian', sk='Slovak', sl='Slovenian', fi='Finnish', sv='Swedish', vi='Vietnamese', tr='Turkish', uk='Ukrainian')
NSIS |= {'pt-BR': 'PortugueseBR', 'pt-PT': 'Portuguese', 'sr-Cyrl': 'Serbian', 'sr-Latn': 'SerbianLatin', 'zh-Hans': 'SimpChinese', 'zh-Hant': 'TradChinese'}   # NSIS has no Maltese: English
VALUE = {'INSTALL_VPN': '${OVPN_VERSION}', 'INSTALLING': '${OVPN_VERSION}'}   # in the other texts, {0} is $0
words = json.load(open(here + '/languages/setup.json', encoding='utf-8'))
out = [f'!insertmacro MUI_LANGUAGE "{n}"' for n in NSIS.values()]
for code, n in NSIS.items():
    for key, english in words['en'].items():
        t = words.get(code, {}).get(key, english).replace('$', '$$').replace('"', '$\\"').replace('\n', '$\\r$\\n')
        out.append(f'LangString {key} ${{LANG_{n.upper()}}} "{t.replace("{0}", VALUE.get(key, "$0"))}"')
open(here + '/languages/languages.nsh', 'w', encoding='utf-8-sig', newline='\n').write('; Made by languages.py. Change languages/setup.json.\n' + '\n'.join(out) + '\n')

# Each text in the code must have a translation in each language, with the same places for values.
import glob, html, re, sys
app = here + '/../src/AmlutoConnector/'; used = set()
for p in glob.glob(app + '**/*.cs', recursive=True) + glob.glob(app + '**/*.xaml', recursive=True):
    if re.search(r'[\\/](obj|bin)[\\/]', p): continue
    s = open(p, encoding='utf-8-sig').read()
    if p.endswith('.cs'): used |= {json.loads('"' + t + '"') for t in re.findall(r'L\.T\("((?:[^"\\]|\\.)*)"', s)}
    else: used |= {html.unescape(t).replace("\\'", "'") for t in re.findall(r"(?:ui:T|ConverterParameter=)\s*'((?:[^'\\]|\\.)*)'", s) if re.search('[A-Za-z]', t)}
bad = 0; marks = lambda t: sorted(re.findall(r'\{\d\}', t))
for name, words in [(c, json.load(open(f'{app}Languages/{c}.json', encoding='utf-8'))) for c in [*NSIS, 'mt'] if c != 'en']:
    for t in sorted(used - set(words)): bad += 1; print(f'{name}: no translation for {t!r}')
    for t, w in words.items():
        if marks(t) != marks(w) or not w.strip(): bad += 1; print(f'{name}: wrong places for values in {w!r}')
    for t, w in json.load(open(here + '/languages/setup.json', encoding='utf-8')).get(name, {}).items():
        if marks(w) != marks(json.load(open(here + '/languages/setup.json', encoding='utf-8'))['en'][t]): bad += 1; print(f'{name}: wrong places for values in setup {t}')
print(f'{len(used)} texts in the code, {bad} problems'); sys.exit(bad > 0)
