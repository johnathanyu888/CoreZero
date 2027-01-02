"""Button icons and the soft ring under each weapon: python ArtSource/make_icons.py"""
import math, os
from PIL import Image, ImageChops, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "CoreZero", "Art", "Icons")
N, K = 256, 8
S = N * K


def save(mask, name, glow):
    """White light on black: the shape plus a soft halo. Added to the scene, so black is clear."""
    halo = mask.filter(ImageFilter.GaussianBlur(S * 0.03)).point(lambda v: int(v * glow))
    ImageChops.lighter(mask, halo).resize((N, N), Image.LANCZOS).convert("RGB").save(f"{OUT}/{name}.png")


def line(d, pts, w, closed=False):
    pts = [(x * S, y * S) for x, y in pts]
    if closed:
        pts.append(pts[0])
    d.line(pts, fill=255, width=int(w * S))
    for x, y in pts:
        r = w * S / 2
        d.ellipse((x - r, y - r, x + r, y + r), fill=255)


def sheet():
    m = Image.new("L", (S, S))
    return m, ImageDraw.Draw(m)


os.makedirs(OUT, exist_ok=True)
m, d = sheet()  # start wave: a play sign running into two chevrons
d.polygon([(0.20 * S, 0.24 * S), (0.20 * S, 0.76 * S), (0.52 * S, 0.5 * S)], fill=255)
for x in (0.52, 0.70):
    line(d, [(x, 0.27), (x + 0.15, 0.5), (x, 0.73)], 0.055)
save(m, "StartWave", 0.45)
m, d = sheet()  # detonate: a hazard triangle round a burst
line(d, [(0.5, 0.14), (0.9, 0.82), (0.1, 0.82)], 0.055, True)
for k in range(8):
    a = math.tau * k / 8
    r = 0.155 if k % 2 == 0 else 0.11
    line(d, [(0.5 + 0.07 * math.cos(a), 0.60 + 0.07 * math.sin(a)), (0.5 + r * math.cos(a), 0.60 + r * math.sin(a))], 0.032)
d.ellipse([(c - 0.04) * S for c in (0.5, 0.6)] + [(c + 0.04) * S for c in (0.5, 0.6)], fill=255)
save(m, "Detonate", 0.45)
m, d = sheet()  # overclock: a bolt in an open dial
d.arc((0.12 * S, 0.12 * S, 0.88 * S, 0.88 * S), 130, 410, fill=255, width=int(0.055 * S))
d.polygon([(x * S, y * S) for x, y in ((0.56, 0.24), (0.36, 0.55), (0.48, 0.55), (0.43, 0.78), (0.65, 0.45), (0.52, 0.45))], fill=255)
save(m, "Overclock", 0.45)
m, d = sheet()  # ring
d.ellipse((0.10 * S, 0.10 * S, 0.90 * S, 0.90 * S), outline=255, width=int(0.016 * S))
save(m, "Ring", 1.0)


# The purge key and the augment cards: white pictures from game-icons.net (ArtSource/fetch_assets.py), as light on black.
SOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "external", "models~", "icons")
CARDS = os.path.join(OUT, "..", "..", "Resources", "UI", "Augments")
os.makedirs(CARDS, exist_ok=True)
for file in sorted(os.listdir(SOURCE)):
    m = Image.open(f"{SOURCE}/{file}").convert("L").resize((S, S), Image.LANCZOS)
    halo = m.filter(ImageFilter.GaussianBlur(S * 0.02)).point(lambda v: int(v * 0.35))
    picture = ImageChops.lighter(m, halo).resize((N, N), Image.LANCZOS).convert("RGB")
    picture.save(f"{CARDS}/{file}")
    if file == "DeepVent.png":
        picture.save(f"{OUT}/Purge.png")
