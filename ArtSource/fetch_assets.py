"""Downloads every outside asset the game uses, from direct links with no login, and turns their textures into the files
ArenaBuilder expects. Sources land in Assets/external/models~ (Unity skips folders ending in ~, git too).
Run: python ArtSource/fetch_assets.py   then   ArtSource/process_assets.py inside Blender."""
import glob, io, os, subprocess, urllib.parse, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RAW, HERO, PBR = ROOT + "/Assets/external/models~", ROOT + "/Assets/CoreZero/Art/Hero", ROOT + "/Assets/external/pbr"
GIT = "https://raw.githubusercontent.com/"
AAA, TPS, VALVE = GIT + "jaineil32624/AAA-Weapon-Pack/main/exports/", GIT + "godotengine/tps-demo/master/", GIT + "ValveSoftware/steamvr_unity_plugin/master/Assets/SteamVR/Models/"
POLY = "https://static.poly.pizza/"
OGA = "https://opengameart.org/sites/default/files/"

FILES = {  # name in models~: link
    "glove_left.fbx": VALVE + "vr_glove_left_model_slim.fbx", "glove_color.jpg": VALVE + "Materials/vr_glove_color.jpg", "glove_normal.png": VALVE + "Materials/vr_glove_normal.png",
    "robot.glb": TPS + "enemies/red_robot/model/red_robot.glb", "robot_head.glb": TPS + "enemies/red_robot/parts/part_head.glb",
    "player.glb": TPS + "player/model/player.glb",  # its armoured forearm
    "scifi_weapon.blend": OGA + "scifi_weapon.blend", "rifle_2k.7z": OGA + "texture_2k.7z",  # then convert_rifle.py
    "scifigenerator.zip": OGA + "scifigenerator.zip",  # the power units in the reactor's niche
    "forklift.glb": TPS + "level/forklift/flying_forklift.glb",
}
for weapon, folder in dict(LR9_Helios="laser_rifle", M6_Tempest="minigun", PX3_Nova="plasma_gun", RL84_Hammerfall="rocket_launcher").items():
    FILES[f"{weapon}.fbx"] = f"{AAA}fbx/SM_{weapon}.fbx"
    FILES[f"{weapon}_LOD1.fbx"] = f"{AAA}fbx/SM_{weapon}_LOD1.fbx"
    for kind in ("BaseColor.jpg", "Normal.png", "ORM.jpg", "Emissive.jpg"):
        if (weapon, kind) != ("RL84_Hammerfall", "Emissive.jpg"):
            FILES[f"{weapon}_{kind}"] = f"{AAA}textures/{folder}/T_{weapon}_{kind}"
for name, folder in dict(red_robot="enemies/red_robot/textures", flying_forklift="level/forklift").items():
    for kind in ("albedo", "normal", "orm", "emission"):
        FILES[f"{name}_{kind}.png"] = f"{TPS}{folder}/{name}_{kind}.png"

for name, page in dict(  # Poly Pizza, by the model's role here; who made each is in Assets/external/CREDITS.md
        swarmer="4eb88feb-cb2d-46c3-980d-3e704868361c", leech="8b4a714a-802d-4cf2-bf97-4a484d99e466", phantom="56e64f12-d924-4843-a3a9-23e8655b6824",
        disruptor="298bd901-cb15-4d7a-b73f-c4f669dd0204", bomber="aa52f306-d47d-4872-8967-10f6682b6d68", hijacker="18403706-7101-4f8f-a444-aa12ce1c2f3b",
        mender="9c45ab2b-c46a-4319-bc2a-88d6dbbc8e42", splitter="78e23275-cb6a-4ba3-ae5e-48a9b4ee2e65",
        stasis="a044d325-5a97-42e4-8e5e-18e0961d8da0", nanite_bay="1720a065-001e-4afe-817f-6f28b055e120", emp_mine="a9a3bdc1-1fca-4b91-a079-ee3d459864d6",
        missile="79dee9d7-9e8a-4c86-afad-47bf293a0bbe", turret_double="730a54af-3785-4d23-8efc-1560ed61e0d3",
        aegis="a45920c9-e768-4d19-870e-c8f7ca676fe8",
        pulse="4b1fa9d2-f99f-4545-957c-0b967717e375").items():
    FILES[name + ".glb"] = f"{POLY}{page}.glb"

for name, page in dict(boss_hull="a8da587e-a7c9-4229-b5f5-d5857f6eefcd",
                       boss_tank="46b5550c-1daa-43d2-ada2-44d6c058a2ba", boss_pod="7e2d13c0-e9ea-47f6-a70e-576745b2d6e0").items():
    FILES[name + ".glb"] = f"{POLY}{page}.glb"

