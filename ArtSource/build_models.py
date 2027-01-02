"""Generates every CoreZero model from the traits in REFERENCES.md.
Runs inside Blender (MCP or -b -P). Only touches datablocks prefixed CZ_ and the CoreZero scene."""
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

OUT = os.environ.get("CZ_OUT", "C:/Users/Khali/CoreZero/ArtSource/corezero_models.blend")
ONLY = os.environ.get("CZ_ONLY")  # comma-separated builders, so groups can be built side by side
TAU = math.tau

# One palette, 60/30/10 (see REFERENCES.md): dark gunmetal, tactical grey, and cyan (yours) against red and amber (danger).
# Mirrors ArenaBuilder.Palette, which is what the game shows. sRGB hex, metallic, roughness, emission strength.
def _linear(code):
    return tuple(((c / 255 + 0.055) / 1.055) ** 2.4 for c in bytes.fromhex(code))


PALETTE = {name: (_linear(code), metal, rough, emit) for name, code, metal, rough, emit in (
    ("Dark", "14181E", 0.3, 0.7, 0), ("Slate", "2E3540", 0.75, 0.4, 0), ("Alloy", "6F7883", 0.85, 0.38, 0),
    ("White", "4A525D", 0.6, 0.5, 0), ("Rubber", "121417", 0.0, 0.9, 0), ("Polymer", "1E2228", 0.0, 0.8, 0),
    ("Copper", "6E5F52", 0.85, 0.42, 0), ("Gold", "6A717B", 0.85, 0.4, 0), ("Hazard", "8A4A10", 0.1, 0.65, 0),
    ("Cyan", "0CB4E6", 0, 0.4, 3.6), ("Orange", "FF7A0A", 0, 0.4, 4.5), ("Red", "FF1414", 0, 0.4, 5),
    ("Plate", "343B46", 0.35, 0.65, 0), ("Plate2", "262C36", 0.3, 0.7, 0), ("Trim", "4C5561", 0.7, 0.5, 0),
    ("Steel", "2A323E", 0.7, 0.5, 0), ("Lamp", "DCEBF5", 0, 0.4, 5),
    ("Warm", "FFC48A", 0, 0.4, 2.2), ("Cool", "BFE4FF", 0, 0.4, 2.2), ("Grate", "2A323E", 0.8, 0.5, 0), ("Carbon", "1B1F25", 0.2, 0.45, 0), ("Trench", "2FA8D8", 0, 0.4, 0.9))}
MAT_INDEX = {name: i for i, name in enumerate(PALETTE)}


def clean():
    scene = bpy.data.scenes.get("CoreZero")
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials):
        for block in [b for b in coll if b.name.startswith("CZ_")]:
            coll.remove(block)
    if scene is None:
        scene = bpy.data.scenes.new("CoreZero")
    return scene


