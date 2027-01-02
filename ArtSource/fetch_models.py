"""The textured models: guns, heavy drones, turret heads, the Dreadnought and the bulkhead modules. All CC BY 4.0, by the people
named in Assets/external/CREDITS.md, from the open Objaverse set (no login). Saves each .glb to Assets/external/models~ and its
textures, graded to one dark satin family, to Art/Hero. Then run process_assets.py for the shapes.
Run: python ArtSource/fetch_models.py [names]"""
import io, json, os, re, struct, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace("\\", "/")
RAW, HERO = ROOT + "/Assets/external/models~", ROOT + "/Assets/CoreZero/Art/Hero"
SET = "https://huggingface.co/datasets/allenai/objaverse/resolve/main/glbs/"
W = np.array([0.3, 0.59, 0.11], np.float32)
CYAN, RED, AMBER = (0.06, 0.62, 1.0), (1.0, 0.09, 0.05), (1.0, 0.42, 0.08)


def grey(c):
    return (c @ W)[..., None]


def chroma(c):
    top, low = c.max(-1, keepdims=True), c.min(-1, keepdims=True)
    return (top - low) / np.maximum(top, 0.02) * np.clip(top * 6 - 0.6, 0, 1)


def satin(low=0.045, high=0.26, keep=0.0, tint=(0.94, 1.0, 1.07)):
    """Any paint job to one dark satin gunmetal: its light and dark stay, its colour goes, all but 'keep' of it."""
    def grade(c):
        g = grey(c)
        return np.clip((low + (high - low) * g ** 0.9) * np.array(tint, np.float32) + (c - g) * keep, 0, 1)
    return grade


def lit_where(test, colour, strength=1.0):
    """Light for the parts of the paint that pass the test, in the side's own colour."""
    def light(c, e):
        return np.clip(test(c).astype(np.float32) * strength, 0, 1) * np.array(colour, np.float32)
    return light


def glow(colour, strength=1.4):
    """The model's own lights, in one colour."""
    return lambda c, e: np.clip(e.max(-1, keepdims=True) * strength, 0, 1) * np.array(colour, np.float32)


def both(*lights):
    return lambda c, e: np.clip(sum(f(c, e) for f in lights), 0, 1)


def none(c, e):
    return np.zeros_like(c)


hot = lambda c: (chroma(c) > 0.55) & (c[..., :1] > 1.5 * c[..., 2:3]) & (c[..., :1] > 0.35)     # orange, red and yellow paint
cold = lambda c: (chroma(c) > 0.35) & (c[..., 2:3] > 1.15 * c[..., :1]) & (c.max(-1, keepdims=True) > 0.45)
green = lambda c: (chroma(c) > 0.35) & (c[..., 1:2] > 1.1 * c[..., :1]) & (c.max(-1, keepdims=True) > 0.4)