SOUNDS = {  # Kenney's, CC0, from two public copies of the packs; GameAudio says which effect plays which
    "Boyquotes/kenney-sci-fi-sounds-for-godot/main/addons/kenney%20sci-fi%20sounds/": "laser_small_000 laser_small_002 laser_large_000 laser_large_003 laser_retro_000 laser_retro_002 "
        "explosion_crunch_000 explosion_crunch_003 low_frequency_explosion_000 low_frequency_explosion_001 force_field_000 force_field_002 force_field_004 impact_metal_000 impact_metal_002 "
        "impact_metal_004 thruster_fire_000 engine_circular_000 space_engine_low_000 computer_noise_000",
    "Calinou/kenney-interface-sounds/master/addons/kenney_interface_sounds/": "click_001 confirmation_001 confirmation_003 glass_004 bong_001 error_005 switch_001 toggle_001 maximize_005 tick_001",
}
ICONS = dict(  # game-icons.net, CC BY 3.0: the pictures on the augment cards, and the purge key
    Ricochet="lorc/divert", Vampiric="lorc/bloody-sword", CryoNova="lorc/ice-bomb", VolatileFlux="lorc/mine-explosion", TwinOverclock="delapouite/speedometer",
    Conductor="lorc/lightning-storm", Horizon="lorc/vortex", WideField="lorc/rolling-energy", DeepVent="delapouite/steam-blast", HairTrigger="lorc/supersonic-bullet",
    Palm="lorc/magnet-blast", HardMounts="lorc/bolt-shield", SecondWind="delapouite/heart-shield", Weave="lorc/forward-field")


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 asset-fetch"}), timeout=120).read()


def fetch(item):
    path = f"{RAW}/{item[0]}"
    if not os.path.exists(path):
        data = get(item[1])
        with open(path, "wb") as f:
            f.write(data)


def sounds_and_icons():
    folder = ROOT + "/Assets/CoreZero/Resources/Sounds"
    os.makedirs(folder, exist_ok=True)
    jobs = [(f"{folder}/{name}.{kind}", f"{GIT}{base}{name}.{kind}") for base, names in SOUNDS.items() for name in names.split() for kind in ["ogg" if "sci-fi" in base else "wav"]]
    os.makedirs(RAW + "/icons", exist_ok=True)
    jobs += [(f"{RAW}/icons/{name}.png", f"https://game-icons.net/icons/ffffff/000000/1x1/{path}.png") for name, path in ICONS.items()]

    def one(job):
        if not os.path.exists(job[0]):
            data = get(job[1])
            with open(job[0], "wb") as f:
                f.write(data)
    with ThreadPoolExecutor(8) as pool:
        list(pool.map(one, jobs))


def texture(slot, colour, normal=None, orm=None, emission=None, size=1024, grade=None, flip=False, glow=None, matte=0.0, metal=1.0):
    """One set for ArenaBuilder.HeroMaterial: colour, normal (OpenGL), occlusion-roughness-metallic, emission."""
    def load(f, mode="RGB"):
        return Image.open(f"{RAW}/{f}").convert(mode).resize((size, size), Image.LANCZOS)
    base = load(colour)
    if grade:
        base = Image.fromarray((np.clip(grade(np.asarray(base, np.float32) / 255), 0, 1) * 255).astype(np.uint8))
    base.save(f"{HERO}/{slot}_BaseColor.jpg", quality=93)
    if normal:
        n = np.asarray(load(normal)).copy()
        if flip:
            n[..., 1] = 255 - n[..., 1]
        Image.fromarray(n).save(f"{HERO}/{slot}_Normal.png")
    if isinstance(orm, tuple):  # no map: one roughness and metallic for all of it
        Image.new("RGB", (8, 8), (255, *(int(v * 255) for v in orm))).save(f"{HERO}/{slot}_ORM.jpg", quality=95)
    else:
        maps = np.asarray(load(orm), np.float32).copy()
        maps[..., 1] = np.minimum(maps[..., 1] + matte * 255, 255)
        maps[..., 2] *= metal
        Image.fromarray(maps.astype(np.uint8)).save(f"{HERO}/{slot}_ORM.jpg", quality=93)
    if emission:
        light = np.asarray(load(emission), np.float32) / 255
        Image.fromarray(((glow(light) if glow else light) * 255).astype(np.uint8)).save(f"{HERO}/{slot}_Emission.jpg", quality=93)
    else:
        Image.new("RGB", (8, 8)).save(f"{HERO}/{slot}_Emission.jpg")


def gunmetal(c, top=0.30):
    """Bring a white or loud paint job down to the station's dark gunmetal, keeping its wear and markings."""
    grey = c @ np.array([0.3, 0.59, 0.11], np.float32)
    shade = np.where(grey > 0.1, 0.1 + (grey - 0.1) * (top - 0.1) / 0.9, grey)[..., None]
    return shade * np.array([0.93, 1.0, 1.1], np.float32) + (c - grey[..., None]) * 0.12


def satin(low, high):
    """Any paint job becomes one quiet satin gunmetal; wear stays as a faint change of tone, stripes as a lighter grey."""
    def grade(c):
        grey = c @ np.array([0.3, 0.59, 0.11], np.float32)
        stripe = np.clip((c[..., 1] - c[..., 0]) * 4, 0, 1) * (c[..., 1] > 0.35)
        return (low + (high - low) * grey + 0.05 * stripe)[..., None] * np.array([0.97, 1.0, 1.04], np.float32)
    return grade