def make_materials():
    mats = []
    for name, (rgb, metal, rough, emit) in PALETTE.items():
        m = bpy.data.materials.new("CZ_" + name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = (*rgb, 1)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rough
        if emit:
            bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
            bsdf.inputs["Emission Strength"].default_value = emit
        mats.append(m)
    return mats


class Part:
    """Accumulates primitives into one mesh object."""
    def __init__(self):
        self.bm = bmesh.new()

    def _add(self, tmp, matrix, mat, bevel=0.0):
        worn = tmp.faces.layers.int.new("worn")  # chamfer faces: the engine shows them as bare, polished metal
        if bevel > 0:
            hard = [e for e in tmp.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.7]
            for f in bmesh.ops.bevel(tmp, geom=hard, offset=bevel, segments=1, affect="EDGES", profile=0.5)["faces"]:
                f[worn] = 1 if bevel <= 0.012 else 0  # a wide bevel is shape, not wear
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        for f in tmp.faces:
            f.material_index = MAT_INDEX[mat]
        me = bpy.data.meshes.new("CZ_tmp")
        tmp.to_mesh(me)
        tmp.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    def box(self, size, at=(0, 0, 0), mat="Slate", rot=(0, 0, 0), bevel=0.015, matrix=None):
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1)
        bmesh.ops.scale(t, vec=size, verts=t.verts)
        m = matrix or Matrix.Translation(at) @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
        self._add(t, m, mat, min(bevel, min(size) * 0.3))

    def cyl(self, r, depth, at=(0, 0, 0), mat="Slate", axis=(0, 0, 1), r2=None, seg=24, caps=True, bevel=None):
        if bevel is None:  # no razor-sharp rims
            bevel = min(0.01, min(r, r2 or r) * 0.15, depth * 0.2) if caps and seg > 8 else 0
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=caps, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
        q = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
        self._add(t, Matrix.Translation(at) @ q.to_matrix().to_4x4(), mat, bevel)

    def rod(self, a, b, r, mat="Alloy", seg=8, r2=None):
        a, b = Vector(a), Vector(b)
        self.cyl(r, (b - a).length, (a + b) / 2, mat, b - a, r2, seg, bevel=0)

    def sphere(self, r, at=(0, 0, 0), mat="Slate", sub=3, scale=(1, 1, 1), bevel=0.0):  # sub=1 with a bevel: a cut stone
        t = bmesh.new()
        bmesh.ops.create_icosphere(t, subdivisions=sub, radius=r)
        self._add(t, Matrix.Translation(at) @ Matrix.Diagonal((*scale, 1)), mat, bevel)

    def torus(self, R, r, at=(0, 0, 0), mat="Alloy", axis=(0, 0, 1), seg=48, sides=8, arc=TAU):
        t = bmesh.new()
        full = arc >= TAU - 1e-4
        rings = []
        for i in range(seg if full else seg + 1):
            a = arc * i / seg
            out = Vector((math.cos(a), math.sin(a), 0))
            rings.append([t.verts.new(out * (R + r * math.cos(b)) + Vector((0, 0, r * math.sin(b))))
                          for b in (TAU * j / sides for j in range(sides))])
        for i in range(seg):
            p, q = rings[i], rings[(i + 1) % len(rings)]
            for j in range(sides):
                t.faces.new((p[j], q[j], q[(j + 1) % sides], p[(j + 1) % sides]))
        rot = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
        self._add(t, Matrix.Translation(at) @ rot.to_matrix().to_4x4(), mat)

    def tube(self, r_out, r_in, depth, at=(0, 0, 0), mat="Slate", seg=32):
        """Closed thick-walled cylinder, so both walls face the right way in engine."""
        t = bmesh.new()
        rings = [[t.verts.new((r * math.cos(TAU * i / seg), r * math.sin(TAU * i / seg), z)) for i in range(seg)]
                 for r, z in ((r_out, -depth / 2), (r_out, depth / 2), (r_in, depth / 2), (r_in, -depth / 2))]
        for k in range(4):
            a, b = rings[k], rings[(k + 1) % 4]
            for i in range(seg):
                t.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
        self._add(t, Matrix.Translation(at), mat)

    def prism(self, profile, width, mat="Slate", x=0.0, bevel=0.004, taper=1.0, matrix=None):
        """A side profile given as (y, z) points, extruded across x: armour, receivers, wedges. Convex or not.
        taper narrows the ends towards the profile's middle, for a faceted flank."""
        t = bmesh.new()
        mid = Vector((0, sum(q[0] for q in profile) / len(profile), sum(q[1] for q in profile) / len(profile)))
        sides = [(-width / 2, taper), (width / 2, taper)] if taper == 1.0 else [(-width / 2, taper), (-width * 0.3, 1.0), (width * 0.3, 1.0), (width / 2, taper)]
        rings = [[t.verts.new((x + dx, mid.y + (y - mid.y) * k, mid.z + (z - mid.z) * k)) for y, z in profile] for dx, k in sides]
        n = len(profile)
        for a, b in zip(rings, rings[1:]):
            for i in range(n):
                t.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
        t.faces.new(rings[0])
        t.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self._add(t, matrix or Matrix.Identity(4), mat, bevel)

    def loft(self, rings, mat="Polymer", seg=16, square=2.5, up=(0, 0, 1), right=None):
        """A skin through (centre, half width, half height) rings with rounded-box sections: fingers, palms, sleeves."""
        t = bmesh.new()
        centres = [Vector(r[0]) for r in rings]
        loops = []
        for i, (c, rx, ry) in enumerate(rings):
            along = (centres[min(i + 1, len(rings) - 1)] - centres[max(i - 1, 0)]).normalized()
            across = along.cross(Vector(up)).normalized() if right is None else Vector(right)
            top = across.cross(along).normalized()
            loop = []
            for k in range(seg):
                a = TAU * k / seg
                ca, sa = math.cos(a), math.sin(a)
                loop.append(t.verts.new(Vector(c) + across * rx * math.copysign(abs(ca) ** (2 / square), ca) + top * ry * math.copysign(abs(sa) ** (2 / square), sa)))
            loops.append(loop)
        for a, b in zip(loops, loops[1:]):
            for k in range(seg):
                t.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
        t.faces.new(loops[0])
        t.faces.new(loops[-1])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self._add(t, Matrix.Identity(4), mat)

    def hull(self, sections, mat="Plate", cut=0.3, bevel=0.03):
        """A cast shape along y through (y, half x, half z) sections with cut corners: pedestals, buttresses, hoods."""
        t = bmesh.new()
        loops = []
        for y, a, b in sections:
            c = min(a, b) * cut
            loops.append([t.verts.new((x, y, z)) for x, z in ((a, b - c), (a - c, b), (c - a, b), (-a, b - c), (-a, c - b), (c - a, -b), (a - c, -b), (a, c - b))])
        for q, r in zip(loops, loops[1:]):
            for i in range(8):
                t.faces.new((q[i], q[(i + 1) % 8], r[(i + 1) % 8], r[i]))
        t.faces.new(loops[0])
        t.faces.new(loops[-1])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self._add(t, Matrix.Identity(4), mat, bevel)

    def lathe(self, profile, mat="Steel", seg=48, start=0.0, arc=TAU, bevel=0.0, matrix=None):
        """A closed (radius, z) profile turned about z: bevelled rings, shrouds and, with arc, curved armour segments."""
        t = bmesh.new()
        full = arc >= TAU - 1e-4
        rings = [[t.verts.new((q * math.cos(start + arc * i / seg), q * math.sin(start + arc * i / seg), z)) for q, z in profile] for i in range(seg if full else seg + 1)]
        n = len(profile)
        for i in range(seg):
            a, b = rings[i], rings[(i + 1) % len(rings)]
            for k in range(n):
                t.faces.new((a[k], b[k], b[(k + 1) % n], a[(k + 1) % n]))
        if not full:
            t.faces.new(rings[0])
            t.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self._add(t, matrix or Matrix.Identity(4), mat, bevel)

    def bolts(self, points, r=0.012, axis=(0, 0, 1), mat="Alloy"):
        for at in points:
            self.cyl(r, r * 1.1, at, mat, axis, seg=6, bevel=r * 0.15)

    def vents(self, at, size, count, gap, step=(0, 1, 0), mat="Dark"):
        """A run of dark cooling slots laid on a face."""
        for k in range(count):
            self.box(size, Vector(at) + Vector(step) * gap * (k - (count - 1) / 2), mat, bevel=0)

    def path(self, points, r, mat="Alloy", seg=8):
        for a, b in zip(points, points[1:]):
            self.rod(a, b, r, mat, seg)

    def object(self, name, scene, mats, parent=None, at=(0, 0, 0), recalc=True, crisp=50):
        """Geometry was authored in model space; `at` becomes the pivot."""
        bmesh.ops.translate(self.bm, vec=-Vector(at), verts=self.bm.verts)
        if recalc:
            bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new("CZ_" + name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in mats:
            me.materials.append(m)
        me.shade_smooth()
        me.set_sharp_from_angle(angle=math.radians(crisp))  # by default 45 degree chamfers roll over, right angles stay crisp
        ob = bpy.data.objects.new("CZ_" + name, me)
        weighted = ob.modifiers.new("Weighted normals", "WEIGHTED_NORMAL")
        weighted.keep_sharp = True
        scene.collection.objects.link(ob)
        ob.location = at
        if parent:
            ob.parent = parent
            ob.location = Vector(at) - Vector(parent.get("pivot", (0, 0, 0)))
        ob["pivot"] = tuple(at)
        return ob


# Blender convention here: +Z is up, -Y is forward (becomes Unity +Z).


# Hull copied from Lone Echo station interiors (see REFERENCES.md). A cube-sphere: no poles, so no ends or sides.
# A module is drawn on a flat 6 x 6 m tile: x right, y up, z out of the wall into the room.
class Tile:
    def __init__(self, part, at, x, y, n):
        self.part, self.at = part, at
        self.frame = Matrix((x, y, n)).transposed().to_4x4()

    def point(self, x, y, z):
        return self.at + self.frame @ Vector((x, y, z))

    def box(self, x, y, z, w, h, d, mat, turn=0.0):
        m = Matrix.Translation(self.point(x, y, z)) @ self.frame @ Matrix.Rotation(turn, 4, "Z")
        self.part.box((w, h, d), matrix=m, mat=mat, bevel=0.03 if min(w, h, d) > 0.15 else 0)

    def rod(self, a, b, r, mat, seg=8):
        self.part.rod(self.point(*a), self.point(*b), r, mat, seg)

    def ring(self, r, thick, z, mat, x=0.0, y=0.0, seg=24):
        pts = [(x + r * math.cos(TAU * i / seg), y + r * math.sin(TAU * i / seg), z) for i in range(seg + 1)]
        for a, b in zip(pts, pts[1:]):
            self.rod(a, b, thick, mat, 6)


def m_plain(t, split):
    """Clean armour plating: two or three big matte plates, thin seams, nothing else. The room's negative space."""
    if split == 0:
        t.box(0, 0, 0.08, 5.6, 5.6, 0.16, "Plate")
    elif split == 1:
        for y in (-1.42, 1.42):
            t.box(0, y, 0.08, 5.6, 2.76, 0.16, "Plate")
    else:
        t.box(-1.0, 0, 0.08, 3.6, 5.6, 0.16, "Plate")
        t.box(1.85, 0, 0.08, 1.96, 5.6, 0.16, "Plate2")


def m_panel(t):  # layered access panel with vent slats
    t.box(0, 0, 0.08, 4.6, 4.6, 0.16, "Plate")
    t.box(0, 0.7, 0.2, 3.6, 2.2, 0.1, "Plate2")
    for k in range(6):
        t.box(0, -0.8 - k * 0.24, 0.18, 2.6, 0.09, 0.08, "Trim")
    for x in (-2.0, 2.0):
        for y in (-2.0, 2.0):
            t.box(x, y, 0.2, 0.22, 0.22, 0.1, "Trim")


def m_brace(t):  # open bay with a steel cross brace
    t.box(0, 0, -0.02, 5.0, 5.0, 0.05, "Plate2")
    for x, y, w, h in ((0, 1.65, 1.8, 0.7), (0, -1.65, 1.8, 0.7), (-1.65, 0, 0.7, 1.4), (1.65, 0, 0.7, 1.4)):  # gear behind the brace
        t.box(x, y, 0.08, w, h, 0.18, "Plate")
        t.box(x, y, 0.19, w * 0.7, 0.1, 0.05, "Trim")
    for s in (-1, 1):
        t.box(s * 2.55, 0, 0.2, 0.36, 5.4, 0.42, "Plate")
        t.box(0, s * 2.55, 0.2, 5.4, 0.36, 0.42, "Plate")
        t.rod((-2.4, -2.4 * s, 0.2), (2.4, 2.4 * s, 0.2), 0.12, "Steel")
    t.box(0, 0, 0.3, 0.8, 0.8, 0.22, "Trim", math.pi / 4)


def m_pipes(t):  # pipe run with clamps and a cable tray
    for x, r, mat in ((-1.6, 0.34, "Trim"), (-0.7, 0.22, "Steel"), (-0.15, 0.13, "Dark")):
        t.rod((x, -3.0, 0.4), (x, 3.0, 0.4), r, mat, 8)
        for y in (-1.8, 0.0, 1.8):
            t.box(x, y, 0.4, r * 2.3, 0.2, r * 2.3, "Plate2")
    t.box(1.5, 0, 0.1, 1.8, 5.4, 0.2, "Plate")
    for k in range(9):
        t.box(1.5, -2.4 + k * 0.6, 0.23, 1.5, 0.12, 0.06, "Plate2")


def m_hatch(t):  # round hatch ringed with light strips
    for r, thick, z, mat in ((2.75, 0.3, 0.2, "Plate"), (2.15, 0.16, 0.34, "Trim"), (1.35, 0.12, 0.2, "Plate2")):
        t.ring(r, thick, z, mat)
    t.box(0, 0, 0.0, 3.0, 3.0, 0.06, "Dark")
    t.box(0, 0, 0.04, 3.0, 3.0, 0.06, "Dark", math.pi / 4)
    for k in range(4):
        a = TAU * k / 4 + math.pi / 4
        arc = [(2.45 * math.cos(a + d), 2.45 * math.sin(a + d), 0.5) for d in (-0.3, -0.15, 0.0, 0.15, 0.3)]
        for p, q in zip(arc, arc[1:]):
            t.rod(p, q, 0.09, "Trim")
        b = a + math.pi / 4
        t.box(2.7 * math.cos(b), 2.7 * math.sin(b), 0.45, 0.8, 0.55, 0.3, "Trim", b)
        t.box(1.5 * math.cos(b), 1.5 * math.sin(b), 0.3, 0.2, 0.2, 0.08, "Trim", b)
    t.ring(0.5, 0.08, 0.2, "Trim", seg=16)
    for k in range(4):
        a = TAU * k / 4
        t.rod((0, 0, 0.2), (1.3 * math.cos(a), 1.3 * math.sin(a), 0.2), 0.08, "Plate")


def reactor(scene, mats):
    """After the glass-column reactor chambers in REFERENCES.md: a plasma column in a glass cylinder between heavy cooling
    manifolds, magnet rings turning round it. Modelled at 4 m; Glass, Plasma and Ring* get their own looks in Unity."""
    p = Part()
    for s in (-1, 1):
        for z, r, h, mat in ((2.15, 1.62, 0.5, "Steel"), (2.62, 2.05, 0.5, "Slate"), (3.1, 1.75, 0.46, "Steel"), (3.55, 1.35, 0.5, "Slate"), (3.95, 1.0, 0.4, "Steel")):
            p.cyl(r, h, (0, 0, s * z), mat, seg=24, bevel=0.07)
        p.torus(1.45, 0.045, (0, 0, s * 1.88), "Cyan", seg=64, sides=8)
        for i in range(12):  # cooling fins and the pipes that feed them
            a = TAU * i / 12
            m = Matrix.Rotation(a, 4, "Z")
            p.prism([(1.3, s * 3.5), (2.28, s * 2.95), (2.28, s * 2.3), (1.6, s * 2.05)], 0.12, "Plate", bevel=0.03, matrix=m)
            if i % 3 == 0:
                p.box((0.34, 0.5, 0.62), matrix=m @ Matrix.Translation((0, 2.2, s * 2.62)), mat="Trim", bevel=0.05)
                p.box((0.16, 0.03, 0.06), matrix=m @ Matrix.Translation((0, 2.46, s * 2.62)), mat="Cyan", bevel=0.006)
            else:
                out = Vector((-math.sin(a), math.cos(a), 0))
                p.path([out * 1.15 + Vector((0, 0, s * 3.9)), out * 1.75 + Vector((0, 0, s * 3.62)), out * 1.95 + Vector((0, 0, s * 3.1))], 0.075, "Alloy", 8)
        p.cyl(1.0, 0.12, (0, 0, s * 1.86), "Alloy", seg=32, bevel=0.03)
        p.cyl(0.34, 0.5, (0, 0, s * 1.62), "Alloy", r2=0.34, seg=24, bevel=0.03)
    root = p.object("Reactor", scene, mats)
    t = Part()
    for i in range(4):  # slim tie rods hold the two halves apart; on their own, as they must not cast bars of shadow
        a = TAU * (i + 0.5) / 4
        t.cyl(0.05, 3.9, (1.56 * math.cos(a), 1.56 * math.sin(a), 0), "Alloy", seg=12, bevel=0)
    t.object("Rods", scene, mats, root)
    g = Part()
    g.cyl(1.38, 3.7, mat="Cyan", seg=64, caps=False, bevel=0)
    g.object("Glass", scene, mats, root)
    c = Part()
    c.cyl(1.25, 3.4, mat="Cyan", seg=48, bevel=0)  # the volume Plasma.shader marches through
    c.object("Plasma", scene, mats, root)
    for name, r, z in (("RingA", 1.92, 1.12), ("RingB", 2.16, 0.0), ("RingC", 1.92, -1.12)):  # magnetic stators, slim so the plasma shows
        q = Part()
        q.lathe([(r - 0.07, z - 0.05), (r - 0.03, z - 0.08), (r + 0.06, z - 0.08), (r + 0.06, z + 0.08), (r - 0.03, z + 0.08), (r - 0.07, z + 0.05)], "Dark", 96)
        q.lathe([(r - 0.085, z - 0.014), (r - 0.06, z - 0.014), (r - 0.06, z + 0.014), (r - 0.085, z + 0.014)], "Cyan", 96)
        for i in range(8):  # a faceted armour shoe with a raised rib, then wound coil up to the next
            a, w = TAU * i / 8, TAU / 13
            q.lathe([(r + 0.0, z - 0.145), (r + 0.10, z - 0.145), (r + 0.17, z - 0.075), (r + 0.17, z + 0.075), (r + 0.10, z + 0.145), (r + 0.0, z + 0.145)], "Steel", 5, a, w, 0.012)
            q.lathe([(r + 0.16, z - 0.022), (r + 0.20, z - 0.022), (r + 0.20, z + 0.022), (r + 0.16, z + 0.022)], "Trim", 4, a + w * 0.2, w * 0.6, 0.006)
            for e in (0.1, 0.9):
                q.bolts([((r + 0.14) * math.cos(a + w * e), (r + 0.14) * math.sin(a + w * e), z + s * 0.10) for s in (-1, 1)], 0.018, (math.cos(a + w * e), math.sin(a + w * e), 0), "Trim")
            for k in range(7):
                q.lathe([(r + 0.04, z - 0.105), (r + 0.095, z - 0.08), (r + 0.095, z + 0.08), (r + 0.04, z + 0.105)], "Copper", 1, a + w + (TAU / 8 - w) * (k + 0.25) / 7, TAU / 220)
        q.object(name, scene, mats, root, crisp=25)


def energy_cell(scene, mats):
    """A throwable fuel canister: lit core behind a cage, grab collar at each end."""
    p = Part()
    p.cyl(0.062, 0.19, mat="Cyan", seg=32, bevel=0)
    for s in (-1, 1):
        p.cyl(0.085, 0.045, (0, 0, s * 0.105), "Slate", seg=32, bevel=0.01)
        p.cyl(0.060, 0.025, (0, 0, s * 0.138), "Alloy", seg=32, bevel=0.006)
        p.torus(0.086, 0.006, (0, 0, s * 0.105), "Rubber", seg=40, sides=8)
    for k in range(4):
        a = TAU * k / 4
        p.box((0.014, 0.030, 0.19), matrix=Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0.076, 0, 0)), mat="Trim", bevel=0.004)
    p.object("EnergyCell", scene, mats)


def flux(scene, mats):
    """What you are paid in: a small cut shard in a hoop."""
    p = Part()
    p.cyl(0.032, 0.055, (0, 0, 0.0275), "Cyan", r2=0.002, seg=6, bevel=0)
    p.cyl(0.002, 0.055, (0, 0, -0.0275), "Cyan", r2=0.032, seg=6, bevel=0)
    p.torus(0.048, 0.005, mat="Alloy", seg=40, sides=8)
    p.object("Flux", scene, mats)


def handrail(scene, mats):
    p = Part()
    for x in (-0.34, 0.34):
        p.cyl(0.022, 0.45, (x, 0, -0.115), "Alloy", seg=12)  # long enough to reach the plating behind
        p.cyl(0.05, 0.02, (x, 0, -0.32), "Trim", seg=12)
    t = Part()
    t.cyl(0.024, 0.80, (0, 0, 0.12), "Alloy", (1, 0, 0), seg=14, bevel=0.006)
    for x in (-0.3, 0.3):  # worn grip bands
        t.cyl(0.026, 0.03, (x, 0, 0.12), "Trim", (1, 0, 0), seg=14, bevel=0)
    bmesh.ops.scale(t.bm, vec=(1, 1.45, 0.85), space=Matrix.Translation((0, 0, -0.12)), verts=t.bm.verts)  # flat-oval tube
    me = bpy.data.meshes.new("CZ_tmp")
    t.bm.to_mesh(me)
    p.bm.from_mesh(me)
    bpy.data.meshes.remove(me)
    p.object("Handrail", scene, mats)


def bake_ao(scene, rays=20, reach=0.7):
    """Cavity occlusion into vertex colours, so rotating parts keep their depth at any angle."""
    random.seed(1)
    dirs = []
    while len(dirs) < rays:
        d = Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-1, 1)))
        if 0.05 < d.length <= 1:
            dirs.append(d.normalized())
    for ob in scene.collection.objects:
        me = ob.data
        bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
        reach = max(0.7, min(6.0, max(ob.dimensions) * 0.03))  # a hangar's corners are bigger than a console's
        colours = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        cache = {}
        worn = me.attributes.get("worn")
        for poly in me.polygons:
            edge = float(worn.data[poly.index].value) if worn else 0.0
            for li in poly.loop_indices:
                n = me.corner_normals[li].vector
                co = me.vertices[me.loops[li].vertex_index].co
                start = co.lerp(poly.center, 0.04) + n * 0.004
                key = (me.loops[li].vertex_index, round(n.x, 1), round(n.y, 1), round(n.z, 1))
                if key not in cache:
                    hits = sum(1 for d in dirs if bvh.ray_cast(start, d if d.dot(n) > 0 else -d, reach)[0] is not None)
                    cache[key] = 1 - hits / rays
                a = cache[key]
                colours.data[li].color = (a, edge, 0, 1)


