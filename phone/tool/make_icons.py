"""Draws the phone app's Android icons from Kestrel's logo (src/Kestrel.App/Assets/kestrel.svg):
classic icons (the rounded square), and adaptive ones (the gradient behind, the bird in front, a one-colour bird for themed icons).
Run from the phone folder: python tool/make_icons.py"""
import io, os, re
import cairosvg
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
PHONE = os.path.dirname(HERE)
SVG = open(os.path.join(PHONE, '..', 'src', 'Kestrel.App', 'Assets', 'kestrel.svg')).read()
RES = os.path.join(PHONE, 'android', 'app', 'src', 'main', 'res')
paths = re.findall(r'<path[^>]*/>', SVG)
defs = re.search(r'<defs>.*?</defs>', SVG, re.S).group(0)

def png(svg, size):
    return Image.open(io.BytesIO(cairosvg.svg2png(bytestring=svg.encode(), output_width=size, output_height=size))).convert('RGBA')

sizes = {'mdpi': 1, 'hdpi': 1.5, 'xhdpi': 2, 'xxhdpi': 3, 'xxxhdpi': 4}
for d, k in sizes.items():
    folder = os.path.join(RES, f'mipmap-{d}')
    os.makedirs(folder, exist_ok=True)
    png(SVG, int(48 * k)).save(os.path.join(folder, 'ic_launcher.png'))
    # adaptive layers are 108dp; the bird fills the middle 82dp, like the other apps' icons so the launcher's mask never cuts it
    full = int(108 * k)
    inner = 82 / 108
    pad = (1 - inner) / 2 * 256 / inner
    vb = f'{-pad:.2f} {-pad:.2f} {256 + 2 * pad:.2f} {256 + 2 * pad:.2f}'
    fg = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{vb}">{"".join(paths)}</svg>'
    png(fg, full).save(os.path.join(folder, 'ic_launcher_foreground.png'))
    mono = fg.replace('#160c08', '#ffffff')
    png(mono, full).save(os.path.join(folder, 'ic_launcher_monochrome.png'))
    bg = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">{defs}<rect width="256" height="256" fill="url(#g)"/></svg>'
    png(bg, full).save(os.path.join(folder, 'ic_launcher_background.png'))

any_dir = os.path.join(RES, 'mipmap-anydpi-v26')
os.makedirs(any_dir, exist_ok=True)
open(os.path.join(any_dir, 'ic_launcher.xml'), 'w').write('''<?xml version="1.0" encoding="utf-8"?>
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
    <background android:drawable="@mipmap/ic_launcher_background"/>
    <foreground android:drawable="@mipmap/ic_launcher_foreground"/>
    <monochrome android:drawable="@mipmap/ic_launcher_monochrome"/>
</adaptive-icon>
''')
png(SVG, 512).save(os.path.join(PHONE, 'assets', 'logo.png'))
print('icons written')