def cooled(grade):
    """Held guns hang in the reactor's amber light: a bluer paint keeps them gunmetal to the eye."""
    return lambda c: grade(c) * np.array([0.82, 1.0, 1.2], np.float32)


def cyan(c):
    return c.max(-1, keepdims=True) * np.array([0.06, 0.62, 1.0], np.float32)


def rifle(slot, part, low, high):
    """SatySaty's maps, packed as the game wants them. Lit marks and the scope's lens go cyan."""
    def grey(kind):
        return Image.open(f"{RAW}/rifle_{part}_{kind}.png").convert("L")
    Image.merge("RGB", [grey(k) for k in ("Mixed_AO", "Roughness", "Metallic")]).save(f"{RAW}/rifle_{part}_ORM.png")
    colour = np.asarray(Image.open(f"{RAW}/rifle_{part}_Base_Color.png").convert("RGB"), np.float32) / 255
    lit = (colour[..., 2] > 2 * colour[..., 0]) * (colour[..., 2] > 0.4) if part == "canon_matel" else np.asarray(grey("Emissive"), np.float32) / 255
    Image.fromarray((cyan(lit[..., None].astype(np.float32)) * 255).astype(np.uint8)).save(f"{RAW}/rifle_{part}_lit.png")
    texture(slot, f"rifle_{part}_Base_Color.png", f"rifle_{part}_Normal_OpenGL.png", f"rifle_{part}_ORM.png", f"rifle_{part}_lit.png", size=2048, grade=satin(low, high))


def generator():
    """nisu's generator: its white shell goes to the station's gunmetal, its light to the reactor's amber."""
    if not os.path.exists(RAW + "/generator.obj"):
        with zipfile.ZipFile(RAW + "/scifigenerator.zip") as z:
            for name in z.namelist():
                if name.endswith((".png", ".obj")) and "Height" not in name:
                    with open(f"{RAW}/{'generator.obj' if name.endswith('.obj') else 'generator_' + os.path.basename(name)}", "wb") as f:
                        f.write(z.read(name))
    grey = [Image.open(f"{RAW}/generator_Mat_{k}.png").convert("L").resize((1024, 1024), Image.LANCZOS) for k in ("Mixed_AO", "Roughness", "Metallic")]
    Image.merge("RGB", grey).save(RAW + "/generator_ORM.png")
    texture("Generator", "generator_Mat_Base_Color.png", "generator_Mat_Normal_DirectX.png", "generator_ORM.png", "generator_Mat_Emissive.png", grade=satin(0.06, 0.24), flip=True, glow=amber)


def amber(c):
    return c.max(-1, keepdims=True) * np.array([1.0, 0.42, 0.08], np.float32)


def olive(c):
    return gunmetal(c, 0.32)


if __name__ == "__main__":
    for folder in (RAW, HERO, PBR):
        os.makedirs(folder, exist_ok=True)
    with ThreadPoolExecutor(8) as pool:
        list(pool.map(fetch, FILES.items()))
    sounds_and_icons()
    if not os.path.exists(RAW + "/rifle_paint_Base_Color.png"):  # Windows' own tar reads 7z
        subprocess.run([os.path.join(os.environ["SystemRoot"], "System32", "tar.exe"), "-xf", "rifle_2k.7z"], cwd=RAW, check=True)
        for path in glob.glob(RAW + "/texture 2k/*.png"):
            os.replace(path, f"{RAW}/rifle_{os.path.basename(path)}")
    texture("Glove", "glove_color.jpg", "glove_normal.png", (0.72, 0.0), grade=lambda c: gunmetal(c, 0.34))
    generator()
    rifle("Saber_Metal", "canon_matel", 0.07, 0.30)  # the hilt is made of the old rifle's scope
    texture("Warden", "red_robot_albedo.png", "red_robot_normal.png", "red_robot_orm.png", "red_robot_emission.png", grade=lambda c: gunmetal(c, 0.34))
    texture("Breacher", "red_robot_albedo.png", "red_robot_normal.png", "red_robot_orm.png", "red_robot_emission.png", grade=lambda c: gunmetal(c, 0.34))
    texture("Carrier", "flying_forklift_albedo.png", "flying_forklift_normal.png", "flying_forklift_orm.png", "flying_forklift_emission.png", grade=lambda c: gunmetal(c, 0.3))
    texture("Repeater", "M6_Tempest_BaseColor.jpg", "M6_Tempest_Normal.png", "M6_Tempest_ORM.jpg", grade=olive)  # its few lit pixels read as a stray dot
    texture("RailLance", "PX3_Nova_BaseColor.jpg", "PX3_Nova_Normal.png", "PX3_Nova_ORM.jpg", "PX3_Nova_Emissive.jpg", grade=gunmetal)
    texture("Laser", "LR9_Helios_BaseColor.jpg", "LR9_Helios_Normal.png", "LR9_Helios_ORM.jpg", "LR9_Helios_Emissive.jpg", grade=gunmetal)
    texture("Mortar", "RL84_Hammerfall_BaseColor.jpg", "RL84_Hammerfall_Normal.png", "RL84_Hammerfall_ORM.jpg", grade=olive)