# ---- Expansion units. Turret silhouettes after the CGTrader sci-fi turret collection sheet, enemies
# ---- after its combat drone pack (see REFERENCES.md): shapes only, our own geometry.

def turret_mount(scene, mats):
    """What every aimed gun rides in: a motorised gimbal. A turntable on the downloaded foot carries one bevelled ring, open at the
    top, with a geared motor drum at each trunnion. Axle at 0.72 m."""
    root = Part()
    root.cyl(0.24, 0.10, (0, 0, 0.17), "Dark", seg=32, bevel=0.008)
    broot = root.object("TurretMount", scene, mats)
    yaw = Part()
    yaw.lathe([(0.02, 0.22), (0.27, 0.22), (0.27, 0.245), (0.215, 0.245), (0.215, 0.275), (0.02, 0.275)], "Dark", 48)
    yaw.lathe([(0.225, 0.232), (0.285, 0.232), (0.285, 0.262), (0.265, 0.27), (0.225, 0.27)], "Trim", 48)
    for k in range(24):  # slewing gear
        yaw.box((0.016, 0.022, 0.030), matrix=Matrix.Rotation(TAU * k / 24, 4, "Z") @ Matrix.Translation((0.289, 0, 0.247)), mat="Trim", bevel=0.003)
    yaw.lathe([(0.02, 0.27), (0.17, 0.27), (0.17, 0.295), (0.13, 0.33), (0.10, 0.33), (0.10, 0.40), (0.02, 0.40)], "Steel", 12, bevel=0.005)
    for k in range(6):
        yaw.prism([(0.095, 0.29), (0.165, 0.29), (0.095, 0.385)], 0.018, "Slate", bevel=0.003, matrix=Matrix.Rotation(TAU * (k + 0.5) / 6, 4, "Z"))
    upright = Matrix.Translation((0, 0.01, 0.72)) @ Matrix.Rotation(math.pi / 2, 4, "X")  # the ring stands across the barrel
    open_, span = math.radians(-215), math.radians(250)
    yaw.lathe([(0.262, -0.055), (0.285, -0.075), (0.325, -0.075), (0.345, -0.05), (0.345, 0.05), (0.325, 0.075), (0.285, 0.075), (0.262, 0.055)], "Slate", 44, open_, span, matrix=upright)
    yaw.lathe([(0.343, -0.026), (0.356, -0.020), (0.356, 0.020), (0.343, 0.026)], "Trim", 40, open_ + 0.15, span - 0.3, matrix=upright)
    for k in range(25):  # teeth of the drive, let into the ring's flank
        a = open_ + span * (k + 0.5) / 25
        yaw.box((0.018, 0.012, 0.008), matrix=upright @ Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0.305, 0, 0.078)), mat="Trim", bevel=0.002)
    for s in (-1, 1):  # motor drums
        side = Matrix.Translation((s * 0.305, 0.01, 0.72)) @ Matrix.Rotation(s * math.pi / 2, 4, "Y")
        yaw.lathe([(0.01, -0.10), (0.045, -0.10), (0.045, -0.04), (0.095, -0.03), (0.105, 0.0), (0.105, 0.05), (0.085, 0.075), (0.01, 0.075)], "Steel", 28, bevel=0.005, matrix=side)
        yaw.lathe([(0.01, 0.07), (0.045, 0.07), (0.04, 0.085), (0.01, 0.085)], "Dark", 24, matrix=side)
        yaw.bolts([tuple(side @ Vector((0.068 * math.cos(TAU * k / 6), 0.068 * math.sin(TAU * k / 6), 0.078))) for k in range(6)], 0.008, (s, 0, 0), "Trim")
    yaw.object("Yaw", scene, mats, broot, (0, 0, 0.42), crisp=28)


HALL = (60.0, 45.0, 120.0, 30.0)  # Layout.Half and Layout.Chamfer
RISE = 9.0  # the hall's middle stands this much above the reactor: Layout.Center.y
FRONT = HALL[2] - 7.2  # the near bulkhead's face, Layout.AlcoveFront from the hall's middle
SILL = -5.0  # where the armour stops and the glass begins, from the hall's middle: 4 m above the reactor
RIBS = (70.0, 30.0, -10.0, -50.0, -90.0)  # every 40 m, one over each arch of Layout.Portals


def section(d=0.0):
    """The hall's section, d metres in from the hull, as (x, z) from the lower right corner over the vault to the lower left."""
    X, Y, _, c = HALL
    k = d * (math.sqrt(2) - 1)
    right = [(X - d, d - Y), (X - d, Y - c - k), (X - c - k, Y - d)]
    return right + [(-x, z) for x, z in reversed(right)]


def slab(p, poly, low, high, mat, bevel=0.05):
    """A flat plate: an outline seen from above, as (x, y), between two heights."""
    m = Matrix(((0, 1, 0, 0), (0, 0, 1, 0), (1, 0, 0, 0), (0, 0, 0, 1)))  # a prism runs along x; stand it on end
    p.prism(poly, high - low, mat, x=(low + high) / 2, bevel=bevel, matrix=m)


def clip(poly, a, b, c):
    """The part of a polygon where a*x + b*z <= c."""
    out = []
    for q, r in zip(poly, poly[1:] + poly[:1]):
        dq, dr = a * q[0] + b * q[1] - c, a * r[0] + b * r[1] - c
        if dq <= 0:
            out.append(q)
        if dq * dr < 0:
            t = dq / (dq - dr)
            out.append((q[0] + (r[0] - q[0]) * t, q[1] + (r[1] - q[1]) * t))
    return out


class Glazing:
    """Window panes, with their own 0 to 1 coordinates so the shader can gather dust along the edges."""
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def pane(self, points, uvs):
        face = self.bm.faces.new([self.bm.verts.new(q) for q in points])
        for loop, uv in zip(face.loops, uvs):
            loop[self.uv].uv = uv