# name in Art/Hero: id in the set, paint, light, added roughness, share of the metal kept, largest texture
MODELS = {
    "Sidearm": ("000-038/c23394d709d14772adf355da84408edc", satin(0.085, 0.46), both(glow(CYAN), lit_where(lambda c: cold(c) | green(c), CYAN)), 0.05, 0.8, 1024),
    "Rifle": ("000-036/0bbbdde1f4f0477da536da5b175d3615", satin(0.085, 0.50), both(glow(CYAN), lit_where(lambda c: hot(c) | green(c), CYAN)), 0.05, 0.8, 2048),
    "RailCarbine": ("000-079/eb154eac33bc4b5ebda83ea4652949fe", satin(0.085, 0.44), lit_where(lambda c: cold(c) | green(c), CYAN), 0.08, 0.8, 2048),
    "Scattergun": ("000-073/8af55ec80e4c49b4b8218eb3d6e32fab", satin(0.085, 0.38), none, 0.08, 0.8, 1024),
    "Reflex": ("000-109/0cf999d9363940c2b149dcd80c448554", satin(0.04, 0.10), none, 0.1, 0.6, 512),
    "Artillery": ("000-130/5c7f562e63e0487da039c861fceff17e", satin(0.05, 0.34, 0.06), both(glow(RED), lit_where(lambda c: (c.min(-1, keepdims=True) > 0.9), RED, 0.0)), 0.1, 0.9, 2048),
    "Dart": ("000-122/70db64bba80d4bcdb806a77321ccab7d", satin(0.045, 0.30, 0.05), both(glow(RED), lit_where(hot, RED)), 0.1, 0.9, 1024),
    "Bruiser": ("000-103/dd21953e81a24bd385d16eaf0c6a8ae7", satin(0.06, 0.34), both(glow(AMBER, 1.2), lit_where(lambda c: hot(c) & (c[..., :1] > 0.75), AMBER, 0.3)), 0.1, 0.8, 2048),
    "Dreadnought": ("000-087/781e531c00d94c9e89dcc8ad9b967d87", satin(0.08, 0.52, 0.05), both(glow(RED), lit_where(lambda c: cold(c) & (c[..., 2:3] > 0.7), RED)), 0.12, 0.8, 1024),
    "ArcPylon": ("000-049/faf17d7ae78d4249862a1b4c126ac1b5", satin(0.05, 0.30, 0.04), both(glow(CYAN, 0.9), lit_where(lambda c: cold(c) & (c[..., 2:3] > 0.6), CYAN, 0.9)), 0.1, 0.8, 1024),
    "Flak": ("000-142/8077587ea50846ed8db473c389ae359d", satin(0.055, 0.34), none, 0.05, 0.9, 1024),
    "MineLayer": ("000-110/fe59a306020d4492b50eea6ec47226a3", satin(0.05, 0.30, 0.03), both(glow(CYAN), lit_where(lambda c: hot(c) & (c[..., :1] > 0.75) & (chroma(c) > 0.7), CYAN)), 0.1, 0.8, 1024),
    "Siphon": ("000-009/dcfd54e46fcd4cf48ec331bb79b209de", satin(0.05, 0.30, 0.03), both(glow(CYAN, 1.0), lit_where(lambda c: hot(c) & (c[..., :1] > 0.6), CYAN, 0.35)), 0.1, 0.8, 1024),
    "DroneBay": ("000-125/58729c7672ae4e01a6103617c2f4f55e", satin(0.05, 0.32, 0.10), both(glow(CYAN), lit_where(lambda c: hot(c) & (c[..., 1:2] < 0.25) & (c[..., :1] > 0.6), CYAN)), 0.1, 0.8, 1024),
    "PanelA": ("000-141/587ddf05d6a74046a71af1ce368b3fd0", satin(0.05, 0.28), glow(AMBER, 0.5), 0.1, 0.8, 1024),
    "PanelB": ("000-065/8934243976c740fca559116f0e5c84b0", satin(0.05, 0.28), glow(AMBER, 0.5), 0.1, 0.8, 1024),
    "PanelC": ("000-055/fb39a89704cd485db5dd8e9fe6bd01c2", satin(0.05, 0.26), glow((1.0, 0.72, 0.42), 0.55), 0.1, 0.8, 1024),
    "PanelD": ("000-086/b1eb9500c84e4d3f9265a5629a54b8ea", satin(0.05, 0.28), none, 0.1, 0.8, 1024),
}


def clean(name):
    """A material's name as process_assets.py and ArenaBuilder will spell it."""
    return re.sub(r"[^A-Za-z0-9]", "", re.sub(r"\.\d{3}$", "", name or "")) or "Body"


def read(path):
    data = open(path, "rb").read()
    size = struct.unpack("<I", data[12:16])[0]
    return json.loads(data[20:20 + size]), data[20 + size + 8:]


