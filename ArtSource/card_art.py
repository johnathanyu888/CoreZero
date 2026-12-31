"""Menu card art from our own models, staged like the Echo VR cards (see REFERENCES.md).
blender -b ArtSource/corezero_models.blend -P ArtSource/card_art.py -- [names...]"""
import bpy, sys, math, random
from mathutils import Vector, Euler

ROOT = "C:/Users/Khali/CoreZero"
names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
scene = bpy.data.scenes["CoreZero"]
bpy.context.window.scene = scene
originals = list(scene.collection.objects)
roots = {o.name[3:]: o for o in originals if o.parent is None}
for o in originals:
    o.hide_render = True
made = []


def place(name, at, rot=(0, 0, 0), scale=1.0):
    def dup(o, parent):
        c = o.copy()
        scene.collection.objects.link(c)
        c.hide_render = False
        c.parent = parent
        made.append(c)
        for child in o.children:
            dup(child, c)
        return c
    top = dup(roots[name], None)
    top.location, top.rotation_euler, top.scale = at, [math.radians(a) for a in rot], (scale,) * 3


def aim(o, target):
    o.rotation_euler = (Vector(target) - o.location).to_track_quat("-Z", "Y").to_euler()


def lamp(kind, at, color, energy, target=(0, 0, 0), size=1.0):
    light = bpy.data.lights.new("l", kind)
    light.color, light.energy = color, energy
    if kind == "AREA":
        light.size = size
    o = bpy.data.objects.new("l", light)
    scene.collection.objects.link(o)
    o.location = at
    aim(o, target)
    made.append(o)


def camera(at, target, lens, focus=None, stop=1.4):
    cam = bpy.data.cameras.new("c")
    cam.lens, cam.clip_end = lens, 500
    if focus:
        cam.dof.use_dof, cam.dof.aperture_fstop = True, stop
        cam.dof.focus_distance = (Vector(focus) - Vector(at)).length
    o = bpy.data.objects.new("c", cam)
    scene.collection.objects.link(o)
    o.location = at
    aim(o, target)
    scene.camera = o
    made.append(o)


def streak(a, b, color, width=0.05, strength=12):
    mat = bpy.data.materials.new("streak")
    mat.use_nodes = True
    node = mat.node_tree.nodes["Principled BSDF"]
    node.inputs["Base Color"].default_value = node.inputs["Emission Color"].default_value = (*color, 1)
    node.inputs["Emission Strength"].default_value = strength
    curve = bpy.data.curves.new("streak", "CURVE")
    curve.dimensions, curve.bevel_depth = "3D", width
    line = curve.splines.new("POLY")
    line.points.add(1)
    for point, at, radius in zip(line.points, (a, b), (1.0, 0.1)):
        point.co, point.radius = (*at, 1), radius
    curve.materials.append(mat)
    o = bpy.data.objects.new("streak", curve)
    scene.collection.objects.link(o)
    made.append(o)


def wall(a, b, energy=60000):
    """Two washes so the arena wall behind the subject reads, as on the Echo cards."""
    lamp("POINT", (-14, 12, 10), a, energy)
    lamp("POINT", (14, 14, -10), b, energy)


scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 512, 724
scene.view_settings.view_transform = "Standard"
world = bpy.data.worlds.new("w")
world.use_nodes = True
scene.world = world
bg = world.node_tree.nodes["Background"]

# The station palette: teal glow, cool white, small amber, steel blue. Crimson is for enemies only.
CYAN, PINK, AMBER, BLUE = (0.16, 0.72, 0.79), (0.6, 0.76, 0.82), (1.0, 0.42, 0.06), (0.08, 0.22, 0.38)


def launch():
    """Echo Arena card: figures diving diagonally in front of the lit arena wall."""
    random.seed(7)
    bg.inputs[0].default_value = (0.02, 0.05, 0.11, 1)
    place("ArenaShell", (0, 0, 0))
    place("Reactor", (0.5, 0, -1.6))
    place("RingInner", (0.5, 0, -1.6), (14, -9, 0))
    place("Breacher", (-3.4, -13, 0.4), (18, -28, 35), 1.7)
    place("Repeater", (3.2, -12, -3.6), (-6, 22, -35), 2.2)
    for at, s in (((2.6, -10, 3.8), 2.4), ((-2.2, -8, 4.6), 2.0), ((4.0, -5, 1.6), 1.8), ((-4.6, -7, -3.8), 2.2)):
        place("Swarmer", at, (random.uniform(-30, 30), random.uniform(-30, 30), random.uniform(-50, 50)), s)
    camera((0, -24, 1.5), (0, 0, 0), 62, focus=(-3.4, -13, 0.4), stop=1.1)
    wall(BLUE, (0.1, 0.5, 0.8))
    for a, b, c in (((3.0, -12, -3.2), (-2.2, -8, 4.4), AMBER), ((3.4, -12, -3.0), (2.4, -10, 3.6), AMBER), ((-3.2, -13, 0.6), (0.3, -2, -1.5), PINK)):
        streak(a, b, c, 0.045)
    lamp("SUN", (-10, -10, 8), CYAN, 3.0)
    lamp("SUN", (12, 4, -2), PINK, 4.0)
    lamp("AREA", (0, -6, 0), CYAN, 900, size=4)
    lamp("POINT", (3, -15, -2), AMBER, 400)