def arena_box(scene, mats):
    """An orbital hangar 120 x 90 x 240 m. Below, a deep industrial pit between armoured walls (ArenaBuilder.Plating hangs the
    bulkhead modules on them); above, a vault of glass in wide spans between five great ribs. After the hangars in REFERENCES.md."""
    p, g = Part(), Glazing()
    X, Y, Z, C = HALL
    across = Matrix.Rotation(math.pi / 2, 4, "Z")  # a prism's profile then lies in the hall's section
    wall = lambda y: Matrix.Translation((0, y, 0)) @ across
    along = Vector((0, 1, 0))

    def face(a, b):
        """A strip of the section from a to b: its middle, the way up it, the way into the hall, and its width."""
        up = Vector((b[0] - a[0], 0, b[1] - a[1]))
        wide = up.length
        up.normalize()
        mid = Vector(((a[0] + b[0]) / 2, 0, (a[1] + b[1]) / 2))
        n = along.cross(up)
        return mid, up, n if n.dot(mid) < 0 else -n, wide

    def window(a, b, y, run, cols):
        """One span of glass between two ribs: a pane in every light, and only a slim mullion between."""
        mid, up, n, wide = face(a, b)
        frame = Matrix((up, along, n)).transposed().to_4x4()
        at = mid + along * y
        for e in (-1, 1):
            p.box((0.7, run, 1.1), matrix=Matrix.Translation(at + up * e * (wide / 2 - 0.2) - n * 0.1) @ frame, mat="Steel", bevel=0.16)
        for k in range(1, cols):
            p.box((wide, 0.34, 0.8), matrix=Matrix.Translation(at + along * run * (k / cols - 0.5) - n * 0.12) @ frame, mat="Steel", bevel=0.1)
        for c in range(cols):
            g.pane([at + up * wide * (v - 0.5) + along * run * (u - 0.5 * cols) / cols - n * 0.15 for u, v in ((c, 0), (c + 1, 0), (c + 1, 1), (c, 1))], ((0, 0), (1, 0), (1, 1), (0, 1)))

    foot, shoulder, crown = section()[:3]
    edges = [FRONT, *RIBS, -Z]
    for a, b in zip(edges, edges[1:]):
        y, run, cols = (a + b) / 2, a - b, 2 if a - b > 35 else 1
        for s in (-1, 1):
            side = lambda q: (q[0] * s, q[1])
            window(side((X, SILL)), side(shoulder), y, run, cols)
            window(side(shoulder), side(crown), y, run, cols)
            window(side(crown), side((2.6, Y)), y, run, cols)
            # The lower wall: a dark backing for the modules, a sill you could walk on, a service gallery and its conduits.
            p.box((0.4, run, 40.4), (s * (X + 0.3), y, (SILL - Y) / 2), "Dark", bevel=0)
            p.box((2.6, run, 0.9), (s * (X - 1.0), y, SILL - 0.3), "Steel", bevel=0.2)
            p.box((0.08, run * 0.86, 0.14), (s * (X - 2.36), y, SILL - 0.3), "Cool", bevel=0)
            p.box((3.2, run, 0.5), (s * (X - 1.5), y, -24.0), "Steel", bevel=0.12)
            p.box((0.1, run * 0.8, 0.12), (s * (X - 3.14), y, -24.0), "Lamp", bevel=0)
            for z in (-22.7, -23.2):
                p.cyl(0.05, run, (s * (X - 3.0), y, z), "Trim", (0, 1, 0), seg=6, bevel=0)
            for dz, r, mat in ((-25.3, 0.55, "Trim"), (-26.6, 0.36, "Rubber"), (-27.5, 0.36, "Rubber")):
                p.cyl(r, run, (s * (X - 1.3), y, dz), mat, (0, 1, 0), seg=12, bevel=0)

    for k, y in enumerate(RIBS):  # the great ribs: a deep web between two flanges, and buttresses down to the pit
        for lo, hi, width, mat, bev in ((-0.4, 2.4, 1.5, "Steel", 0.16), (2.3, 3.1, 3.4, "Plate2", 0.22), (-0.5, 0.6, 3.8, "Plate", 0.16), (-3.2, -0.9, 2.6, "Plate2", 0.3)):
            a, b = section(lo), section(hi)
            for i in range(5):
                p.prism([a[i], a[i + 1], b[i + 1], b[i]], width, mat, bevel=bev, matrix=wall(y))
        for s in (-1, 1):
            p.prism([(s * X, -Y), (s * (X - 8.0), -Y), (s * (X - 7.0), -Y + 5), (s * (X - 3.4), SILL - 9), (s * (X - 3.4), SILL - 0.5), (s * X, SILL - 0.5)], 3.0, "Slate", bevel=0.28, matrix=wall(y))
            p.prism([(s * (X - 1), -Y + 2), (s * (X - 6.0), -Y + 2), (s * (X - 2.6), SILL - 10), (s * (X - 1), SILL - 10)], 3.5, "Plate2", bevel=0.14, matrix=wall(y))
            p.box((0.1, 0.3, 12.0), (s * (X - 3.5), y, SILL - 4.5), "Cool", bevel=0)
            for cx, cz in ((X - 1.6, Y - C + 0.3), (X - C + 0.3, Y - 1.6)):  # knuckles where the section turns
                p.box((4.4, 4.6, 4.4), matrix=Matrix.Translation((s * cx, y, cz)) @ Matrix.Rotation(s * math.radians(-22.5 if cz < 30 else -67.5), 4, "Y"), mat="Slate", bevel=0.5)

    # The spine of the vault: a slim keel with the hangar's lamps in it (Hull.shader lights from here).
    p.box((5.0, 2 * Z, 0.5), (0, 0, Y + 0.3), "Dark", bevel=0)
    for s in (-1, 1):
        p.box((0.6, 2 * Z - 8, 1.8), (s * 2.5, -4, Y - 0.5), "Steel", bevel=0.14)
    for k in range(5):
        y = 90 - 40 * k
        p.prism([(y - 7, Y), (y + 7, Y), (y + 5.6, Y - 2.2), (y - 5.6, Y - 2.2)], 4.6, "Steel", bevel=0.16)
        for dx in (-1.3, 0, 1.3):
            p.box((0.6, 9.6, 0.16), (dx, y, Y - 2.24), "Lamp", bevel=0.03)

    # The pit: broad decks with sunken conduit runs between them, crane rails, and low lights along the edges.
    p.box((2 * X, 2 * Z, 0.4), (0, 0, -Y - 3.4), "Dark", bevel=0)
    decks = ((-60, -37), (-33, -12), (-8, 8), (12, 33), (37, 60))
    for d, (x0, x1) in enumerate(decks):
        for k in range(6):
            a, b = (edges + [None])[k], (edges + [None])[k + 1]
            if b is None:
                break
            p.box((x1 - x0 - 0.3, a - b - 0.5, 3.2), ((x0 + x1) / 2, (a + b) / 2, -Y - 1.6), "Plate" if (d + k) % 3 else "Plate2", bevel=0.25)
            w = (x1 - x0) * (0.34 if (d * 2 + k) % 3 else 0.5)
            p.box((w, (a - b) * 0.42, 0.5), ((x0 + x1) / 2 + (d % 2 - 0.5) * 3, (a + b) / 2 + (k % 2 - 0.5) * (a - b) * 0.34, -Y + 0.2), "Slate", bevel=0.16)
            p.vents(((x0 + x1) / 2, (a + b) / 2 - (k % 2 - 0.5) * (a - b) * 0.45, -Y + 0.03), (w, 0.5, 0.06), 6, 1.3, (0, 1, 0), "Dark")
        for x in (x0, x1):
            if abs(x) < 59:
                p.box((0.5, 2 * Z, 0.7), (x, 0, -Y + 0.05), "Trim", bevel=0.1)
                p.box((0.06, 2 * Z - 2, 0.2), (x + (0.28 if x == x1 else -0.28), 0, -Y - 0.5), "Trench", bevel=0)
    for x in (-35, -10, 10, 35):
        for dx, r, mat in ((-1.1, 0.5, "Trim"), (0.1, 0.34, "Rubber"), (0.9, 0.34, "Rubber")):
            p.cyl(r, 2 * Z, (x + dx, 0, -Y - 2.5), mat, (0, 1, 0), seg=10, bevel=0)
        for k in range(24):
            p.box((4.4, 0.5, 0.4), (x, Z - 5 - 10 * k, -Y - 0.1), "Steel", bevel=0.05)
    for s in (-1, 1):  # crane rails, and a gantry parked down one side
        p.box((0.9, 2 * Z - 10, 1.0), (s * 24, 0, -Y + 0.5), "Steel", bevel=0.12)
        for y in (62, 4, -66):
            for dx in (-5, 5):
                p.box((1.0, 1.4, 9.0), (s * 46 + dx, y, -Y + 4.5), "Slate", bevel=0.2)
            p.box((12.4, 1.8, 1.5), (s * 46, y, -Y + 9.4), "Plate2", bevel=0.25)
            p.box((2.4, 2.6, 1.8), (s * 46 + 1.5, y, -Y + 8.1), "Steel", bevel=0.2)
            p.box((8.0, 0.2, 0.16), (s * 46, y - 0.95, -Y + 9.0), "Lamp", bevel=0)

    # Far end: armour to above the gates, and over it one great window on the planet.
    top = lambda x: min(Y, X + Y - C - abs(x))
    brow = 1.0
    p.box((2 * X, 0.6, Y + brow), (0, -Z - 0.5, (brow - Y) / 2), "Dark", bevel=0)
    p.prism([(-Z - 0.4, brow - 2.6), (-Z + 3.4, brow - 1.2), (-Z + 3.4, brow + 0.5), (-Z - 0.4, brow + 1.0)], 2 * X, "Steel", bevel=0.25)
    p.box((2 * X - 14, 0.1, 0.2), (0, -Z + 3.44, brow - 0.3), "Cool", bevel=0)
    for x in (-34, 0, 34):
        p.prism([(-Z - 0.4, -Y), (-Z + 9.0, -Y), (-Z + 7.4, -Y + 7), (-Z + 3.0, -14), (-Z + 3.0, brow - 1.5), (-Z - 0.4, brow - 1.5)], 3.4, "Slate", x=x, bevel=0.3)
        p.prism([(-Z - 0.4, -Y + 3), (-Z + 7.4, -Y + 3), (-Z + 2.2, -16), (-Z - 0.4, -16)], 4.0, "Plate2", x=x, bevel=0.16)
    for x in (-30, 0, 30):
        p.box((1.3, 2.4, top(x) - brow), (x, -Z + 0.2, (top(x) + brow) / 2), "Steel", bevel=0.25)
    rim = [(X, brow), (X, Y - C), (X - C, Y), (C - X, Y), (-X, Y - C), (-X, brow)]
    for a, b in zip(rim, rim[1:]):
        p.prism([a, b, (b[0] * 0.965, b[1] * 0.955 if b[1] > 1 else b[1]), (a[0] * 0.965, a[1] * 0.955 if a[1] > 1 else a[1])], 2.6, "Plate2", bevel=0.25, matrix=wall(-Z + 0.3))
    for x0, x1 in ((-60, -30), (-30, 0), (0, 30), (30, 60)):
        poly = [(x0, brow), (x1, brow), (x1, top(x1)), (x0, top(x0))]
        g.pane([(x, -Z - 0.1, z) for x, z in poly], [((x - x0) / 30, (z - brow) / (Y - brow)) for x, z in poly])

    # Near end: the bulkhead the reactor is sunk in. A stepped octagonal frame round it, and buttresses that carry the bridge.
    for x0, x1, z0, z1 in ((-X, -9.5, -Y, Y), (9.5, X, -Y, Y), (-9.5, 9.5, 9.5 - RISE, Y), (-9.5, 9.5, -Y, -9.5 - RISE)):
        p.box((x1 - x0, 0.3, z1 - z0), ((x0 + x1) / 2, FRONT + 0.35, (z0 + z1) / 2), "Dark", bevel=0)
    p.box((2 * X, 0.4, 2 * Y), (0, Z + 0.2, 0), "Dark", bevel=0)
    k8 = 1 / math.cos(TAU / 16)
    frame = Matrix.Translation((0, 0, -RISE)) @ Matrix.Rotation(math.pi / 2, 4, "X")
    for r0, r1, d, mat, bev in ((7.9, 10.4, 0.9, "Plate2", 0.25), (10.2, 11.6, 2.0, "Steel", 0.3), (11.5, 14.2, 1.1, "Plate", 0.3)):
        p.lathe([(q * k8, z) for q, z in ((r0, -FRONT - 0.3), (r0, d - FRONT - 0.3), (r0 + 0.5, d - FRONT), (r1 - 0.5, d - FRONT), (r1, d - FRONT - 0.3), (r1, -FRONT - 0.3))], mat, 8, TAU / 16, bevel=0.0, matrix=frame)
    for i in range(8):
        a = TAU * i / 8 + TAU / 16
        m = Matrix.Translation((0, FRONT - 1.2, -RISE)) @ Matrix.Rotation(-a, 4, "Y")
        p.box((5.4, 2.6, 1.9), matrix=m @ Matrix.Translation((12.4 * k8, 0, 0)), mat="Slate", bevel=0.35)
        p.box((2.6, 0.1, 0.16), matrix=m @ Matrix.Translation((12.4 * k8, -1.34, 0)), mat="Cool", bevel=0)
        m = Matrix.Translation((0, FRONT, -RISE)) @ Matrix.Rotation(-TAU * i / 8, 4, "Y")  # the middle of each side: plates, ducts and bolts
        for r, w, d, mat in ((12.85, 7.2, 1.15, "Plate2"), (9.1, 4.6, 0.95, "Slate")):
            p.box((1.9 if r > 10 else 1.5, 0.5, w), matrix=m @ Matrix.Translation((r, -d, 0)), mat=mat, bevel=0.12)
            for e in (-1, 1):
                p.box((2.3 if r > 10 else 1.9, 0.6, 0.5), matrix=m @ Matrix.Translation((r, -d, e * (w / 2 + 0.6))), mat="Trim", bevel=0.12)
                p.bolts([tuple(m @ Vector((r + q, -d - 0.26, e * (w / 2 - 0.4)))) for q in (-0.55, 0.55)], 0.12, (0, -1, 0), "Steel")
            for q in range(-4, 5):
                p.box((0.9, 0.08, 0.16), matrix=m @ Matrix.Translation((r, -d - 0.26, q * w / 13)), mat="Dark", bevel=0)
        for q in (10.55, 10.95):
            p.box((0.16, 0.16, 7.4), matrix=m @ Matrix.Translation((q, -2.08, 0)), mat="Rubber", bevel=0.04)
    for s in (-1, 1):
        for x, deep in ((21.0, 3.4), (41.0, 2.4)):
            p.prism([(FRONT + 0.3, -Y), (FRONT - 2.6 * deep, -Y), (FRONT - 2.2 * deep, -Y + 8), (FRONT - deep, -RISE - 7), (FRONT - deep, 22), (FRONT - deep * 0.5, 30), (FRONT - deep * 0.5, Y), (FRONT + 0.3, Y)], 3.2, "Slate", x=s * x, bevel=0.3)
            p.prism([(FRONT + 0.3, -Y + 4), (FRONT - 2.0 * deep, -Y + 4), (FRONT - 0.6 * deep, -RISE - 9), (FRONT - 0.6 * deep, 18), (FRONT + 0.3, 18)], 4.2, "Plate2", x=s * x, bevel=0.18)
            p.box((0.3, 0.1, 9.0), (s * x, FRONT - deep - 0.06, 5), "Cool", bevel=0)
    for z, d in ((SILL + 15.5, 2.2), (-31.0, 2.6)):  # two great girders across
        for s in (-1, 1):
            p.prism([(FRONT + 0.3, z - 1.9), (FRONT - d * 0.5, z - 1.9), (FRONT - d, z - 1.1), (FRONT - d, z + 1.1), (FRONT - d * 0.5, z + 1.9), (FRONT + 0.3, z + 1.9)], X - 13.5 if z > 0 else X, "Steel", x=s * ((X + 13.5) / 2 if z > 0 else X / 2), bevel=0.2)
    root = p.object("ArenaBox", scene, mats, recalc=True)
    me = bpy.data.meshes.new("CZ_Window")
    g.bm.to_mesh(me)
    g.bm.free()
    me.materials.append(mats[0])
    ob = bpy.data.objects.new("CZ_Window", me)
    scene.collection.objects.link(ob)
    ob.parent = root
    p = Part()  # one lamp's light on the dust, hanging down from the origin and opening out
    p.cyl(5.5, 22.0, (0, 0, -11), "Lamp", r2=2.0, seg=64, caps=False, bevel=0)
    p.bm.normal_update()
    p.object("LightShaft", scene, mats)


def portal(scene, mats):
    """An arch that stands clear of the walls: two leaning legs, chamfered knees and a truss, with hardpoints let into its inner
    face. Layout.Foot, Knee and Crown draw the same line. Origin on the reactor's axis."""
    foot, knee, crown, floor, roof = Vector((30, -36)), Vector((26, 12)), Vector((14, 24)), -36.0, 54.0
    p = Part()
    across = Matrix.Rotation(math.pi / 2, 4, "Z")
    def off(a, b, d):  # the line from a to b, moved d outwards
        t = (b - a).normalized()
        n = Vector((t.y, -t.x))
        return a + n * d, b + n * d
    def strip(pts, near, far, width, mat, bevel):
        """A band along the line through pts, mitred at every bend."""
        for s in (-1, 1):
            inner, outerline = [], []
            for d, line in ((near, inner), (far, outerline)):
                for i, q in enumerate(pts):
                    ts = [(pts[k + 1] - pts[k]).normalized() for k in (i - 1, i) if 0 <= k < len(pts) - 1]
                    ns = [Vector((t.y, -t.x)) for t in ts]
                    n = sum(ns, Vector((0, 0)))
                    n.normalize()
                    line.append(q + n * (d / max(0.3, n.dot(ns[0]))))
            for i in range(len(pts) - 1):
                poly = [inner[i], inner[i + 1], outerline[i + 1], outerline[i]]
                p.prism([(s * q.x, q.y) for q in poly], width, mat, bevel=bevel, matrix=across)
    line = [foot, knee, crown, Vector((0, 24))]
    strip(line, 0.05, 0.6, 2.6, "Plate", 0.12)      # the inner flange, which carries the plates
    strip(line, 0.55, 2.1, 1.4, "Slate", 0.1)       # the web
    strip(line[:3], 2.0, 2.8, 3.0, "Steel", 0.16)   # the outer flange
    up = (knee - foot).normalized()
    for s in (-1, 1):
        for e in (-1, 1):  # a lit edge down each leg, so the depth of the hangar can be read
            for lo, hi in ((0.30, 0.62), (0.82, 0.98)):
                a, b = off(foot + (knee - foot) * lo, foot + (knee - foot) * hi, 0.3)
                p.rod((s * a.x, e * 1.31, a.y), (s * b.x, e * 1.31, b.y), 0.06, "Cool", 6)
        for t in (0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.84, 0.94):  # stiffeners across the web
            q = foot.lerp(knee, t)
            m = Matrix.Translation((s * (q.x + 1.35), 0, q.y)) @ Matrix.Rotation(s * math.atan2(up.x, up.y), 4, "Y")
            p.box((1.6, 2.5, 0.26), matrix=m, mat="Trim", bevel=0.06)
        # the foot: a splayed shoe bolted to the floor of the pit
        p.prism([(s * 28.0, floor), (s * 37.5, floor), (s * 36.6, floor + 1.4), (s * 33.4, floor + 7.5), (s * 29.0, floor + 3.0)], 5.0, "Slate", bevel=0.25, matrix=across)
        for y in (-0.8, 0.8):  # braces to the hull's rib, and hangers up to the vault
            p.rod((s * 28.4, y, 11.5), (s * 57.5, y, 22.5), 0.42, "Steel", 12)
            p.rod((s * 29.2, y, 3.0), (s * 57.5, y, 21.0), 0.24, "Trim", 8)
            p.rod((s * 17.5, y, 26.0), (s * 31.0, y, 51.5), 0.36, "Steel", 12)
            p.rod((s * 3.2, y, 28.0), (s * 2.4, y, roof - 2), 0.28, "Steel", 10)
    for y in (-1.1, 1.1):  # the truss above
        p.box((37.0, 0.5, 0.6), (0, y, 28.2), "Steel", bevel=0.1)
        for i in range(10):
            x, e = -14.4 + 3.2 * i, 1 if i % 2 else -1
            p.rod((x - 1.6, y, 26.2 - 1.7 * e), (x + 1.6, y, 26.2 + 1.7 * e), 0.16, "Trim", 8)
    for i in range(6):
        p.box((0.4, 2.2, 0.4), (-16 + 6.4 * i, 0, 28.2), "Trim", bevel=0.06)
    p.object("Portal", scene, mats, crisp=30)


