"""The view outside and the sprites effects are made of, from downloads that need no login (Assets/external/CREDITS.md).
Run: python ArtSource/make_space.py"""
import io, os, urllib.request, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace("\\", "/")
RAW, SPACE, FX = ROOT + "/Assets/external/models~", ROOT + "/Assets/CoreZero/Art/Space", ROOT + "/Assets/CoreZero/Art/Fx"
SSS = "https://www.solarsystemscope.com/textures/download/"
FILES = {"8k_jupiter.jpg": SSS + "8k_jupiter.jpg", "8k_saturn_ring_alpha.png": SSS + "8k_saturn_ring_alpha.png", "8k_stars_milky_way.jpg": SSS + "8k_stars_milky_way.jpg",
         "particle_pack.zip": "https://opengameart.org/sites/default/files/kenney_particlePack.zip"}
# Four by four, left to right from the top: DefenseView's Sprite enum is in this order.
ATLAS = ("smoke_04", "smoke_07", "smoke_10", "flame_04", "spark_01", "spark_02", "spark_04", "scorch_01",
         "star_09", "circle_02", "circle_05", "light_01", "muzzle_02", "flare_01", "fire_01", "twirl_03")


def fetch():
    for name, link in FILES.items():
        if not os.path.exists(f"{RAW}/{name}"):
            with urllib.request.urlopen(urllib.request.Request(link, headers={"User-Agent": "Mozilla/5.0"}), timeout=120) as r:
                open(f"{RAW}/{name}", "wb").write(r.read())


def textures():
    import numpy as np
    from PIL import Image, ImageFilter
    planet = Image.open(RAW + "/8k_jupiter.jpg").convert("RGB")
    c = np.asarray(planet, np.float32) / 255
    grey = c.mean(-1, keepdims=True)
    c = grey + (c - grey) * 1.25                                   # deeper bands
    c = np.clip((c - 0.18) * 1.2, 0, 1) ** 1.25 * np.array([1.0, 0.90, 0.80])
    Image.fromarray((np.clip(c, 0, 1) * 255).astype("uint8")).save(SPACE + "/Planet.png")
    ring = Image.open(RAW + "/8k_saturn_ring_alpha.png").convert("RGBA").resize((2048, 4), Image.LANCZOS)
    ring.save(SPACE + "/Rings.png")
    stars = Image.open(RAW + "/8k_stars_milky_way.jpg").convert("RGB")
    s = np.asarray(stars, np.float32) / 255
    soft = np.asarray(stars.resize((1024, 512)).filter(ImageFilter.GaussianBlur(6)).resize(stars.size, Image.BICUBIC), np.float32) / 255
    points = np.clip(s - soft * 1.25, 0, 1)                        # the stars themselves stay crisp, the haze goes soft and dim
    s = points * 1.5 + soft * 0.55
    Image.fromarray((np.clip(s, 0, 1) * 255).astype("uint8")).resize((4096, 2048), Image.LANCZOS).save(SPACE + "/Stars.png")
    sheet = Image.new("L", (1024, 1024))
    with zipfile.ZipFile(RAW + "/particle_pack.zip") as z:
        names = {os.path.basename(n): n for n in z.namelist() if "/Rotated" not in n}
        for i, name in enumerate(ATLAS):
            im = Image.open(io.BytesIO(z.read(names[name + ".png"]))).convert("RGBA")
            # White on clear, whatever the file's own colours: light times cover.
            a = np.asarray(im, np.float32) / 255
            tile = Image.fromarray((a[..., :3].mean(-1) * a[..., 3] * 255).astype("uint8")).resize((240, 240), Image.LANCZOS)
            sheet.paste(tile, (i % 4 * 256 + 8, i // 4 * 256 + 8))  # a margin, so mips do not bleed
    sheet.save(FX + "/Atlas.png")


if __name__ == "__main__":
    for folder in (RAW, SPACE, FX):
        os.makedirs(folder, exist_ok=True)
    fetch()
    textures()