def textures(name):
    model, paint, light, matte, metal, most = MODELS[name]
    head, body = read(f"{RAW}/real_{name}.glb")
    def image(slot, mode="RGB"):
        if not slot:
            return None
        source = head["textures"][slot["index"]]["source"]
        view = head["bufferViews"][head["images"][source]["bufferView"]]
        at = view.get("byteOffset", 0)
        im = Image.open(io.BytesIO(body[at:at + view["byteLength"]])).convert(mode)
        return im.resize([min(most, k) for k in im.size], Image.LANCZOS) if max(im.size) > most else im
    used = {p.get("material") for m in head["meshes"] for p in m["primitives"]}
    mats = [(i, m) for i, m in enumerate(head.get("materials", [])) if i in used]
    made = []
    for i, m in mats:
        pbr = m.get("pbrMetallicRoughness", {})
        slot = name if len(mats) == 1 else f"{name}_{clean(m.get('name'))}"
        old = m.get("extensions", {}).get("KHR_materials_pbrSpecularGlossiness")  # the older way: diffuse, and gloss in an alpha
        if old:
            pbr = {"baseColorTexture": old.get("diffuseTexture"), "baseColorFactor": old.get("diffuseFactor", [1, 1, 1, 1])}
        base, orm, emit = image(pbr.get("baseColorTexture")), image(pbr.get("metallicRoughnessTexture")), image(m.get("emissiveTexture"))
        factor = np.array(pbr.get("baseColorFactor", [1, 1, 1, 1])[:3], np.float32) ** (1 / 2.2)
        c = (np.asarray(base, np.float32) / 255 if base else np.ones((8, 8, 3), np.float32)) * factor
        e = np.asarray(emit.resize((c.shape[1], c.shape[0])), np.float32) / 255 if emit else np.zeros_like(c)
        e = e * np.array(m.get("emissiveFactor", [0, 0, 0]), np.float32)
        Image.fromarray((paint(c) * 255).astype(np.uint8)).save(f"{HERO}/{slot}_BaseColor.jpg", quality=92)
        Image.fromarray((np.clip(light(c, e), 0, 1) * 255).astype(np.uint8)).save(f"{HERO}/{slot}_Emission.jpg", quality=90)
        o = np.asarray(orm, np.float32) / 255 if orm else np.ones((8, 8, 3), np.float32)
        if old and old.get("specularGlossinessTexture"):
            g = np.asarray(image(old["specularGlossinessTexture"], "RGBA"), np.float32) / 255
            o = np.stack([np.ones_like(g[..., 3]), 1 - g[..., 3], np.clip(g[..., :3].max(-1) * 1.6 - 0.1, 0, 1)], -1)
        rough = np.clip(o[..., 1] * pbr.get("roughnessFactor", 1) + matte, 0.28, 1)
        shine = o[..., 2] * pbr.get("metallicFactor", 1) * metal
        shadow = image(m.get("occlusionTexture"), "L")
        shadow = np.asarray(shadow.resize((o.shape[1], o.shape[0])), np.float32) / 255 if shadow else np.ones_like(rough)
        Image.fromarray((np.stack([shadow, rough, shine], -1) * 255).astype(np.uint8)).save(f"{HERO}/{slot}_ORM.jpg", quality=92)
        bump = image(m.get("normalTexture"))
        path = f"{HERO}/{slot}_Normal.png"
        if bump:
            bump.save(path)
        elif os.path.exists(path):
            os.remove(path)
        made.append(slot)
    return f"{name}: " + ", ".join(made)


def fetch(name):
    path = f"{RAW}/real_{name}.glb"
    if not os.path.exists(path):
        with urllib.request.urlopen(urllib.request.Request(SET + MODELS[name][0] + ".glb", headers={"User-Agent": "Mozilla/5.0"}), timeout=180) as r:
            open(path, "wb").write(r.read())


if __name__ == "__main__":
    os.makedirs(RAW, exist_ok=True)
    names = sys.argv[1:] or list(MODELS)
    with ThreadPoolExecutor(6) as pool:
        list(pool.map(fetch, names))
    for name in names:
        if name != "Dart":  # flat colours: process_assets.py gives it the palette's
            print(textures(name))