def deck_pylon(scene, mats):
    """A slim armoured mast that stands in the pit and leans its head in under the flight path. Origin on the reactor's axis, for x > 0."""
    p = Part()
    across = Matrix.Rotation(math.pi / 2, 4, "Z")
    # Blender's x is Unity's turned about, so the one that stands at x > 0 there is drawn at x < 0.
    flip = lambda poly: [(-x, z) for x, z in poly]
    p.prism(flip([(17.3, -36), (20.6, -36), (20.0, -22), (18.9, -11.5), (17.6, -6.2), (14.6, -8.35), (15.9, -11.5), (16.9, -22)]), 1.9, "Slate", bevel=0.2, matrix=across)
    for y in (-1.05, 1.05):  # cheek plates with a cut edge
        p.prism(flip([(17.9, -33), (19.9, -33), (19.3, -22), (18.3, -12), (17.2, -7.0), (15.3, -8.5), (16.5, -12), (17.4, -22)]), 0.4, "Plate2", bevel=0.1, matrix=Matrix.Translation((0, y, 0)) @ across)
        for k in range(5):
            p.box((1.0, 0.06, 0.16), (-17.5, y * 1.2, -14.5 + 0.6 * k), "Dark", bevel=0)
    p.prism(flip([(15.6, -36), (22.8, -36), (21.8, -34.2), (16.4, -34.2)]), 4.4, "Steel", bevel=0.2, matrix=across)
    for z in (-29.0, -18.0):
        p.prism(flip([(16.8, z - 0.5), (20.5, z - 0.5), (20.3, z + 0.5), (16.7, z + 0.5)]), 2.7, "Steel", bevel=0.1, matrix=across)
    for y in (-0.6, 0.0, 0.6):  # feeds climbing its back
        p.path([(-21.0, y, -35), (-20.6, y, -22), (-19.5, y, -11.5), (-18.0, y, -6.6)], 0.13, "Rubber", 8)
    tilt = Matrix.Translation((-16, 0, -7)) @ Matrix.Rotation(math.atan2(0.6, 0.8), 4, "Y")  # the shoe under the seat
    p.box((3.3, 3.3, 0.7), matrix=tilt @ Matrix.Translation((0, 0, -0.5)), mat="Steel", bevel=0.14)
    p.object("DeckPylon", scene, mats, crisp=30)


# Half sizes across the bay and along it, as in Layout.Hardpoints.
PADS = ((1.5, 1.5), (2.2, 1.2), (1.9, 1.2))


def hardpoints(scene, mats):
    """A flush armoured seat: a dished plate in a bolted frame, its lit corners the only thing that says a weapon goes here."""
    for i, (a, b) in enumerate(PADS):
        p = Part()
        p.box((2 * a, 2 * b, 0.10), (0, 0, -0.05), "Plate2", bevel=0.02)
        for s in (-1, 1):
            p.box((2 * a + 0.2, 0.16, 0.14), (0, s * (b + 0.02), -0.03), "Steel", bevel=0.04)
            p.box((0.16, 2 * b + 0.2, 0.14), (s * (a + 0.02), 0, -0.03), "Steel", bevel=0.04)
            for t in (-1, 1):
                p.box((0.42, 0.035, 0.02), (s * (a - 0.32), t * (b - 0.13), 0.005), "Cyan", bevel=0)
                p.box((0.035, 0.42, 0.02), (s * (a - 0.13), t * (b - 0.32), 0.005), "Cyan", bevel=0)
                p.bolts([(s * (a + 0.02), t * (b + 0.02), 0.045)], 0.045, (0, 0, 1), "Trim")
        for y in (-0.75, 0.75):
            p.tube(0.58, 0.52, 0.05, (0, y, 0.0), "Steel", seg=32)
            p.cyl(0.52, 0.02, (0, y, 0.0), "Dark", seg=32, bevel=0)
        for x in (-1, 1):
            p.vents((x * (a - 0.5), 0, 0.002), (0.34, 0.05, 0.01), 5, 0.14, (0, 1, 0), "Dark")
        p.object(f"Hardpoint{i}", scene, mats, crisp=30)