def controls():
    """Lobby card: hands reaching in close, pink and purple light."""
    bg.inputs[0].default_value = (0.012, 0.03, 0.045, 1)
    place("ArenaShell", (0, 0, 0))
    place("GloveRight", (0.075, -0.02, -0.035), (-48, 8, 28))
    place("GloveLeft", (-0.085, 0.05, 0.085), (38, -12, -138))
    place("EnergyCell", (0.004, -0.02, 0.028), (25, 35, 0), 0.42)
    camera((0.03, -0.62, 0.06), (0, 0, 0.01), 66, focus=(0, -0.02, 0), stop=2.0)
    wall(PINK, BLUE, 40000)
    lamp("AREA", (-0.5, -0.3, 0.3), PINK, 9, size=0.4)
    lamp("AREA", (0.5, 0.1, 0), BLUE, 14, size=0.3)
    lamp("AREA", (0.1, -0.5, 0.5), (0.88, 0.95, 1), 4, size=0.5)
    lamp("SUN", (-8, -6, 6), PINK, 1.6)


def settings():
    """Echo Combat card: one large machine seen close from below, blue with orange streaks."""
    bg.inputs[0].default_value = (0.008, 0.02, 0.06, 1)
    place("ArenaShell", (0, 0, 0))
    place("RailLance", (0, -14, -1.0), (8, -6, 38), 2.6)
    camera((0.6, -20.5, -2.2), (-0.1, -14, 0.3), 58, focus=(0, -14.5, 0), stop=1.4)
    wall(BLUE, (0.1, 0.3, 0.4))
    streak((-0.6, -14.6, 0.9), (6, -6, 6), AMBER, 0.06)
    streak((2.5, -11, -5), (-6, -2, 2), AMBER, 0.04)
    lamp("AREA", (-4, -17, 2), CYAN, 700, (0, -14, 0), 2)
    lamp("AREA", (4, -11, 1), AMBER, 1400, (0, -14, 0), 1.5)
    lamp("AREA", (1, -19, -4), BLUE, 300, (0, -14, 0), 3)
    lamp("SUN", (10, -4, 2), AMBER, 2.0)


GREEN, VIOLET, RED = (0.15, 0.78, 0.62), (0.25, 0.45, 0.62), (1.0, 0.06, 0.05)


def portrait(model, key, rim, backdrop, view=(0.55, -1.0, -0.22), tilt=(8, -10, 30), scale=1.0):
    """One model filling the upper part of the card (the label sits below), framed from its bounds."""
    bg.inputs[0].default_value = (*(c * 0.06 for c in backdrop), 1)
    place("ArenaShell", (0, 0, 0))
    before = len(made)
    place(model, (0, -12, 0), tilt, scale)
    bpy.context.view_layer.update()
    points = [o.matrix_world @ Vector(c) for o in made[before:] if o.type == "MESH" for c in o.bound_box]
    low, high = Vector(map(min, *points)), Vector(map(max, *points))
    middle, size = (low + high) / 2, (high - low).length
    at = middle + Vector(view).normalized() * size * 1.65
    camera(at, middle - Vector((0, 0, size * 0.14)), 70, focus=middle, stop=0.9)
    wall(backdrop, (0.1, 0.2, 0.5), 45000)
    reach = size * size
    for kind, offset, color, energy in (("AREA", (-1.0, -0.5, 0.7), key, 60), ("AREA", (1.0, 0.3, 0.2), rim, 110), ("AREA", (0.2, -1.0, -0.6), BLUE, 20)):
        lamp(kind, middle + Vector(offset) * size, color, energy * reach, middle, size * 0.6)


CARDS = {"launch": launch, "controls": controls, "settings": settings}
for name, args in {
    # turrets, then the eight mods in enum order
    "repeater": ("Repeater", CYAN, AMBER, BLUE), "arcpylon": ("ArcPylon", VIOLET, CYAN, VIOLET), "raillance": ("RailLance", CYAN, AMBER, BLUE),
    "aegis": ("Aegis", CYAN, BLUE, (0.05, 0.5, 0.6)), "siphon": ("Siphon", GREEN, CYAN, (0.05, 0.4, 0.3)),
    "mortar": ("Mortar", CYAN, AMBER, BLUE), "laser": ("Laser", CYAN, BLUE, (0.05, 0.5, 0.6)), "missile": ("Missile", CYAN, AMBER, BLUE),
    "flak": ("Flak", AMBER, CYAN, (0.14, 0.3, 0.36)), "minelayer": ("MineLayer", GREEN, CYAN, (0.05, 0.4, 0.3)),
    "pulse": ("Pulse", VIOLET, CYAN, VIOLET), "dronebay": ("DroneBay", CYAN, BLUE, BLUE),
    "mod0": ("EnergyCell", CYAN, VIOLET, VIOLET), "mod1": ("Repeater", AMBER, PINK, (0.1, 0.3, 0.4)),
    "mod2": ("GloveRight", PINK, CYAN, (0.08, 0.28, 0.4), (0.55, -1.0, 0.5), (-20, 20, 70)), "mod3": ("Reactor", CYAN, BLUE, BLUE, (0.55, -1.0, -0.22), (8, -10, 30), 0.35),
    "mod4": ("RailLance", RED, AMBER, (0.12, 0.26, 0.34), (0.3, -1.0, 0.4), (10, -20, 80)), "mod5": ("Swarmer", AMBER, CYAN, (0.14, 0.3, 0.36), (0.3, -1.0, 0.6)),
    "mod6": ("SeedPod", GREEN, PINK, (0.1, 0.3, 0.5)), "mod7": ("EnergyCell", AMBER, RED, (0.14, 0.3, 0.36)),
}.items():
    CARDS[name] = lambda args=args: portrait(*args)

for name, fn in CARDS.items():
    if names and name not in names:
        continue
    fn()
    scene.render.filepath = f"{ROOT}/Assets/CoreZero/Resources/UI/Cards/{name}.png"
    bpy.ops.render.render(write_still=True)
    for o in made:
        bpy.data.objects.remove(o)
    made.clear()
