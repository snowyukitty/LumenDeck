"""Build the static fonts the desk window embeds. WPF cannot use variable fonts.

    python scripts/build-fonts.py <folder with the upstream fonts> <folder with their licences>
    python scripts/build-fonts.py <folder with LXGWMarkerGothic-Regular.ttf> --headings

Sources (all SIL Open Font License 1.1): Bricolage Grotesque, Atkinson Hyperlegible Next and
LXGW Marker Gothic, as published by Google Fonts. Marker Gothic is cut down to the characters
the Traditional Chinese headings use; run the second form after changing those words.
"""
import glob, os, shutil, sys, tempfile
from fontTools import merge, subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

source, licences = sys.argv[1], sys.argv[2]
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = os.path.join(root, 'src', 'LumenDeck.Material', 'fonts')


def find(prefix):
    return sorted(glob.glob(os.path.join(source, prefix + '*')))


def name(font, family, style, weight):
    table = font['name']
    table.names = [n for n in table.names if n.nameID in (0, 5, 7, 8, 9, 11, 13, 14)]
    full = f'{family} {style}'
    plain = style in ('Regular', 'Bold')
    values = {1: family if plain else full, 2: style if plain else 'Regular', 3: f'LumenDeck static {full}', 4: full,
              6: full.replace(' ', '') if plain else family.replace(' ', '') + '-' + style}
    if not plain:
        values |= {16: family, 17: style}
    for key, value in values.items():
        table.setName(value, key, 3, 1, 0x409)
    font['OS/2'].usWeightClass = weight
    font['OS/2'].fsSelection = (font['OS/2'].fsSelection & ~0x61) | (0x20 if style == 'Bold' else 0x40)
    font['head'].macStyle = 1 if style == 'Bold' else 0


def static(prefix, axes, family, style, weight, file):
    font = instancer.instantiateVariableFont(TTFont(find(prefix)[0], recalcTimestamp=False), axes, inplace=True)
    if 'STAT' in font:
        del font['STAT']
    name(font, family, style, weight)
    font.flavor = None
    font.save(os.path.join(out, file))


def headings():
    words = open(os.path.join(root, 'src', 'LumenDeck.Material', 'Words.cs'), encoding='utf-8').read()
    wanted = {ord(c) for c in words if ord(c) > 0x2FFF}
    parts, missing = [], set(wanted)
    with tempfile.TemporaryDirectory() as folder:
        for path in find('LXGWMarkerGothic-Regular'):
            font = TTFont(path, recalcTimestamp=False)
            have = set(font.getBestCmap()) & missing
            if not have:
                continue
            missing -= have
            options = subset.Options(layout_features=[], notdef_outline=True, drop_tables=['+GSUB', 'GPOS', 'vhea', 'vmtx', 'STAT', 'DSIG', 'BASE'])
            cut = subset.Subsetter(options)
            cut.populate(unicodes=have)
            cut.subset(font)
            font.flavor = None
            part = os.path.join(folder, f'{len(parts)}.ttf')
            font.save(part)
            parts.append(part)
        font = merge.Merger().merge(parts)
        name(font, 'LXGW Marker Gothic', 'Regular', 400)
        font.save(os.path.join(out, 'LXGWMarkerGothic-Headings.ttf'))
    print('not in Marker Gothic, drawn by the system font:', ''.join(map(chr, sorted(missing)))[:60])


os.makedirs(out, exist_ok=True)
if licences == '--headings':
    headings()
    sys.exit()
static('BricolageGrotesque', {'opsz': 36, 'wdth': 100, 'wght': 700}, 'Bricolage Grotesque', 'Bold', 700, 'BricolageGrotesque-Bold.ttf')
for style, weight in (('Medium', 500), ('Bold', 700)):
    static('AtkinsonHyperlegibleNext', {'wght': weight}, 'Atkinson Hyperlegible Next', style, weight, f'AtkinsonHyperlegibleNext-{style}.ttf')
if os.path.exists(os.path.join(root, 'src', 'LumenDeck.Material', 'Words.cs')):
    headings()
for folder in ('bricolage-grotesque', 'atkinson-hyperlegible-next', 'lxgw-marker-gothic'):
    shutil.copyfile(os.path.join(licences, folder, 'OFL.txt'), os.path.join(out, folder + '-OFL.txt'))
for file in sorted(os.listdir(out)):
    print(file, os.path.getsize(os.path.join(out, file)) // 1024, 'KB')