def command_deck(scene, mats):
    """The platform you stand on, run out of the bulkhead over the bay on three brackets (Layout.Platform). A recessed grating in the
    middle of it, a rail round the edge with a gate to fly through. Origin on the reactor's axis."""
    p = Part()
    back, front, half, cut, top = -1.2, -9.0, 6.5, 2.4, -2.05
    shape = lambda d: [(-half + d, back), (half - d, back), (half - d, front + cut + d * 0.4), (half - cut - d * 0.4, front + d), (-half + cut + d * 0.4, front + d), (-half + d, front + cut + d * 0.4)]
    gx, g0, g1 = 2.1, -7.4, -2.6  # the grating's half width, and where it runs
    for poly in ([(-half, back), (-gx, back), (-gx, front), (-half + cut, front), (-half, front + cut)], [(gx, back), (half, back), (half, front + cut), (half - cut, front), (gx, front)],
                 [(-gx, back), (gx, back), (gx, g1), (-gx, g1)], [(-gx, g0), (gx, g0), (gx, front), (-gx, front)]):
        slab(p, poly, top - 0.5, top - 0.02, "Plate", 0.03)
    for s in (-1, 1):  # tread plates either side
        for k in range(3):
            slab(p, [(s * 2.45, -1.6 - 2.2 * k), (s * 5.0, -1.6 - 2.2 * k), (s * 5.0, -3.6 - 2.2 * k), (s * 2.45, -3.6 - 2.2 * k)], top - 0.05, top + 0.02, "Plate2", 0.015)
        slab(p, [(s * 0.15, g0 - 0.35), (s * 1.95, g0 - 0.35), (s * 1.95, front + 0.45), (s * 0.15, front + 0.45)], top - 0.05, top + 0.02, "Plate2", 0.015)  # and two at the bow, cleated
        for k in range(6):
            p.box((1.3, 0.035, 0.02), (s * 1.05, g0 - 0.5 - 0.11 * k, top + 0.025), "Dark", bevel=0.004)
        p.bolts([(s * x, y, top + 0.02) for x in (0.27, 1.83) for y in (g0 - 0.47, front + 0.57)], 0.035, (0, 0, 1), "Trim")
        p.box((0.16, g1 - g0 + 0.3, 0.16), (s * (gx + 0.02), (g0 + g1) / 2, top - 0.05), "Trim", bevel=0.03)
        p.box((0.03, g1 - g0, 0.05), (s * (gx - 0.08), (g0 + g1) / 2, top - 0.3), "Trench", bevel=0)
    for y in (g0, g1):
        p.box((2 * gx + 0.3, 0.16, 0.16), (0, y, top - 0.05), "Trim", bevel=0.03)
    for k in range(int((g1 - g0) / 0.16)):
        p.box((2 * gx, 0.035, 0.07), (0, g0 + 0.08 + 0.16 * k, top - 0.06), "Steel", bevel=0)
    for x in (-1.4, -0.7, 0, 0.7, 1.4):
        p.box((0.05, g1 - g0, 0.08), (x, (g0 + g1) / 2, top - 0.08), "Trim", bevel=0)
    rim = shape(0)
    for a, b in zip(rim[1:], rim[2:] + rim[:1]):  # fascia, a lit line in it, and the rail
        a, b = Vector((*a, 0)), Vector((*b, 0))
        if a.y == back and b.y == back:
            continue
        way = (b - a).normalized()
        n = way.cross(Vector((0, 0, 1)))
        m = lambda z, d=0.0: Matrix.Translation((a + b) / 2 + Vector((0, 0, z)) + n * d) @ Matrix((way, -n, Vector((0, 0, 1)))).transposed().to_4x4()
        L = (b - a).length
        p.box((L + 0.1, 0.3, 0.85), matrix=m(top - 0.42), mat="Steel", bevel=0.08)
        p.box((L * 0.86, 0.05, 0.06), matrix=m(top - 0.5, 0.16), mat="Cool", bevel=0)
        gate = abs(way.x) > 0.99
        for lo, hi in ((0.03, 0.2), (0.8, 0.97)) if gate else ((0.03, 0.97),):
            q, r = a.lerp(b, lo) - n * 0.1, a.lerp(b, hi) - n * 0.1
            for z, rad in ((top + 0.95, 0.045), (top + 0.5, 0.025)):
                p.rod((*q.xy, z), (*r.xy, z), rad, "Trim", 10)
            posts = max(2, int((r - q).length / 1.3) + 1)
            for k in range(posts):
                c = q.lerp(r, k / (posts - 1))
                p.box((0.07, 0.07, 1.0), (c.x, c.y, top + 0.48), "Steel", bevel=0.015)
    for s in (-1, 1):  # the wings (Layout.Wings): a tapering box girder either side with seats let into its top
        p.prism([(s * 6.2, -2.62), (s * 19.6, -2.62), (s * 19.6, -3.3), (s * 15.0, -4.3), (s * 6.2, -5.6)], 3.0, "Slate", bevel=0.14, matrix=Matrix.Translation((0, -5, 0)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
        for y in (-6.75, -3.25):
            p.prism([(s * 6.2, -2.5), (s * 19.9, -2.5), (s * 19.9, -3.1), (s * 6.2, -3.4)], 0.3, "Steel", bevel=0.07, matrix=Matrix.Translation((0, y, 0)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
            p.box((12.0, 0.05, 0.08), (s * 13.0, y + (0.17 if y > -5 else -0.17), -2.85), "Cool", bevel=0)
        for x in (7.7, 11.6, 15.6):
            p.box((0.8, 3.2, 0.1), (s * x, -5, -2.62), "Plate2", bevel=0.03)
        p.rod((s * 6.0, -1.4, -14), (s * 17.0, -4.2, -3.9), 0.34, "Steel", 12)
        p.rod((s * 6.0, -1.4, -9), (s * 12.5, -4.2, -4.6), 0.22, "Trim", 10)
    for x in (-4.6, 0, 4.6):  # the brackets that carry it
        p.prism([(back, -8.2), (back, top - 0.5), (front + 0.9, top - 0.5), (front + 0.9, top - 0.85), (-3.2, -5.2)], 0.5, "Slate", x=x, bevel=0.08)
        p.prism([(back, -8.6), (back, top - 0.5), (back - 0.5, top - 0.5), (back - 0.5, -8.6)], 0.9, "Steel", x=x, bevel=0.08)
        p.box((0.8, 7.0, 0.2), (x, -4.8, top - 0.6), "Steel", bevel=0.04)
    p.object("CommandDeck", scene, mats, crisp=30)


def ice_shards(scene, mats):
    """Splinters of frozen hull for SHATTER: six-sided, chisel-ended crystals with cut edges."""
    random.seed(7)
    for i, (r, h) in enumerate(((0.16, 0.75), (0.24, 0.5), (0.11, 0.9))):
        p = Part()
        t = bmesh.new()
        rings = []
        for z, k in ((-h / 2, 0.25), (-h * 0.28, 0.95), (h * 0.18, 1.0), (h / 2, 0.12)):
            lean = (random.uniform(-0.05, 0.05), random.uniform(-0.05, 0.05))
            rings.append([t.verts.new((lean[0] + r * k * random.uniform(0.8, 1.15) * math.cos(TAU * q / 6), lean[1] + r * k * random.uniform(0.8, 1.15) * math.sin(TAU * q / 6), z + random.uniform(-0.04, 0.04))) for q in range(6)])
        for a, b in zip(rings, rings[1:]):
            for q in range(6):
                t.faces.new((a[q], a[(q + 1) % 6], b[(q + 1) % 6], b[q]))
        t.faces.new(rings[0])
        t.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        p._add(t, Matrix.Identity(4), "White", 0.016)
        p.object(f"IceShard{i}", scene, mats, crisp=10)


ALCOVE = (1.2, 3.2)  # Layout.AlcoveFront and AlcoveReach: where its face stands, and the niche's half width


def alcove(scene, mats):
    """The reactor's housing: an armoured collar on the near bulkhead with an octagonal niche sunk in it."""
    face, reach = -ALCOVE[0], ALCOVE[1]
    p = Part()
    across = Matrix.Rotation(math.pi / 2, 4, "Z")
    out = Matrix.Rotation(math.pi / 2, 4, "X")  # a lathe about the line of sight; its z runs towards the player
    k = 1 / math.cos(TAU / 16)  # an octagon's corners stand further out than its flats
    def ring(profile, mat, bevel=0.0):
        p.lathe([(q * k, z) for q, z in profile], mat, 8, TAU / 16, bevel=bevel, matrix=out)
    def eight(w):
        c = w * math.tan(TAU / 16)
        half = [(c, -w), (w, -c), (w, c), (c, w)]
        return half + [(-x, z) for x, z in reversed(half)]
    outer, inner = eight(8.0), eight(reach + 0.35)
    def panel(poly, gap):  # pulled in from its seams
        mx, mz = sum(q[0] for q in poly) / 4, sum(q[1] for q in poly) / 4
        return [(x + (mx - x) * gap / max(0.1, math.hypot(mx - x, mz - z)), z + (mz - z) * gap / max(0.1, math.hypot(mx - x, mz - z))) for x, z in poly]
    for i in range(8):
        j = (i + 1) % 8
        poly = [inner[i], outer[i], outer[j], inner[j]]
        p.prism(poly, 0.4, "Dark", bevel=0, matrix=Matrix.Translation((0, face + 0.32, 0)) @ across)
        mids = [tuple((a + b) / 2 for a, b in zip(inner[q], outer[q])) for q in (i, j)]
        for quad, mat in (([inner[i], mids[0], mids[1], inner[j]], "Plate"), ([mids[0], outer[i], outer[j], mids[1]], "Plate2")):
            p.prism(panel(quad, 0.2), 0.24, mat, bevel=0.07, matrix=Matrix.Translation((0, face + 0.06, 0)) @ across)
        a, b = Vector((-inner[i][0], face - 0.02, inner[i][1])), Vector((-outer[i][0], face - 0.02, outer[i][1]))  # across turns x about
        way = (b - a).normalized()
        side = Vector((0, 1, 0)).cross(way)
        m = Matrix.Translation((a + b) / 2) @ Matrix((side, Vector((0, 1, 0)), way)).transposed().to_4x4()
        p.box((0.5, 0.34, (b - a).length), matrix=m, mat="Steel", bevel=0.08)
        p.box((0.2, 0.46, (b - a).length * 0.8), matrix=m, mat="Trim", bevel=0.05)
    f = -face
    ring([(reach - 0.02, f - 0.5), (reach + 0.62, f - 0.1), (reach + 0.62, f + 0.14), (reach + 0.42, f + 0.34), (reach + 0.16, f + 0.34), (reach - 0.02, f + 0.1)], "Steel", 0.03)  # the lip
    ring([(reach + 0.22, f + 0.33), (reach + 0.38, f + 0.33), (reach + 0.34, f + 0.40), (reach + 0.26, f + 0.40)], "Trim", 0.01)
    for i in range(8):
        a = TAU * i / 8
        for e in (-0.8, 0.8):
            p.bolts([tuple(out @ Vector(((reach + 0.5) * math.cos(a) - e * math.sin(a), (reach + 0.5) * math.sin(a) + e * math.cos(a), f + 0.24)))], 0.07, (0, -1, 0), "Trim")
    ring([(reach, f), (reach + 0.3, f), (2.75, -4.9), (2.45, -4.9)], "Plate2")  # the niche's walls, closing in
    for i in range(8):  # each wall a pressed plate with a louvred vent; a conduit down every corner
        a = TAU * i / 8
        for z0, z1, mat in ((0.75, -0.25, "Plate"), (-0.95, -1.65, "Plate"), (-2.35, -3.05, "Plate")):
            zm = (z0 + z1) / 2
            w = 2.45 + (reach - 2.45) * (zm + 4.9) / (f + 4.9)
            m = out @ Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((w - 0.02, 0, zm)) @ Matrix.Rotation(-math.atan2(reach - 2.45, f + 4.9), 4, "Y")
            p.box((0.10, 1.5 * w * math.tan(TAU / 16), z0 - z1), matrix=m, mat=mat, bevel=0.04)
            for k in range(4):
                p.box((0.05, 1.0 * w * math.tan(TAU / 16), 0.07), matrix=m @ Matrix.Translation((-0.06, 0, (k - 1.5) * 0.16)), mat="Dark", bevel=0.01)
        b = a + TAU / 16
        for e, r_ in ((-0.10, 0.06), (0.06, 0.045)):
            p.rod(tuple(out @ Vector(((reach * k - 0.16) * math.cos(b) - e * math.sin(b), (reach * k - 0.16) * math.sin(b) + e * math.cos(b), f + 0.1))),
                  tuple(out @ Vector(((2.45 * k - 0.16) * math.cos(b) - e * math.sin(b), (2.45 * k - 0.16) * math.sin(b) + e * math.cos(b), -4.8))), r_, "Rubber", 8)
    for z in (-0.6, -2.0, -3.4):
        w = 2.45 + (reach - 2.45) * (z + 4.9) / (f + 4.9)
        ring([(w + 0.1, z - 0.22), (w - 0.14, z - 0.14), (w - 0.14, z + 0.14), (w + 0.1, z + 0.22)], "Steel", 0.03)
    ring([(0.05, -4.9), (2.6, -4.9), (2.6, -4.6), (0.05, -4.6)], "Dark")
    for i in range(16):  # cooling vanes round a hub on the back wall
        m = out @ Matrix.Rotation(TAU * i / 16, 4, "Z")
        p.box((1.35, 0.09, 0.34), matrix=m @ Matrix.Translation((1.55, 0, -4.45)), mat="Trim" if i % 2 else "Plate", bevel=0.025)
    p.lathe([(0.05, -4.6), (0.8, -4.6), (0.8, -4.2), (0.6, -4.05), (0.05, -4.05)], "Steel", 24, bevel=0.03, matrix=out)
    for s in (-1, 1):  # what the reactor hangs from and stands on, and the conduits that feed it
        p.lathe([(0.02, s * 2.4), (0.78, s * 2.4), (0.78, s * 2.75), (1.05, s * 3.0), (1.05, s * 3.4), (0.02, s * 3.4)], "Steel", 24, bevel=0.03)
        for x in (-0.45, 0.45):
            p.path([(x, 4.5, s * 0.6), (x, 3.0, s * 0.9), (x, 2.0, s * 2.1), (x, 0.9, s * 2.2)], 0.14, "Rubber", 10)
            for y, z in ((3.0, 0.9), (2.0, 2.1)):
                p.sphere(0.17, (x, y, s * z), "Trim", sub=2)
    p.object("Alcove", scene, mats, crisp=30)


def supports(scene, mats):
    """What holds the arena up. Places come from Layout.cs."""
    portal(scene, mats)
    deck_pylon(scene, mats)
    command_deck(scene, mats)
    alcove(scene, mats)

    # Gantry: two beams run back from under the control deck into the reactor's lower manifold, so nothing stands in front of
    # it. Origin on the middle of the cross beam (Layout.Deck).
    p = Part()
    for s in (-1, 1):
        p.box((0.20, 4.1, 0.30), (s * 0.5, 2.0, -0.62), "Steel", bevel=0.045)
        p.box((0.10, 3.9, 0.06), (s * 0.5, 2.0, -0.45), "Trim", bevel=0.015)
        p.prism([(-0.14, -0.77), (-0.14, 0.02), (0.20, 0.02), (1.0, -0.47), (1.0, -0.77)], 0.14, "Slate", x=s * 0.5, bevel=0.025)
        p.cyl(0.03, 4.0, (s * 0.5 + 0.06, 2.0, -0.80), "Rubber", (0, 1, 0), seg=8, bevel=0)
        p.box((0.24, 2.7, 0.1), (s * 1.55, 0.5, 0.02), "Steel", bevel=0.025)
        p.box((0.4, 0.34, 0.16), (s * 1.55, 0, 0.0), "Plate", bevel=0.03)
    p.box((3.3, 0.26, 0.14), (0, 0, 0), "Steel", bevel=0.035)
    p.box((1.0, 0.16, 0.24), (0, 1.3, -0.62), "Steel", bevel=0.03)
    for s in (-1, 1):  # cradles for the four throwable cells, one behind the other on each beam (Layout.CellDock)
        for y in (1.65, 2.05):
            p.lathe([(0.092, -0.415), (0.118, -0.415), (0.118, -0.375), (0.108, -0.36), (0.092, -0.36)], "Steel", 32, matrix=Matrix.Translation((s * 0.5, y, 0)))
            p.lathe([(0.088, -0.372), (0.093, -0.372), (0.093, -0.366), (0.088, -0.366)], "Cyan", 32, matrix=Matrix.Translation((s * 0.5, y, 0)))
            p.box((0.27, 0.27, 0.05), (s * 0.5, y, -0.43), "Slate", bevel=0.02)
    p.object("GantryDeck", scene, mats)


def shield(scene, mats):
    """A nanoshield 4 x 4 m: a bowed, frameless field (Barrier.shader draws its soft edge) thrown by one armoured projector at its foot."""
    p = Part()
    p.hull([(-0.28, 0.20, 0.07), (-0.20, 0.30, 0.13), (0.20, 0.30, 0.13), (0.28, 0.20, 0.07)], "Slate", 0.35, 0.02)
    p.box((0.40, 0.30, 0.05), (0, 0, 0.13), "Steel", bevel=0.015)
    p.box((0.30, 0.05, 0.012), (0, 0.0, 0.16), "Cyan", bevel=0)
    for s in (-1, 1):  # two horns aim the field
        p.prism([(-0.10, 0.02), (0.10, 0.02), (0.05, 0.26), (-0.03, 0.26)], 0.07, "Trim", x=s * 0.27, bevel=0.012)
        p.sphere(0.022, (s * 0.27, 0.01, 0.27), "Cyan", sub=2)
    p.bm.verts.ensure_lookup_table()
    bmesh.ops.translate(p.bm, verts=p.bm.verts, vec=(0, 0, -2.0))
    root = p.object("Shield", scene, mats, crisp=35)
    n = 28
    grid = bmesh.new()
    rows = [[grid.verts.new((-2.05 + 4.1 * i / n, -0.27 + 0.5 * ((-2.05 + 4.1 * i / n) ** 2 + (-2.05 + 4.1 * j / n) ** 2) / 8.4, -2.05 + 4.1 * j / n)) for i in range(n + 1)] for j in range(n + 1)]
    for a, b in zip(rows, rows[1:]):
        for i in range(n):
            grid.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    f = Part()
    f._add(grid, Matrix.Identity(4), "Cyan")
    f.object("Field", scene, mats, parent=root, recalc=False)


def control_deck(scene, mats):
    """One waist-high tray between the benches, after the command consoles in REFERENCES.md: thin, on two slim legs, so the reactor shows under it, with
    two deep wells for the keys. Origin on Layout.Deck."""
    top = Matrix.Translation((0, 0, 0.5)) @ Matrix.Rotation(math.radians(-24), 4, "X")  # the plane of the keys
    p = Part()
    p.prism([(0.165, 0.395), (0.165, 0.425), (-0.155, 0.565), (-0.175, 0.545), (-0.165, 0.515)], 1.86, "Plate2", bevel=0.01)  # a thin tilted tray, open beneath
    for s in (-1, 1):  # cheeks, and two slim legs down to the beam
        p.prism([(0.185, 0.385), (0.185, 0.435), (-0.165, 0.59), (-0.20, 0.565), (-0.185, 0.505)], 0.05, "Trim", x=s * 0.945, bevel=0.01)
        p.prism([(0.05, 0.455), (-0.03, 0.49), (0.01, 0.02), (0.07, 0.02)], 0.07, "Steel", x=s * 0.5, bevel=0.014)
        p.rod((s * 0.5, 0.03, 0.10), (s * 0.84, 0.02, 0.45), 0.014, "Trim", 10)
    p.box((1.5, 0.012, 0.006), (0, -0.172, 0.53), "Cyan", bevel=0)
    for x, w in ((-0.70, 0.36), (0.70, 0.36)):  # instrument plates either side of the keys
        p.box((w, 0.27, 0.008), matrix=top @ Matrix.Translation((x, 0, 0.006)), mat="Dark", bevel=0.003)
        for k in range(7):
            p.box((0.030, 0.012, 0.006), matrix=top @ Matrix.Translation((x - 0.126 + k * 0.042, -0.085, 0.013)), mat="Trim", bevel=0.002)
        p.bolts([tuple(top @ Vector((x + dx, dy, 0.012))) for dx in (-w / 2 + 0.025, w / 2 - 0.025) for dy in (-0.115, 0.115)], 0.007, (0, 0.4, 0.9))
    for s in (-1.5, -0.5, 0.5, 1.5):  # wells
        for x, y, w, d in ((0, 0.083, 0.226, 0.018), (0, -0.083, 0.226, 0.018), (0.104, 0, 0.018, 0.15), (-0.104, 0, 0.018, 0.15)):
            p.box((w, d, 0.020), matrix=top @ Matrix.Translation((s * 0.26 + x * 0.96, y, 0.010)), mat="Steel", bevel=0.005)
        p.box((0.19, 0.15, 0.006), matrix=top @ Matrix.Translation((s * 0.26, 0, 0.003)), mat="Dark", bevel=0)
    p.object("ControlDeck", scene, mats)


def key(scene, mats, name, light):
    """A key that sits in a well of the deck: dark cap over a lit skirt. The icon is laid on by ArenaBuilder."""
    tip = Matrix.Rotation(math.radians(-24), 4, "X")
    p = Part()
    p.box((0.178, 0.136, 0.006), matrix=tip @ Matrix.Translation((0, 0, 0.008)), mat=light, bevel=0)
    root = p.object(name, scene, mats)
    c = Part()
    c.box((0.168, 0.126, 0.018), matrix=tip @ Matrix.Translation((0, 0, 0.017)), mat="Dark", bevel=0.005)
    c.object("Pad", scene, mats, parent=root)


def start_button(scene, mats):
    key(scene, mats, "StartButton", "Cyan")


def overclock_button(scene, mats):
    """Runs every weapon in the bay hot for a few seconds."""
    key(scene, mats, "OverclockButton", "Warm")


def detonator(scene, mats):
    """Fires every charge stuck to a weapon."""
    key(scene, mats, "Detonator", "Red")


def purge_button(scene, mats):
    """Vents coolant down the lower bay."""
    key(scene, mats, "PurgeButton", "Cool")


def boss_display(scene, mats):
    """The long board hung from the first truss, after the departure boards and hangar displays in REFERENCES.md. Read from +Y here (the reactor)."""
    p = Part()
    p.box((6.0, 0.22, 1.05), (0, -0.02, 0), "Plate2", bevel=0.04)
    for z in (-0.5, 0.5):
        p.box((6.12, 0.34, 0.09), (0, 0, z), "Trim", bevel=0.02)
    for s in (-1, 1):
        p.prism([(-0.17, -0.55), (0.17, -0.55), (0.17, 0.55), (-0.17, 0.55)], 0.26, "Steel", x=s * 3.02, bevel=0.03)
        p.box((0.05, 0.02, 0.7), (s * 3.02, 0.18, 0), "Red", bevel=0)
        p.box((0.16, 0.16, 2.5), (s * 2.3, -0.02, 1.7), "Steel", bevel=0.02)  # hangers, up into the truss
        p.box((0.42, 0.34, 0.14), (s * 2.3, -0.02, 0.58), "Trim", bevel=0.03)
        p.bolts([(s * 2.3 + x, 0.16, 0.58) for x in (-0.15, 0.15)], 0.022, (0, 1, 0))
    p.box((5.7, 0.02, 0.88), (0, 0.10, 0), "Dark", bevel=0)
    p.object("BossDisplay", scene, mats)


def bruiser_core(scene, mats):
    """What the walking bomb carries between its plates: the reactor's own plasma (Plasma.shader wants a radius near 1) in a ball of glass."""
    p = Part()
    p.sphere(0.12, (0, 0, 0), "Red", sub=2)
    root = p.object("BruiserCore", scene, mats)
    for name, radius in (("Plasma", 0.97), ("Glass", 1.02)):
        c = Part()
        c.sphere(radius, (0, 0, 0), "Cyan", sub=4)
        c.object(name, scene, mats, parent=root)


def charge(scene, mats):
    """Taped explosive block with a keypad, wires and a lamp."""
    p = Part()
    p.box((0.26, 0.16, 0.08), mat="Plate", bevel=0.02)
    for x in (-0.085, 0.085):
        p.box((0.04, 0.168, 0.088), (x, 0, 0), "Trim", bevel=0.006)
    p.box((0.11, 0.095, 0.025), (0, -0.01, 0.05), "Dark", bevel=0.006)
    for i in range(3):
        for j in range(3):
            p.box((0.02, 0.018, 0.01), (-0.028 + i * 0.028, -0.035 + j * 0.026, 0.066), "Alloy", bevel=0.003)
    p.box((0.08, 0.024, 0.012), (0, 0.052, 0.048), "Orange", bevel=0.002)
    p.sphere(0.012, (0.095, 0.05, 0.05), "Red", sub=1)
    p.path([(-0.05, 0.03, 0.05), (-0.09, 0.07, 0.09), (-0.12, 0.02, 0.06), (-0.12, -0.05, 0.03)], 0.006, "Red", seg=6)
    p.path([(0.05, 0.03, 0.05), (0.1, 0.0, 0.085), (0.12, -0.04, 0.05), (0.11, -0.075, 0.02)], 0.006, "Gold", seg=6)
    p.object("Charge", scene, mats)


def weapon_parts(scene, mats):
    """The six slots' parts: about a fist each, told apart by shape."""
    p = Part()  # chamber: a fat canister
    p.cyl(0.055, 0.12, mat="Alloy", axis=(0, 1, 0), seg=16, bevel=0.008)
    for y in (-0.04, 0.0, 0.04):
        p.torus(0.058, 0.007, (0, y, 0), "Cyan", (0, 1, 0), seg=24, sides=4)
    p.object("PartChamber", scene, mats)
    p = Part()  # barrel: a long tube
    p.cyl(0.028, 0.24, mat="Slate", axis=(0, 1, 0), seg=12)
    p.cyl(0.042, 0.05, (0, -0.105, 0), "Alloy", (0, 1, 0), seg=12, bevel=0.006)
    p.cyl(0.042, 0.04, (0, 0.1, 0), "Dark", (0, 1, 0), seg=12, bevel=0.006)
    p.torus(0.031, 0.006, (0, -0.045, 0), "Cyan", (0, 1, 0), seg=20, sides=4)
    p.object("PartBarrel", scene, mats)
    p = Part()  # feed: a drum on its side
    p.cyl(0.07, 0.06, mat="Slate", axis=(1, 0, 0), seg=20, bevel=0.008)
    for k in range(6):
        a = TAU * k / 6
        p.cyl(0.014, 0.07, (0, 0.042 * math.cos(a), 0.042 * math.sin(a)), "Gold", (1, 0, 0), seg=8)
    p.object("PartFeed", scene, mats)
    p = Part()  # plating: a bolted slab
    p.box((0.16, 0.13, 0.03), mat="Plate", bevel=0.01)
    p.box((0.10, 0.08, 0.012), (0, 0, 0.019), "White", bevel=0.004)
    for x in (-0.062, 0.062):
        for y in (-0.048, 0.048):
            p.cyl(0.011, 0.04, (x, y, 0.004), "Alloy", seg=8)
    p.object("PartPlating", scene, mats)
    p = Part()  # module: a finned box with a lens
    p.box((0.10, 0.12, 0.07), mat="Dark", bevel=0.014)
    for k in range(5):
        p.box((0.11, 0.009, 0.05), (0, -0.044 + k * 0.022, 0.05), "Alloy", bevel=0.002)
    p.sphere(0.026, (0, -0.062, 0), "Cyan", sub=3)
    p.object("PartModule", scene, mats)
    p = Part()  # core mod: a gem held in a claw, tinted with its core
    p.sphere(0.045, (0, 0, 0.02), "Cyan", sub=1, scale=(0.8, 0.8, 1.3))
    p.torus(0.05, 0.011, (0, 0, -0.035), "Alloy", seg=24)
    for k in range(3):
        a = TAU * k / 3
        p.path([(0.05 * math.cos(a), 0.05 * math.sin(a), -0.035), (0.058 * math.cos(a), 0.058 * math.sin(a), 0.02), (0.025 * math.cos(a), 0.025 * math.sin(a), 0.07)], 0.007, "Alloy", seg=6)
    p.object("PartCoreMod", scene, mats)
    p = Part()  # the plug on the end of a wire, tinted with its slot's colour
    p.cyl(0.024, 0.05, mat="Cyan", axis=(0, 1, 0), seg=12, bevel=0.005)
    p.cyl(0.017, 0.035, (0, -0.038, 0), "Alloy", (0, 1, 0), seg=10)
    p.torus(0.025, 0.005, (0, 0.014, 0), "Dark", (0, 1, 0), seg=16, sides=4)
    p.object("Plug", scene, mats)
    p = Part()  # selector: a knob with a pointer
    p.cyl(0.05, 0.015, (0, 0, -0.016), "Dark", seg=24)
    p.cyl(0.036, 0.035, (0, 0, 0.008), "Alloy", seg=12, bevel=0.006)
    p.box((0.010, 0.050, 0.008), (0, -0.010, 0.0255), "Dark", bevel=0.002)
    p.object("Knob", scene, mats)


def blade(scene, mats):
    """The energy blade: a white-hot rod inside a wider shell of light, along the hilt's axis."""
    def capsule(r, start, end):
        p = Part()
        p.cyl(r, end - start, (0, -(start + end) / 2, 0), "Cyan", (0, 1, 0), seg=20, caps=False)
        for y, scale in ((start, 0.6), (end, 1.6)):
            p.sphere(r, (0, -y, 0), "Cyan", sub=3, scale=(1, scale, 1))
        return p
    root = capsule(0.0085, 0.135, 1.09).object("Blade", scene, mats)
    capsule(0.03, 0.13, 1.1).object("Shell", scene, mats, root)


def core_items(scene, mats):
    """The nine cores on the shelf, in Shop.CoreShelves order. Each is its own object; a shelf shares only the kind of foot."""
    def foot(p, seg):
        p.lathe([(0.01, 0.0), (0.050, 0.0), (0.054, 0.006), (0.054, 0.012), (0.044, 0.020), (0.01, 0.020)], "Slate", seg, TAU / seg / 2, bevel=0.002)
    def gem(p, at, r, h, lean=(0, 0, 0)):
        m = Matrix.Translation(at) @ Matrix.Rotation(lean[1], 4, "Y") @ Matrix.Rotation(lean[0], 4, "X")
        t = bmesh.new()
        for z0, r0, z1, r1 in ((0.0, r * 0.7, h * 0.62, r), (h * 0.62, r, h, 0.001)):
            bmesh.ops.create_cone(t, cap_ends=True, segments=6, radius1=r0, radius2=r1, depth=z1 - z0, matrix=Matrix.Translation((0, 0, (z0 + z1) / 2)))
        p._add(t, m, "Cyan")

    def power(p):  # a shell: lit body, steel nose and base
        p.cyl(0.024, 0.050, (0, 0, 0.055), "Cyan", seg=24, bevel=0)
        p.lathe([(0.001, 0.080), (0.030, 0.080), (0.030, 0.094), (0.022, 0.118), (0.010, 0.132), (0.001, 0.134)], "Steel", 24)
        p.lathe([(0.001, 0.020), (0.031, 0.020), (0.031, 0.032), (0.001, 0.032)], "Steel", 24, bevel=0.002)
    def photon(p):  # a lens on a stand, seen face on
        up = Matrix.Translation((0, 0, 0.082)) @ Matrix.Rotation(math.pi / 2, 4, "X")
        p.lathe([(0.038, -0.010), (0.050, -0.010), (0.053, 0.0), (0.050, 0.010), (0.038, 0.010)], "Steel", 36, matrix=up)
        p.sphere(0.039, (0, 0, 0.082), "Cyan", sub=3, scale=(1, 0.28, 1))
        p.box((0.016, 0.014, 0.02), (0, 0, 0.026), "Trim", bevel=0.002)
    def salvage(p):  # a horseshoe magnet with a lit gap
        up = Matrix.Translation((0, 0, 0.060)) @ Matrix.Rotation(math.pi / 2, 4, "X")
        p.lathe([(0.024, -0.013), (0.044, -0.013), (0.044, 0.013), (0.024, 0.013)], "Steel", 20, math.pi, math.pi, 0.003, up)
        for s in (-1, 1):
            p.box((0.020, 0.026, 0.030), (s * 0.034, 0, 0.075), "Steel", bevel=0.003)
            p.box((0.020, 0.026, 0.020), (s * 0.034, 0, 0.101), "Cyan", bevel=0.002)
        p.sphere(0.012, (0, 0, 0.094), "Cyan", sub=2)
    def cryo(p):  # a cluster of ice
        gem(p, (0, 0, 0.018), 0.018, 0.115)
        for a, h, tilt in ((0.5, 0.075, 0.36), (2.5, 0.088, 0.30), (4.4, 0.062, 0.46)):
            gem(p, (0.016 * math.cos(a), 0.016 * math.sin(a), 0.018), 0.012, h, (-tilt * math.sin(a), tilt * math.cos(a), 0))
    def flame(p):  # a burner with a tongue of fire
        p.lathe([(0.012, 0.020), (0.030, 0.020), (0.036, 0.044), (0.030, 0.050), (0.012, 0.040)], "Steel", 10, bevel=0.002)
        p.lathe([(0.001, 0.040), (0.021, 0.048), (0.026, 0.062), (0.020, 0.082), (0.009, 0.106), (0.001, 0.134)], "Cyan", 20)
    def acid(p):  # a round flask
        p.sphere(0.034, (0, 0, 0.054), "Cyan", sub=3)
        p.cyl(0.011, 0.034, (0, 0, 0.098), "Cyan", seg=20, bevel=0)
        p.lathe([(0.001, 0.112), (0.016, 0.112), (0.016, 0.126), (0.001, 0.126)], "Steel", 20, bevel=0.002)
        p.lathe([(0.033, 0.050), (0.037, 0.050), (0.037, 0.058), (0.033, 0.058)], "Steel", 36)
    def shock(p):  # a coil that narrows to a ball
        for k in range(5):
            p.torus(0.030 - 0.0035 * k, 0.0048, (0, 0, 0.030 + 0.0135 * k), "Steel" if k % 2 else "Trim", seg=32, sides=8)
        p.cyl(0.010, 0.070, (0, 0, 0.055), "Dark", seg=12, bevel=0)
        p.sphere(0.021, (0, 0, 0.111), "Cyan", sub=3)
    def plasma(p):  # a ringed planet
        p.sphere(0.030, (0, 0, 0.070), "Cyan", sub=3)
        p.lathe([(0.038, -0.002), (0.056, -0.0015), (0.056, 0.0015), (0.038, 0.002)], "Steel", 48, matrix=Matrix.Translation((0, 0, 0.070)) @ Matrix.Rotation(0.42, 4, "Y"))
        p.cyl(0.010, 0.022, (0, 0, 0.030), "Trim", seg=12, bevel=0.002)
    def void(p):  # a black ball in a burning ring
        p.sphere(0.029, (0, 0, 0.074), "Dark", sub=3)
        p.torus(0.041, 0.0038, (0, 0, 0.074), "Cyan", (0.15, 1, 0.3), seg=48, sides=8)
        for s in (-1, 1):
            p.path([(s * 0.034, 0, 0.018), (s * 0.052, 0, 0.045), (s * 0.050, 0, 0.074)], 0.004, "Steel", 8)
    for i, (shape, seg) in enumerate(((power, 24), (photon, 24), (salvage, 24), (cryo, 6), (flame, 6), (acid, 6), (shock, 8), (plasma, 8), (void, 8))):
        p = Part()
        foot(p, seg)
        shape(p)
        p.object(f"Core{i}", scene, mats)
    p = Part()  # core mod for duration: a gem caged in two hoops
    p.sphere(0.034, (0, 0, 0.015), "Cyan", sub=1)
    p.torus(0.052, 0.005, (0, 0, 0.015), "Alloy", (1, 0, 0), seg=24, sides=6)
    p.torus(0.052, 0.005, (0, 0, 0.015), "Alloy", (0, 1, 0), seg=24, sides=6)
    p.cyl(0.036, 0.014, (0, 0, -0.040), "Slate", seg=6, bevel=0.003)
    p.object("PartCoreModB", scene, mats)
    p = Part()  # core mod for damage: a split block with the gem showing through
    for s in (-1, 1):
        p.prism([(-0.040, -0.045), (0.040, -0.045), (0.046, 0.010), (0.018, 0.055), (-0.018, 0.055), (-0.046, 0.010)], 0.022, "Slate", x=s * 0.024, bevel=0.003)
    p.box((0.024, 0.060, 0.074), (0, 0, 0.0), "Cyan", bevel=0.004)
    p.object("PartCoreModC", scene, mats)


def shop_bench(scene, mats):
    """Armoury bench, after the framed racks in REFERENCES.md: bevelled steel posts, thick shelves with a light strip under
    each lip, sunk pads for what stands on them. Origin at the middle of the bench top."""
    p = Part()
    p.box((2.9, 0.55, 0.05), (0, 0, -0.025), "Slate", bevel=0.012)
    p.box((2.7, 0.50, 0.07), (0, 0.01, -0.085), "Dark", bevel=0.012)
    p.box((2.94, 0.035, 0.07), (0, -0.272, -0.03), "Steel", bevel=0.012)
    p.box((2.5, 0.004, 0.006), (0, -0.290, -0.03), "Cyan", bevel=0)
    for x in (-1.42, 1.42):
        p.prism([(-0.20, -0.05), (0.26, -0.05), (0.20, -0.62), (-0.02, -0.62)], 0.06, "Slate", x=x * 0.985, bevel=0.010)
    for s in (-1, 1):  # two wings of three shelves (heights as in Shop.Wing), the screen between them
        for x in (0.50, 1.425):
            for y in (0.085, 0.315):
                p.box((0.055, 0.055, 0.98), (s * x, y, 0.47), "Steel", bevel=0.012)
            p.box((0.040, 0.20, 0.05), (s * x, 0.20, 0.93), "Steel", bevel=0.010)
            p.box((0.016, 0.24, 0.92), (s * x, 0.205, 0.47), "Slate", bevel=0.004)  # closed ends
            p.box((0.030, 0.19, 0.03), (s * x, 0.20, 0.07), "Trim", bevel=0.008)
        p.box((0.98, 0.30, 0.035), (s * 0.9625, 0.19, 0.965), "Steel", bevel=0.010)
        p.box((0.84, 0.022, 0.008), (s * 0.9625, 0.10, 0.944), "Warm", bevel=0)
        for k, z in enumerate((0.22, 0.46, 0.70)):
            p.box((0.90, 0.26, 0.020), (s * 0.9625, 0.19, z - 0.001), "Polymer", bevel=0.005)
            p.box((0.93, 0.022, 0.042), (s * 0.9625, 0.062, z - 0.006), "Steel", bevel=0.007)
            p.box((0.84, 0.022, 0.006), (s * 0.9625, 0.088, z - 0.014), "Warm" if k % 2 else "Cool", bevel=0)
    lean = Matrix.Translation((0, 0.105, 0.47)) @ Matrix.Rotation(math.radians(-8), 4, "X")  # as HoloScreen
    p.box((0.90, 0.025, 0.60), matrix=lean, mat="Dark", bevel=0.01)
    for s in (-1, 1):
        p.box((0.04, 0.20, 0.05), (s * 0.3, 0.21, 0.47), "Trim", bevel=0.01)
    # Open at the back: a light frame and a wire for each shelf, so nothing stands like a wall before the reactor.
    for s in (-1, 1):
        for z in (0.30, 0.54, 0.78):
            p.rod((s * 0.50, 0.325, z), (s * 1.425, 0.325, z), 0.007, "Trim", 8)
        p.rod((s * 0.52, 0.335, 0.05), (s * 1.40, 0.335, 0.92), 0.010, "Steel", 8)
        p.rod((s * 1.40, 0.335, 0.05), (s * 0.52, 0.335, 0.92), 0.010, "Steel", 8)
        p.vents((s * 0.9625, 0.19, 0.984), (0.62, 0.02, 0.006), 7, 0.034, (0, 1, 0), "Dark")  # the lid is a cooling grille
        p.bolts([(s * 0.9625 + e, 0.19 + d, 0.984) for e in (-0.42, 0.42) for d in (-0.11, 0.11)], 0.012, (0, 0, 1), "Trim")
    p.box((0.80, 0.03, 0.46), matrix=lean @ Matrix.Translation((0, 0.03, 0)), mat="Plate", bevel=0.012)  # the back of the screen
    p.vents(tuple(lean @ Vector((0, 0.047, 0.08))), (0.5, 0.006, 0.014), 7, 0.032, (0, 0, 1), "Dark")
    for x in (-0.2, 0.2):
        p.path([(x, 0.15, 0.24), (x * 1.3, 0.27, 0.16), (x * 1.3, 0.27, -0.02)], 0.011, "Rubber", 8)
    p.object("ShopBench", scene, mats)


def opening(scene, mats):
    """Where enemies come in: a heavy octagonal frame with a red lamp ring."""
    p = Part()
    p.tube(2.6, 2.0, 0.7, mat="Plate", seg=8)
    p.tube(2.05, 1.9, 0.75, mat="Dark", seg=8)
    p.cyl(2.0, 0.05, (0, 0, -0.33), "Dark", seg=8, bevel=0)
    p.torus(2.3, 0.05, (0, 0, 0.38), "Red", seg=48, sides=6)
    p.torus(1.86, 0.03, (0, 0, -0.1), "Red", seg=48, sides=6)
    for i in range(8):
        a = TAU * i / 8 + TAU / 16
        p.box((0.5, 0.5, 0.9), matrix=Matrix.Translation((2.5 * math.cos(a), 2.5 * math.sin(a), 0)) @ Matrix.Rotation(a, 4, "Z"), mat="Slate", bevel=0.1)
    bmesh.ops.rotate(p.bm, verts=p.bm.verts, matrix=Matrix.Rotation(math.pi / 2, 3, "X"))  # stand it facing along Unity z
    bmesh.ops.scale(p.bm, vec=(3.0, 3.0, 3.0), verts=p.bm.verts)
    p.object("Opening", scene, mats)


def relay(scene, mats):
    """Hangs at every bend of a route: a cut prism floating inside three curved armour shells, where the light is turned."""
    p = Part()
    for s in (-1, 1):
        p.cyl(0.085 if s > 0 else 0.002, 0.16, (0, 0, s * 0.08), "Red", r2=0.002 if s > 0 else 0.085, seg=6, bevel=0)
        p.lathe([(0.01, s * 0.20), (0.05, s * 0.20), (0.085, s * 0.235), (0.07, s * 0.28), (0.01, s * 0.295)], "Steel", 12, bevel=0.004)
        p.cyl(0.018, 0.04, (0, 0, s * 0.185), "Red", seg=12, bevel=0)
    for k in range(3):
        a = TAU * k / 3
        p.lathe([(0.165, -0.16), (0.195, -0.13), (0.215, 0.0), (0.195, 0.13), (0.165, 0.16), (0.150, 0.13), (0.172, 0.0), (0.150, -0.13)], "Slate", 8, a, TAU * 0.2, 0.006)
        p.lathe([(0.205, -0.045), (0.225, -0.035), (0.225, 0.035), (0.205, 0.045)], "Trim", 6, a + TAU * 0.05, TAU * 0.1, 0.004)
        p.lathe([(0.147, -0.09), (0.153, -0.09), (0.170, 0.0), (0.153, 0.09), (0.147, 0.09), (0.164, 0.0)], "Red", 6, a + TAU * 0.06, TAU * 0.08)
    p.object("Relay", scene, mats, crisp=35)


def charge_pad(scene, mats):
    """What goods stand in on the bench top: a dished socket with a thin charging ring. 14 cm across."""
    p = Part()
    p.tube(0.070, 0.056, 0.012, (0, 0, 0.006), "Alloy", seg=40)
    p.cyl(0.057, 0.004, (0, 0, 0.002), "Rubber", seg=40, bevel=0)
    p.torus(0.050, 0.0013, (0, 0, 0.0045), "Cool", seg=48, sides=6)
    for k in range(3):
        a = TAU * k / 3
        p.box((0.020, 0.012, 0.014), matrix=Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0.064, 0, 0.008)), mat="Slate", bevel=0.003)
    p.object("ChargePad", scene, mats)


BUILDERS = (arena_box, supports, hardpoints, ice_shards, shield, control_deck, start_button, overclock_button, purge_button, boss_display, bruiser_core, detonator, charge, weapon_parts, blade, core_items, shop_bench, opening,
            reactor, energy_cell, flux, handrail, turret_mount, relay, charge_pad)


def build():
    scene = clean()
    mats = make_materials()
    for fn in BUILDERS:
        if not ONLY or fn.__name__ in ONLY.split(","):
            fn(scene, mats)
    if not os.environ.get("CZ_DRAFT"):  # the occlusion bake is most of the time
        bake_ao(scene)
    bpy.data.libraries.write(OUT, {scene}, fake_user=True)
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.collection.objects}


result = build()
print(len(result), "objects;", sum(result.values()), "tris")
print({k: v for k, v in result.items() if v > 3000})
