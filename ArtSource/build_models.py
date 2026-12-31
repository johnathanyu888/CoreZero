"""Generates every CoreZero model from the traits in REFERENCES.md.
Runs inside Blender (MCP or -b -P). Only touches datablocks prefixed CZ_ and the CoreZero scene."""
import bpy, bmesh, math, random, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

OUT = "C:/Users/Khali/CoreZero/ArtSource/corezero_models.blend"
TAU = math.tau

# colour, metallic, roughness, emission strength
PALETTE = {
    "Dark": ((0.008, 0.010, 0.016), 0.2, 0.7, 0), "Slate": ((0.022, 0.032, 0.050), 0.5, 0.5, 0),
    "Alloy": ((0.30, 0.33, 0.37), 0.9, 0.32, 0), "White": ((0.62, 0.64, 0.66), 0.1, 0.45, 0),
    "Rubber": ((0.035, 0.038, 0.042), 0.0, 0.85, 0), "Copper": ((0.55, 0.18, 0.05), 0.9, 0.35, 0),
    "Gold": ((0.70, 0.42, 0.06), 1.0, 0.3, 0), "Hazard": ((0.75, 0.22, 0.0), 0.2, 0.5, 0),
    "Cyan": ((0.16, 0.72, 0.79), 0, 0.4, 3), "Orange": ((1.0, 0.20, 0.0), 0, 0.4, 3),
    "Red": ((1.0, 0.02, 0.07), 0, 0.4, 3), "Violet": ((0.25, 0.08, 1.0), 0, 0.4, 3),
    "Plate": ((0.10, 0.115, 0.12), 0.3, 0.55, 0), "Plate2": ((0.045, 0.052, 0.057), 0.3, 0.6, 0), "Trim": ((0.26, 0.28, 0.29), 0.6, 0.4, 0),
    "Steel": ((0.020, 0.060, 0.105), 0.4, 0.45, 0), "Lamp": ((0.82, 0.91, 0.92), 0, 0.4, 3),
}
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
        if bevel > 0:
            bmesh.ops.bevel(tmp, geom=tmp.edges[:], offset=bevel, segments=1, affect="EDGES", profile=0.5)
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

    def cyl(self, r, depth, at=(0, 0, 0), mat="Slate", axis=(0, 0, 1), r2=None, seg=24, caps=True, bevel=0.0):
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=caps, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
        q = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
        self._add(t, Matrix.Translation(at) @ q.to_matrix().to_4x4(), mat, bevel)

    def rod(self, a, b, r, mat="Alloy", seg=8, r2=None):
        a, b = Vector(a), Vector(b)
        self.cyl(r, (b - a).length, (a + b) / 2, mat, b - a, r2, seg)

    def sphere(self, r, at=(0, 0, 0), mat="Slate", sub=3, scale=(1, 1, 1)):
        t = bmesh.new()
        bmesh.ops.create_icosphere(t, subdivisions=sub, radius=r)
        self._add(t, Matrix.Translation(at) @ Matrix.Diagonal((*scale, 1)), mat)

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

    def path(self, points, r, mat="Alloy", seg=8):
        for a, b in zip(points, points[1:]):
            self.rod(a, b, r, mat, seg)

    def object(self, name, scene, mats, parent=None, at=(0, 0, 0), recalc=True):
        """Geometry was authored in model space; `at` becomes the pivot."""
        bmesh.ops.translate(self.bm, vec=-Vector(at), verts=self.bm.verts)
        if recalc:
            bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new("CZ_" + name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in mats:
            me.materials.append(m)
        ob = bpy.data.objects.new("CZ_" + name, me)
        scene.collection.objects.link(ob)
        ob.location = at
        if parent:
            ob.parent = parent
            ob.location = Vector(at) - Vector(parent.get("pivot", (0, 0, 0)))
        ob["pivot"] = tuple(at)
        return ob


# Blender convention here: +Z is up, -Y is forward (becomes Unity +Z).

def basis(at, up):
    """Frame lying on the shell at `at`: X right, Y up (towards `up`), Z into the arena."""
    n = -at.normalized()
    y = (up - n * up.dot(n)).normalized()
    x = y.cross(n)
    return Matrix((x, y, n)).transposed().to_4x4(), x, y, n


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
        self.part.box((w, h, d), matrix=m, mat=mat, bevel=0)

    def rod(self, a, b, r, mat, seg=6):
        self.part.rod(self.point(*a), self.point(*b), r, mat, seg)

    def ring(self, r, thick, z, mat, x=0.0, y=0.0, seg=24):
        pts = [(x + r * math.cos(TAU * i / seg), y + r * math.sin(TAU * i / seg), z) for i in range(seg + 1)]
        for a, b in zip(pts, pts[1:]):
            self.rod(a, b, thick, mat, 6)


def m_panel(t):  # layered access panel with vent slats
    t.box(0, 0, 0.08, 4.6, 4.6, 0.16, "Plate")
    t.box(0, 0.7, 0.2, 3.6, 2.2, 0.1, "Plate2")
    for k in range(6):
        t.box(0, -0.8 - k * 0.24, 0.18, 2.6, 0.09, 0.08, "Trim")
    for x in (-2.0, 2.0):
        for y in (-2.0, 2.0):
            t.box(x, y, 0.2, 0.22, 0.22, 0.1, "Trim")
    for k in range(9):  # hazard stripe along the foot
        t.box(-1.6 + k * 0.4, -2.55, 0.14, 0.2, 0.34, 0.08, "Hazard" if k % 2 == 0 else "Dark")
    for k in range(3):  # radiation-style triangle of marks
        a = TAU * k / 3 + math.pi / 2
        t.box(-0.9 + 0.3 * math.cos(a), 0.9 + 0.3 * math.sin(a), 0.27, 0.34, 0.14, 0.05, "Hazard", a + math.pi / 2)
    for k in range(3):  # label lines
        t.box(0.75, 1.3 - k * 0.3, 0.27, 1.3 - k * 0.3, 0.1, 0.05, "Trim")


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


def m_rack(t):  # storage shelving on steel uprights
    t.box(0, 0, 0.0, 4.8, 5.0, 0.08, "Plate2")
    for x in (-2.3, 2.3):
        t.box(x, 0, 0.42, 0.22, 5.4, 0.3, "Steel")
    for row, y in enumerate((-1.9, -0.3, 1.3)):
        t.box(0, y, 0.3, 4.6, 0.14, 0.55, "Trim")
        for k in range(4):
            x = -1.6 + k * 1.07
            if (row + k) % 3:
                t.box(x, y + 0.5, 0.28, 0.82, 0.8, 0.42, "Plate")
                t.box(x, y + 0.5, 0.51, 0.5, 0.14, 0.05, "Hazard" if k == 1 else "Trim")
            else:
                for dx in (-0.22, 0.22):
                    t.rod((x + dx, y + 0.1, 0.32), (x + dx, y + 1.0, 0.32), 0.19, "Trim", 8)


def m_strip(t):  # framed pair of tall light strips
    t.box(0, 0, 0.1, 3.4, 5.2, 0.2, "Plate")
    for x in (-0.75, 0.75):
        t.box(x, 0, 0.22, 0.62, 4.6, 0.08, "Dark")
        t.box(x, 0, 0.28, 0.24, 4.0, 0.06, "Lamp")
        for y in (-2.3, 2.3):
            t.box(x, y, 0.32, 0.8, 0.3, 0.22, "Trim")
    for k in range(7):
        t.box(0, -1.8 + k * 0.6, 0.23, 0.4, 0.16, 0.07, "Plate2")


def m_tall(t):  # teal status column behind bars, as beside the reactor there
    t.box(0, 0, 0.08, 2.4, 5.4, 0.16, "Plate2")
    t.box(0, 0, 0.19, 0.5, 4.4, 0.06, "Cyan")
    for k in range(12):
        t.box(0, -2.0 + k * 0.36, 0.24, 0.56, 0.05, 0.05, "Dark")
    for x in (-0.95, 0.95):
        t.rod((x, -2.8, 0.34), (x, 2.8, 0.34), 0.2, "Trim", 8)
        t.box(x * 2.1, 0, 0.1, 0.9, 4.2, 0.2, "Plate")


def m_hatch(t):  # round hatch ringed with light strips
    for r, thick, z, mat in ((2.75, 0.3, 0.2, "Plate"), (2.15, 0.16, 0.34, "Trim"), (1.35, 0.12, 0.2, "Plate2")):
        t.ring(r, thick, z, mat)
    t.box(0, 0, 0.0, 3.0, 3.0, 0.06, "Dark")
    t.box(0, 0, 0.04, 3.0, 3.0, 0.06, "Dark", math.pi / 4)
    for k in range(4):
        a = TAU * k / 4 + math.pi / 4
        arc = [(2.45 * math.cos(a + d), 2.45 * math.sin(a + d), 0.5) for d in (-0.3, -0.15, 0.0, 0.15, 0.3)]
        for p, q in zip(arc, arc[1:]):
            t.rod(p, q, 0.09, "Lamp")
        b = a + math.pi / 4
        t.box(2.7 * math.cos(b), 2.7 * math.sin(b), 0.45, 0.8, 0.55, 0.3, "Trim", b)
        t.box(1.5 * math.cos(b), 1.5 * math.sin(b), 0.3, 0.2, 0.2, 0.08, "Hazard", b)
    t.ring(0.5, 0.08, 0.2, "Trim", seg=16)
    for k in range(4):
        a = TAU * k / 4
        t.rod((0, 0, 0.2), (1.3 * math.cos(a), 1.3 * math.sin(a), 0.2), 0.08, "Plate")


# by distance from the face centre: LAYOUT[rows out][columns out]
LAYOUT = ((m_hatch, m_rack, m_tall, m_pipes), (m_panel, m_brace, m_rack, m_pipes),
          (m_strip, m_panel, m_brace, m_panel), (m_pipes, m_strip, m_pipes, m_brace))
CELLS, RADIUS = 7, 28.75


def reactor(scene, mats):
    """After the Lone Echo reactor room: a gridded teal column in dark slabs, flanking pylons, one thin ring,
    and a plinth with small amber lights (mirrored, since there is no floor in zero g)."""
    p = Part()
    p.cyl(1.0, 4.8, mat="Cyan", seg=32)
    for k in range(23):  # fine grid across the glow
        p.torus(1.02, 0.018, (0, 0, -2.2 + k * 0.2), "Dark", seg=32, sides=4)
    for i in range(24):
        a = TAU * i / 24
        p.rod((1.02 * math.cos(a), 1.02 * math.sin(a), -2.4), (1.02 * math.cos(a), 1.02 * math.sin(a), 2.4), 0.014, "Dark", 4)
    for i in range(4):  # slim dark slabs splitting the column, pylons standing off it
        a = TAU * i / 4
        m = Matrix.Rotation(a, 4, "Z")
        p.box((0.34, 0.2, 5.0), matrix=m @ Matrix.Translation((1.12, 0, 0)), mat="Dark", bevel=0.03)
        for z in (-1.9, 1.9):
            p.box((0.5, 0.62, 1.5), matrix=m @ Matrix.Translation((2.05, 0, z)), mat="Dark", bevel=0.06)
            p.box((0.04, 0.12, 1.2), matrix=m @ Matrix.Translation((1.78, 0, z)), mat="Cyan", bevel=0)
            p.box((0.3, 0.7, 0.2), matrix=m @ Matrix.Translation((2.05, 0, z * 0.52)), mat="Trim", bevel=0.03)
            p.box((0.1, 0.1, 0.08), matrix=m @ Matrix.Translation((2.32, 0.18, z * 0.62)), mat="Hazard", bevel=0)
    p.torus(3.15, 0.045, (0, 0, 0), "Cyan", seg=72, sides=6)
    for i in range(4):
        a = TAU * (i + 0.5) / 4
        p.rod((1.0 * math.cos(a), 1.0 * math.sin(a), 0), (3.15 * math.cos(a), 3.15 * math.sin(a), 0), 0.035, "Trim", 6)
    for sign in (-1, 1):  # plinths
        for r, z, h, mat in ((2.35, 2.55, 0.22, "Plate2"), (2.05, 2.77, 0.24, "Plate"), (1.35, 3.02, 0.3, "Trim"), (0.7, 3.3, 0.3, "Plate2")):
            p.cyl(r, h, (0, 0, sign * z), mat, seg=8, bevel=0.04)
        p.torus(1.7, 0.05, (0, 0, sign * 2.92), "Steel")
        p.rod((0, 0, sign * 3.4), (0, 0, sign * 3.95), 0.14, "Dark", 8)
        p.sphere(0.2, (0, 0, sign * 3.78), "Dark", sub=2)
        for i in range(16):
            a = TAU * (i + 0.5) / 16
            m = Matrix.Rotation(a, 4, "Z")
            p.box((0.12, 0.2, 0.06), matrix=m @ Matrix.Translation((2.26, 0, sign * 2.69)), mat="Hazard" if i % 4 == 0 else "Cyan", bevel=0)
            p.box((0.5, 0.14, 0.12), matrix=m @ Matrix.Translation((1.75, 0, sign * 2.93)), mat="Dark", bevel=0)
    coils = Part()
    for i in range(8):  # pipes bowing from plinth to plinth, clamped at the middle
        a = TAU * (i + 0.5) / 8
        out = Vector((math.cos(a), math.sin(a), 0))
        pts = [out * (2.1 + 1.3 * math.cos(th)) + Vector((0, 0, 2.6 * math.sin(th))) for th in (-math.pi / 2 + math.pi * k / 12 for k in range(13))]
        coils.path(pts, 0.09, "Steel" if i % 2 else "Trim", seg=8)
        coils.sphere(0.17, out * 3.4, "Dark", sub=1)
        coils.sphere(0.07, out * 3.58, "Cyan", sub=1)
    root = p.object("Reactor", scene, mats)
    coils.object("ReactorCoils", scene, mats, root)


def repeater(scene, mats):
    base = Part()
    base.cyl(0.46, 0.22, (0, 0, 0.11), "Slate", seg=28, bevel=0.02)
    base.cyl(0.36, 0.20, (0, 0, 0.32), "White", seg=28, bevel=0.02)
    for i in range(10):
        a = TAU * i / 10
        base.box((0.06, 0.06, 0.12), (0.47 * math.cos(a), 0.47 * math.sin(a), 0.11), "Alloy", (0, 0, a))
    broot = base.object("Repeater", scene, mats)

    yaw = Part()  # trunnion arms
    for x in (-0.30, 0.30):
        yaw.box((0.08, 0.34, 0.46), (x, 0.04, 0.62), "White", bevel=0.03)
        yaw.rod((x, -0.12, 0.42), (x, 0.20, 0.82), 0.025)
        yaw.rod((x, 0.20, 0.42), (x, -0.12, 0.82), 0.025)
    yaw.box((0.66, 0.36, 0.08), (0, 0.04, 0.42), "Slate")
    yroot = yaw.object("Yaw", scene, mats, broot, (0, 0, 0.42))

    g = Part()
    piv = 0.72
    # tall radome: cylinder taller than the gun, rounded cap, sitting behind and above the barrels
    g.cyl(0.24, 0.78, (0, 0.06, piv + 0.52), "White", seg=28, bevel=0.02)
    g.sphere(0.24, (0, 0.06, piv + 0.91), "White", sub=4, scale=(1, 1, 0.85))
    g.torus(0.245, 0.016, (0, 0.06, piv + 0.20), "Alloy")
    g.box((0.16, 0.14, 0.20), (0.31, -0.02, piv + 0.42), "White", bevel=0.03)
    g.cyl(0.06, 0.08, (0.31, -0.12, piv + 0.42), "Dark", (0, 1, 0))
    g.box((0.40, 0.46, 0.20), (0, 0.02, piv), "Slate", bevel=0.04)
    for k in range(6):  # rotary barrels
        a = TAU * k / 6
        x, z = 0.055 * math.cos(a), 0.055 * math.sin(a)
        g.cyl(0.018, 0.82, (x, -0.60, piv + z), "Dark", (0, 1, 0), seg=8)
    for y in (-0.62, -0.99):
        g.torus(0.062, 0.02, (0, y, piv), "Alloy", (0, 1, 0), seg=18)
    g.cyl(0.10, 0.20, (0, -0.26, piv), "Alloy", (0, 1, 0))
    for k in range(9):  # ammunition belt
        t = k / 8
        g.box((0.09, 0.05, 0.035), (-0.24 - 0.05 * math.sin(t * math.pi), 0.0, piv - 0.34 + t * 0.34), "Gold", (0, t * 0.9, 0), 0.008)
    g.box((0.10, 0.05, 0.015), (0.0, -0.23, piv + 0.11), "Cyan")
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def arc_pylon(scene, mats):
    p = Part()
    p.cyl(0.46, 0.16, (0, 0, 0.08), "Slate", seg=28, bevel=0.02)
    pts = []
    for i in range(121):  # flat spiral primary
        t = i / 120
        a = t * TAU * 4
        r = 0.16 + 0.26 * t
        pts.append((r * math.cos(a), r * math.sin(a), 0.20))
    p.path(pts, 0.016, "Copper", seg=6)
    p.cyl(0.11, 1.30, (0, 0, 0.85), "Copper", seg=20)  # column height ~6x diameter
    for i in range(24):
        p.torus(0.114, 0.008, (0, 0, 0.26 + i * 0.05), "Gold", seg=20, sides=4)
    p.torus(0.34, 0.11, (0, 0, 1.58), "Alloy", seg=36, sides=12)
    p.cyl(0.24, 0.05, (0, 0, 1.58), "Alloy", seg=28)
    p.sphere(0.07, (0, 0, 1.68), "Violet", sub=2)
    for i in range(3):
        a = TAU * i / 3
        p.rod((0.40 * math.cos(a), 0.40 * math.sin(a), 0.16), (0.13 * math.cos(a), 0.13 * math.sin(a), 0.55), 0.022, "White")
    p.object("ArcPylon", scene, mats)


def rail_lance(scene, mats):
    base = Part()
    base.cyl(0.44, 0.18, (0, 0, 0.09), "Slate", seg=24, bevel=0.02)
    base.cyl(0.16, 0.40, (0, 0, 0.38), "Alloy", r2=0.12)
    broot = base.object("RailLance", scene, mats)
    yaw = Part()
    for x in (-0.22, 0.22):
        yaw.box((0.07, 0.30, 0.34), (x, 0, 0.68), "White", bevel=0.03)
    yaw.box((0.50, 0.30, 0.08), (0, 0, 0.54), "Slate")
    yroot = yaw.object("Yaw", scene, mats, broot, (0, 0, 0.54))
    g = Part()
    z = 0.76
    for x in (-0.085, 0.085):
        g.box((0.09, 2.40, 0.24), (x, -0.65, z), "Alloy", bevel=0.01)
    g.box((0.08, 2.30, 0.04), (0, -0.65, z), "Cyan")
    for i in range(9):  # evenly spaced clamp frames
        y = 0.35 - i * 0.235
        g.box((0.31, 0.04, 0.31), (0, y - 0.1, z), "Slate" if i % 2 else "White", bevel=0.025)
    g.box((0.42, 0.55, 0.38), (0, 0.66, z), "Slate", bevel=0.06)  # breech block
    g.box((0.30, 0.12, 0.26), (0, 0.98, z), "Dark", bevel=0.03)
    for x in (-0.18, 0.18):
        g.rod((x, 0.9, z - 0.14), (x, 0.2, z - 0.17), 0.03, "Copper")
    g.object("Pitch", scene, mats, yroot, (0, 0, z))


def aegis(scene, mats):
    p = Part()
    p.cyl(0.55, 0.10, (0, 0, 0.05), "Slate", seg=32, bevel=0.015)
    p.torus(0.55, 0.03, (0, 0, 0.12), "Hazard")
    for i in range(8):
        a = TAU * i / 8
        p.rod((0.48 * math.cos(a), 0.48 * math.sin(a), 0.10), (0.30 * math.cos(a), 0.30 * math.sin(a), 0.46), 0.028, "White")
    p.cyl(0.36, 0.16, (0, 0, 0.50), "White", r2=0.46, seg=32)
    # shallow dome tiled with hexagons
    R, H = 0.46, 0.24
    hex_r = 0.072
    for q in range(-4, 5):
        for r in range(-4, 5):
            x, y = hex_r * 1.5 * q, hex_r * math.sqrt(3) * (r + q / 2)
            d = math.hypot(x, y)
            if d > R - hex_r * 0.7:
                continue
            h = 0.58 + H * (1 - (d / R) ** 2)
            normal = Vector((2 * H * x / R ** 2, 2 * H * y / R ** 2, 1)).normalized()
            p.cyl(hex_r * 0.93, 0.035, (x, y, h), "Cyan" if (q - r) % 5 == 0 else "Alloy", normal, seg=6)
    p.torus(0.47, 0.022, (0, 0, 0.59), "Cyan", sides=5)
    p.object("Aegis", scene, mats)


def siphon(scene, mats):
    p = Part()
    p.cyl(0.40, 0.14, (0, 0, 0.07), "Slate", seg=24, bevel=0.02)
    p.cyl(0.20, 0.22, (0, 0, 0.25), "Alloy")
    p.tube(0.38, 0.31, 0.48, (0, 0, 0.60), "White")
    p.cyl(0.34, 0.06, (0, 0, 0.38), "Dark", seg=32)
    p.tube(0.31, 0.29, 0.44, (0, 0, 0.61), "Dark")
    p.torus(0.35, 0.05, (0, 0, 0.85), "Alloy", sides=8)  # thick mouth rim
    for i in range(20):
        a = TAU * i / 20
        p.cyl(0.016, 0.016, (0.35 * math.cos(a), 0.35 * math.sin(a), 0.898), "Dark", seg=8)
    for i in range(3):  # three snare wires across the mouth
        a = TAU * i / 3
        b = a + TAU / 3
        p.rod((0.30 * math.cos(a), 0.30 * math.sin(a), 0.80 - i * 0.04), (0.30 * math.cos(b), 0.30 * math.sin(b), 0.80 - i * 0.04), 0.009, "Cyan", 6)
    for z in (0.46, 0.72):
        p.tube(0.392, 0.378, 0.07, (0, 0, z), "Gold")
    p.box((0.18, 0.16, 0.20), (0, -0.45, 0.62), "White", bevel=0.03)
    p.cyl(0.055, 0.06, (0, -0.54, 0.62), "Dark", (0, 1, 0))
    p.object("Siphon", scene, mats)


def seed_pod(scene, mats):
    p = Part()
    w, h = 0.11, 0.16
    p.box((w, w, h), mat="Slate", bevel=0.006)
    for x in (-w / 2, w / 2):
        for y in (-w / 2, w / 2):
            p.box((0.016, 0.016, h + 0.03), (x, y, 0), "Alloy", bevel=0.003)
    for side in range(4):
        m = Matrix.Rotation(side * math.pi / 2, 4, "Z")
        for cx in range(3):
            for cz in range(5):
                p.box((0.024, 0.004, 0.026), matrix=m @ Matrix.Translation(((cx - 1) * 0.027, w / 2 + 0.002, (cz - 2) * 0.029)), mat="Dark", bevel=0)
    p.box((0.05, 0.05, 0.006), (0, 0, h / 2 + 0.004), "Cyan")
    for x in (-0.03, 0.03):
        p.rod((x, 0, h / 2), (x * 2.6, 0, h / 2 + 0.07), 0.0025, "Alloy", 6)
    p.object("SeedPod", scene, mats)


def energy_cell(scene, mats):
    p = Part()
    R = 0.15
    for sign in (-1, 1):  # two shallow cones back to back
        p.cyl(R * 0.93, 0.030, (0, 0, sign * 0.015), "Orange", (0, 0, sign), r2=R * 0.42, seg=32)
        p.cyl(R * 0.30, 0.014, (0, 0, sign * 0.035), "Alloy", seg=24, bevel=0.004)
    p.torus(R * 0.94, 0.014, mat="Alloy", seg=40, sides=10)
    p.object("EnergyCell", scene, mats)


def flux(scene, mats):
    p = Part()
    R, r, h = 0.07, 0.033, 0.04
    t = bmesh.new()
    n = 24
    def pt(radius, i, z):
        a = TAU * i / n
        if radius == R:  # hexagonal outline
            a6 = (a % (TAU / 6)) - TAU / 12
            radius = R * math.cos(TAU / 12) / math.cos(a6)
        return t.verts.new((radius * math.cos(a), radius * math.sin(a), z))
    ob, ot = [pt(R, i, -h / 2) for i in range(n)], [pt(R, i, h / 2) for i in range(n)]
    ib, it = [pt(r, i, -h / 2) for i in range(n)], [pt(r, i, h / 2) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        t.faces.new((ob[i], ob[j], ot[j], ot[i]))
        t.faces.new((ot[i], ot[j], it[j], it[i]))
        t.faces.new((it[i], it[j], ib[j], ib[i]))
        t.faces.new((ib[i], ib[j], ob[j], ob[i]))
    p._add(t, Matrix.Identity(4), "Alloy", 0.004)
    p.object("Flux", scene, mats)


def swarmer(scene, mats):
    p = Part()
    for sx in (-1, 1):
        for sy in (-1, 1):
            c = Vector((sx * 0.20, sy * 0.20, 0))
            p.torus(0.17, 0.028, c, "Dark", seg=28, sides=8)
            p.rod((0, 0, 0), c, 0.022, "Slate")
            p.cyl(0.032, 0.06, c, "Alloy", seg=10)
            for k in range(3):
                a = TAU * k / 3 + sx
                p.box((0.15, 0.028, 0.006), matrix=Matrix.Translation(c + Vector((0, 0, 0.03))) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0.072, 0, 0)), mat="Slate", bevel=0.002)
    p.box((0.16, 0.22, 0.09), (0, 0, 0.02), "Slate", bevel=0.03)
    p.box((0.11, 0.15, 0.04), (0, 0.02, 0.085), "Dark", bevel=0.012)
    p.box((0.085, 0.06, 0.065), (0, -0.14, 0.04), "Dark", (-0.4, 0, 0), 0.012)
    p.cyl(0.028, 0.02, (0, -0.175, 0.055), "Red", (0, 1, -0.4), seg=16)
    p.box((0.05, 0.02, 0.012), (0, 0.115, 0.03), "Red")
    p.object("Swarmer", scene, mats)


def leech(scene, mats):
    p = Part()
    p.sphere(0.24, (0, 0.06, 0.09), "Dark", sub=3, scale=(0.85, 1.15, 0.40))  # teardrop abdomen
    p.sphere(0.15, (0, -0.12, 0.13), "Slate", sub=2, scale=(0.85, 0.85, 0.42))  # scutum plate
    p.box((0.10, 0.09, 0.06), (0, -0.27, 0.08), "Slate", bevel=0.015)
    for s in (-1, 1):
        p.path([(s * 0.03, -0.30, 0.08), (s * 0.05, -0.38, 0.07), (s * 0.012, -0.43, 0.05)], 0.012, "Alloy", seg=6)
        p.sphere(0.022, (s * 0.06, -0.24, 0.12), "Red", sub=1)
        for k, ang in enumerate((-55, -20, 18, 55)):  # four legs a side, splayed front to back
            a = math.radians(ang)
            d = Vector((s * math.cos(a), math.sin(a), 0))
            root = Vector((s * 0.12, -0.14 + k * 0.085, 0.08))
            knee = root + d * 0.17 + Vector((0, 0, 0.11))
            shin = knee + d * 0.13 + Vector((0, 0, -0.09))
            foot = shin + d * 0.08 + Vector((0, 0, -0.10))
            p.rod(root, knee, 0.022, "Slate", 8, 0.017)
            p.rod(knee, shin, 0.017, "Alloy", 8, 0.012)
            p.rod(shin, foot, 0.012, "Alloy", 8, 0.003)
            p.sphere(0.024, knee, "Dark", sub=1)
    p.torus(0.10, 0.008, (0, 0.10, 0.175), "Red", seg=20, sides=4)
    p.object("Leech", scene, mats)


def breacher(scene, mats):
    p = Part()
    # low angular hull with sloped glacis
    t = bmesh.new()
    profile = [(-0.95, -0.18), (-0.70, -0.32), (0.85, -0.32), (0.95, 0.05), (0.75, 0.24), (-0.35, 0.24), (-0.95, 0.0)]
    left = [t.verts.new((-0.55, y, z)) for y, z in profile]
    right = [t.verts.new((0.55, y, z)) for y, z in profile]
    t.faces.new(left)
    t.faces.new(right)
    for i in range(len(profile)):
        j = (i + 1) % len(profile)
        t.faces.new((left[i], left[j], right[j], right[i]))
    bmesh.ops.recalc_face_normals(t, faces=t.faces)
    bmesh.ops.bevel(t, geom=t.edges[:], offset=0.03, segments=1, affect="EDGES", profile=0.5)
    p._add(t, Matrix.Identity(4), "Slate")
    for s in (-1, 1):
        for k in range(5):  # side skirt plates
            p.box((0.08, 0.34, 0.30), (s * 0.63, -0.66 + k * 0.36, -0.17), "Dark", bevel=0.025)
        for k in range(4):  # thrusters where the wheels would be
            p.cyl(0.11, 0.10, (s * 0.68, -0.55 + k * 0.38, -0.34), "Alloy", (s, 0, -0.6), r2=0.07, seg=14)
            p.cyl(0.06, 0.02, (s * 0.73, -0.55 + k * 0.38, -0.37), "Red", (s, 0, -0.6), seg=14)
    p.box((0.46, 0.50, 0.18), (0, 0.18, 0.34), "Slate", bevel=0.05)  # remote turret
    for x in (-0.07, 0.07):
        p.cyl(0.03, 0.55, (x, -0.28, 0.35), "Dark", (0, 1, 0), seg=10)
    p.rod((0.34, 0.6, 0.22), (0.34, 0.6, 0.75), 0.022, "Alloy")
    p.box((0.14, 0.09, 0.10), (0.34, 0.6, 0.80), "Dark")
    p.box((0.10, 0.012, 0.035), (0.34, 0.551, 0.80), "Red", bevel=0)
    root = p.object("Breacher", scene, mats)
    sh = Part()  # front shield, its own object so it can be cracked off
    for x, tilt in ((-0.62, -0.42), (0, 0), (0.62, 0.42)):
        y = -1.24 + abs(x) * 0.22
        sh.box((0.60, 0.07, 1.05), (x, y, 0), "Alloy", (0, 0, tilt), 0.025)
        sh.box((0.46, 0.02, 0.06), (x, y - 0.05, 0.40), "Red", (0, 0, tilt))
        sh.box((0.46, 0.02, 0.06), (x, y - 0.05, -0.40), "Red", (0, 0, tilt))
    sh.object("Shield", scene, mats, root)


def disruptor(scene, mats):
    p = Part()
    p.sphere(0.42, mat="Slate", sub=4)
    p.torus(0.425, 0.030, mat="Alloy", seg=40)  # seam flange
    for i in range(24):
        a = TAU * i / 24
        p.sphere(0.018, (0.45 * math.cos(a), 0.45 * math.sin(a), 0), "Alloy", sub=1)
    horns = [(0, 0, 1)] + [(math.cos(TAU * i / 5), math.sin(TAU * i / 5), 0.75) for i in range(5)] + [(math.cos(TAU * i / 4), math.sin(TAU * i / 4), -0.75) for i in range(4)]
    for d in horns:
        d = Vector(d).normalized()
        p.cyl(0.065, 0.07, d * 0.43, "Alloy", d, seg=12)
        p.cyl(0.038, 0.16, d * 0.53, "Dark", d, r2=0.022, seg=10)
        p.sphere(0.030, d * 0.62, "Red", sub=1)
    p.torus(0.06, 0.014, (0, 0, -0.47), "Alloy", (1, 0, 0), seg=16, sides=6)  # lifting eye
    p.torus(0.34, 0.012, (0, 0, 0.255), "Violet", seg=36, sides=5)
    p.object("Disruptor", scene, mats)


def hijacker(scene, mats):
    p = Part()
    for z, r, mat in ((0.0, 0.48, "Slate"), (0.17, 0.40, "Dark")):  # two octagonal decks
        p.cyl(r, 0.07, (0, 0, z), mat, seg=8, bevel=0.012)
    for i in range(4):
        a = TAU * i / 4 + TAU / 8
        p.rod((0.3 * math.cos(a), 0.3 * math.sin(a), 0.03), (0.3 * math.cos(a), 0.3 * math.sin(a), 0.15), 0.025)
    p.cyl(0.14, 0.11, (0, 0, 0.26), "Dark", seg=20, bevel=0.012)  # sensor puck
    p.torus(0.142, 0.012, (0, 0, 0.27), "Red", sides=5)
    p.sphere(0.05, (0, -0.47, 0.03), "Red", sub=2)
    for s in (-1, 1):
        for ang in (-48, 0, 48):
            a = math.radians(ang)
            d = Vector((s * math.cos(a), math.sin(a), 0))
            hip = d * 0.46
            knee = hip + d * 0.34 + Vector((0, 0, 0.32))
            ankle = knee + d * 0.30 + Vector((0, 0, -0.34))
            foot = ankle + d * 0.08 + Vector((0, 0, -0.34))
            for joint in (hip, knee, ankle):  # servo blocks at each joint
                p.box((0.13, 0.11, 0.11), joint, "Dark", (0, 0, a * s), 0.02)
            p.rod(hip, knee, 0.042, "Alloy", 8, 0.038)
            p.rod(knee, ankle, 0.038, "Slate", 8, 0.032)
            p.rod(ankle, foot, 0.030, "Alloy", 8, 0.004)
    p.object("Hijacker", scene, mats)


def glove(scene, mats, side, name):
    """side = 1 right, -1 left. Origin is the grip centre, fingers point forward (-Y)."""
    p = Part()
    p.sphere(0.05, (0, 0.035, 0), "White", sub=3, scale=(0.95, 1.05, 0.55))  # padded palm
    for i in range(4):
        x = side * (-0.033 + i * 0.022)
        length = (0.95, 1.05, 1.0, 0.82)[i]
        pts = [Vector((x, 0.0, 0.006)), Vector((x, -0.033 * length, 0.004)), Vector((x, -0.058 * length, -0.008)), Vector((x, -0.075 * length, -0.024))]
        for k, (a, b) in enumerate(zip(pts, pts[1:])):
            p.rod(a, b, 0.0115 - k * 0.0006, "White", 10)
            p.torus(0.0115 - k * 0.0006, 0.0025, a, "Alloy" if k == 0 else "White", b - a, seg=10, sides=4)
        p.sphere(0.0105, pts[-1], "Rubber", sub=2)
    thumb = [Vector((-side * 0.038, 0.04, -0.004)), Vector((-side * 0.064, 0.012, -0.012)), Vector((-side * 0.070, -0.018, -0.026))]
    p.rod(thumb[0], thumb[1], 0.0165, "White", 10)
    p.rod(thumb[1], thumb[2], 0.0135, "White", 10)
    p.sphere(0.0135, thumb[2], "Rubber", sub=2)
    p.cyl(0.040, 0.06, (0, 0.10, 0), "White", (0, 1, 0), seg=24)
    p.torus(0.046, 0.011, (0, 0.135, 0), "Alloy", (0, 1, 0), seg=28)  # wrist bearing ring
    p.torus(0.047, 0.0025, (0, 0.152, 0), "Cyan", (0, 1, 0), seg=28, sides=4)
    p.cyl(0.040, 0.075, (0, 0.185, 0), "White", (0, 1, 0), seg=24, r2=0.046)
    p.box((0.042, 0.042, 0.010), (0, 0.04, 0.030), "Slate", bevel=0.003)
    p.box((0.022, 0.022, 0.004), (0, 0.04, 0.037), "Cyan", bevel=0)
    p.object(name, scene, mats)


def handrail(scene, mats):
    p = Part()
    for x in (-0.34, 0.34):
        p.cyl(0.022, 0.11, (x, 0, 0.055), "Alloy", seg=12)
        p.cyl(0.04, 0.012, (x, 0, 0.006), "Alloy", seg=12)
    t = Part()
    t.cyl(0.024, 0.80, (0, 0, 0.12), "Hazard", (1, 0, 0), seg=14, bevel=0.006)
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
        colours = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        cache = {}
        for poly in me.polygons:
            n = poly.normal
            for li in poly.loop_indices:
                co = me.vertices[me.loops[li].vertex_index].co
                start = co.lerp(poly.center, 0.04) + n * 0.004
                key = (me.loops[li].vertex_index, round(n.x, 1), round(n.y, 1), round(n.z, 1))
                if key not in cache:
                    hits = sum(1 for d in dirs if bvh.ray_cast(start, d if d.dot(n) > 0 else -d, reach)[0] is not None)
                    cache[key] = 1 - hits / rays
                a = cache[key]
                colours.data[li].color = (a, a, a, 1)


# ---- Expansion units. Turret silhouettes after the CGTrader sci-fi turret collection sheet, enemies
# ---- after its combat drone pack (see REFERENCES.md): shapes only, our own geometry.

def turret_rig(name, scene, mats, sides=28):
    """Shared plinth, yoke and pivots of the aimed frames; returns (yaw root, pivot height, pitch part)."""
    base = Part()
    base.cyl(0.46, 0.20, (0, 0, 0.10), "Slate", seg=sides, bevel=0.02)
    base.cyl(0.30, 0.20, (0, 0, 0.30), "White", seg=sides, bevel=0.02)
    base.torus(0.40, 0.022, (0, 0, 0.205), "Cyan", seg=40, sides=5)
    broot = base.object(name, scene, mats)
    yaw = Part()
    yaw.box((0.60, 0.34, 0.08), (0, 0.04, 0.42), "Slate")
    for x in (-0.30, 0.30):
        yaw.box((0.09, 0.28, 0.40), (x, 0.04, 0.60), "White", bevel=0.03)
        yaw.cyl(0.07, 0.11, (x, 0.02, 0.72), "Alloy", (1, 0, 0))
    return yaw.object("Yaw", scene, mats, broot, (0, 0, 0.42)), 0.72, Part()


def mortar(scene, mats):
    yroot, piv, g = turret_rig("Mortar", scene, mats, 8)
    aim = Vector((0, -0.62, 0.78))
    o = Vector((0, 0.08, piv))
    g.cyl(0.21, 0.66, o + aim * 0.20, "White", aim, seg=20, bevel=0.02)
    for d, r in ((0.02, 0.235), (0.46, 0.235)):
        g.torus(r, 0.035, o + aim * d, "Slate", aim, seg=24)
    g.cyl(0.15, 0.02, o + aim * 0.535, "Dark", aim, seg=20)
    g.torus(0.16, 0.014, o + aim * 0.545, "Cyan", aim, seg=24, sides=5)
    g.sphere(0.22, o - aim * 0.14, "Slate", sub=3)
    for x in (-0.17, 0.17):
        g.rod(o + Vector((x, 0.10, -0.02)), o + aim * 0.32 + Vector((x, 0.05, 0)), 0.03)
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def laser(scene, mats):
    yroot, piv, g = turret_rig("Laser", scene, mats)
    g.box((0.34, 0.44, 0.26), (0, 0.10, piv), "White", bevel=0.06)
    g.cyl(0.10, 0.70, (0, -0.42, piv), "Alloy", (0, 1, 0), seg=16)
    for k, y in enumerate((-0.30, -0.50, -0.70)):
        g.torus(0.19 - k * 0.03, 0.028, (0, y, piv), "Slate", (0, 1, 0), seg=28)
        g.torus(0.19 - k * 0.03, 0.008, (0, y - 0.03, piv), "Cyan", (0, 1, 0), seg=28, sides=4)
    g.sphere(0.075, (0, -0.80, piv), "Cyan", sub=2, scale=(1, 0.7, 1))
    for x in (-0.22, 0.22):
        g.cyl(0.075, 0.38, (x, 0.18, piv + 0.04), "Dark", (0, 1, 0), seg=14, bevel=0.012)
        g.torus(0.077, 0.01, (x, 0.12, piv + 0.04), "Cyan", (0, 1, 0), seg=16, sides=4)
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def missile(scene, mats):
    yroot, piv, g = turret_rig("Missile", scene, mats)
    g.cyl(0.09, 0.52, (0, 0.04, piv), "Alloy", (1, 0, 0))
    for x in (-0.36, 0.36):
        g.box((0.30, 0.62, 0.36), (x, -0.04, piv + 0.12), "White", bevel=0.035)
        g.box((0.31, 0.10, 0.37), (x, 0.16, piv + 0.12), "Slate", bevel=0.01)
        for cx in (-0.065, 0.065):
            for cz in (0.035, 0.175):
                g.cyl(0.052, 0.05, (x + cx, -0.355, piv + cz), "Dark", (0, 1, 0), seg=14)
                g.sphere(0.034, (x + cx, -0.365, piv + cz), "Cyan", sub=1)
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def flak(scene, mats):
    yroot, piv, g = turret_rig("Flak", scene, mats)
    g.box((0.42, 0.34, 0.34), (0, 0.06, piv), "Slate", bevel=0.05)
    for x in (-0.11, 0.11):
        for z in (-0.10, 0.10):
            g.cyl(0.062, 0.42, (x, -0.28, piv + z), "Alloy", (0, 1, 0), seg=14)
            g.cyl(0.092, 0.11, (x, -0.52, piv + z), "Dark", (0, 1, 0), r2=0.066, seg=14)
            g.torus(0.092, 0.012, (x, -0.575, piv + z), "Cyan", (0, 1, 0), seg=18, sides=4)
    for x in (-0.30, 0.30):
        g.cyl(0.17, 0.12, (x * 0.95, 0.10, piv - 0.02), "White", (1, 0, 0), seg=20, bevel=0.015)
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def mine_layer(scene, mats):
    p = Part()
    p.cyl(0.46, 0.16, (0, 0, 0.08), "Slate", seg=6, bevel=0.02)
    p.cyl(0.30, 0.34, (0, 0, 0.33), "White", seg=6, bevel=0.03)
    p.cyl(0.34, 0.10, (0, 0, 0.55), "Slate", seg=6, bevel=0.015)
    p.cyl(0.18, 0.26, (0, 0, 0.72), "Alloy", r2=0.10, seg=18)
    p.sphere(0.10, (0, 0, 0.92), "Cyan", sub=2)
    for i in range(6):
        a = TAU * i / 6 + TAU / 12
        c = Vector((0.33 * math.cos(a), 0.33 * math.sin(a), 0.70))
        p.sphere(0.085, c, "Dark", sub=2)
        p.torus(0.088, 0.012, c, "Cyan", seg=16, sides=4)
        p.rod((c.x * 0.5, c.y * 0.5, 0.58), c, 0.018)
    p.object("MineLayer", scene, mats)


def pulse(scene, mats):
    p = Part()
    p.cyl(0.46, 0.18, (0, 0, 0.09), "Slate", seg=24, bevel=0.02)
    p.cyl(0.10, 0.90, (0, 0, 0.62), "Dark", seg=14)
    for i in range(5):
        z, r = 0.30 + i * 0.16, 0.34 - i * 0.045
        p.torus(r, 0.045, (0, 0, z), "Copper", seg=36)
        p.torus(r + 0.046, 0.009, (0, 0, z), "Cyan", seg=36, sides=4)
    p.sphere(0.17, (0, 0, 1.17), "Alloy", sub=3)
    p.torus(0.172, 0.016, (0, 0, 1.17), "Cyan", seg=28, sides=5)
    for i in range(3):
        a = TAU * i / 3
        p.path([(0.44 * math.cos(a), 0.44 * math.sin(a), 0.16), (0.46 * math.cos(a), 0.46 * math.sin(a), 0.60), (0.22 * math.cos(a), 0.22 * math.sin(a), 1.02)], 0.028, "White")
    p.object("Pulse", scene, mats)


def drone_bay(scene, mats):
    p = Part()
    p.cyl(0.46, 0.14, (0, 0, 0.07), "Slate", seg=6, bevel=0.02)
    p.tube(0.34, 0.26, 0.34, (0, 0, 0.31), "White", seg=6)
    p.cyl(0.26, 0.05, (0, 0, 0.20), "Dark", seg=6)
    p.torus(0.20, 0.016, (0, 0, 0.235), "Cyan", seg=30, sides=4)
    for i in range(3):  # open petals
        a = TAU * i / 3
        out = Vector((math.cos(a), math.sin(a), 0))
        p.box((0.10, 0.34, 0.46), out * 0.45 + Vector((0, 0, 0.62)), "White", (0, 0, a), 0.04)
        p.rod(out * 0.30 + Vector((0, 0, 0.44)), out * 0.45 + Vector((0, 0, 0.62)), 0.026)
        p.box((0.115, 0.05, 0.36), out * 0.45 + Vector((0, 0, 0.62)), "Cyan", (0, 0, a), 0.004)
    p.object("DroneBay", scene, mats)


def drone_prop(scene, mats):
    p = Part()
    p.sphere(0.11, mat="White", sub=3, scale=(1, 1, 0.6))
    p.sphere(0.045, (0, -0.10, 0), "Cyan", sub=2)
    for s in (-1, 1):
        p.rod((s * 0.08, 0, 0), (s * 0.19, 0, 0), 0.018, "Slate")
        p.torus(0.075, 0.014, (s * 0.24, 0, 0), "Alloy", seg=20, sides=5)
        p.torus(0.075, 0.006, (s * 0.24, 0, 0.012), "Cyan", seg=20, sides=4)
    p.object("Drone", scene, mats)


def mine_prop(scene, mats):
    p = Part()
    p.sphere(0.17, mat="Slate", sub=2)
    p.torus(0.175, 0.018, mat="Cyan", seg=24, sides=4)
    for d in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
        d = Vector(d)
        p.cyl(0.028, 0.12, d * 0.20, "Alloy", d, r2=0.008, seg=8)
    p.object("Mine", scene, mats)


def core_band(scene, mats):
    """Worn round a turret's plinth and tinted with its core colour."""
    p = Part()
    p.torus(0.50, 0.028, (0, 0, 0.05), "Cyan", seg=48, sides=6)
    for i in range(4):
        a = TAU * i / 4 + TAU / 8
        p.sphere(0.055, (0.50 * math.cos(a), 0.50 * math.sin(a), 0.08), "Cyan", sub=1)
    p.object("CoreBand", scene, mats)


def dart(scene, mats):
    p = Part()
    p.cyl(0.11, 0.55, (0, -0.02, 0), "Slate", (0, -1, 0), r2=0.01, seg=6)
    p.cyl(0.11, 0.16, (0, 0.33, 0), "Dark", (0, 1, 0), r2=0.07, seg=6)
    p.sphere(0.06, (0, 0.43, 0), "Red", sub=2)
    for s in (-1, 1):
        p.box((0.34, 0.13, 0.018), (s * 0.20, 0.20, 0), "Alloy", (0, 0, -s * 0.6), 0.005)
        p.box((0.05, 0.14, 0.022), (s * 0.34, 0.31, 0), "Red", (0, 0, -s * 0.6), 0.004)
    p.box((0.014, 0.16, 0.20), (0, 0.22, 0.10), "Alloy", (-0.5, 0, 0), 0.004)
    p.object("Dart", scene, mats)


def splitter(scene, mats):
    p = Part()
    for i in range(3):
        a = TAU * i / 3 + math.pi / 2
        c = Vector((0.27 * math.cos(a), 0.27 * math.sin(a), 0))
        p.sphere(0.34, c, "Slate", sub=3, scale=(1, 1, 0.85))
        p.torus(0.345, 0.018, c, "Alloy", seg=32, sides=5)
        p.sphere(0.075, c * 2.15, "Red", sub=2)
    p.sphere(0.16, (0, 0, 0.26), "Red", sub=2)
    p.torus(0.20, 0.03, (0, 0, 0.24), "Dark", seg=24)
    p.object("Splitter", scene, mats)


def carrier(scene, mats):
    p = Part()
    p.box((0.95, 1.70, 0.42), mat="Slate", bevel=0.16)
    p.box((0.60, 1.20, 0.20), (0, 0.10, 0.27), "Dark", bevel=0.06)
    p.box((0.50, 0.30, 0.24), (0, -0.62, 0.22), "Alloy", bevel=0.07)
    p.box((0.36, 0.02, 0.07), (0, -0.78, 0.24), "Red")
    for s in (-1, 1):
        for y in (-0.45, 0.50):
            c = Vector((s * 0.86, y, 0.04))
            p.rod((s * 0.45, y, 0), c, 0.06, "Alloy")
            p.torus(0.30, 0.05, c, "Dark", seg=32)
            p.torus(0.30, 0.012, c + Vector((0, 0, 0.055)), "Red", seg=32, sides=4)
            for k in range(3):
                p.box((0.54, 0.05, 0.012), c, "Alloy", (0, 0, TAU * k / 6), 0.003)
        for y in (-0.20, 0.20, 0.60):
            p.box((0.03, 0.24, 0.14), (s * 0.48, y, -0.04), "Red", bevel=0.006)
    p.object("Carrier", scene, mats)


def mender(scene, mats):
    p = Part()
    p.sphere(0.20, mat="White", sub=3)
    p.sphere(0.08, (0, -0.19, 0), "Red", sub=2)
    p.torus(0.42, 0.045, (0, 0, 0), "Alloy", seg=40)
    p.torus(0.42, 0.014, (0, 0, 0.05), "Red", seg=40, sides=4)
    for i in range(4):
        a = TAU * i / 4
        d = Vector((math.cos(a), math.sin(a), 0))
        p.rod(d * 0.18, d * 0.42, 0.03, "Slate")
        p.path([tuple(d * 0.46), tuple(d * 0.56 + Vector((0, 0, 0.16))), tuple(d * 0.44 + Vector((0, 0, 0.28)))], 0.024, "White")
        p.sphere(0.04, d * 0.44 + Vector((0, 0, 0.28)), "Red", sub=1)
    p.box((0.05, 0.16, 0.02), (0, 0, 0.205), "Red", bevel=0.004)
    p.box((0.16, 0.05, 0.02), (0, 0, 0.205), "Red", bevel=0.004)
    p.object("Mender", scene, mats)


def bomber(scene, mats):
    p = Part()
    p.sphere(0.30, mat="Dark", sub=3)
    p.torus(0.30, 0.03, mat="Alloy", seg=32)
    spikes = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    spikes += [(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
    for d in spikes:
        d = Vector(d).normalized()
        long = 0.34 if abs(d.x) + abs(d.y) + abs(d.z) < 1.1 else 0.22
        p.cyl(0.085, long, d * (0.28 + long / 2), "Alloy", d, r2=0.008, seg=6)
        p.torus(0.085, 0.016, d * 0.31, "Red", d, seg=14, sides=4)
    p.sphere(0.11, (0, -0.27, 0), "Red", sub=2)
    p.object("Bomber", scene, mats)


def warden(scene, mats):
    p = Part()
    p.sphere(0.36, mat="White", sub=4)
    p.torus(0.17, 0.05, (0, -0.33, 0), "Slate", (0, 1, 0), seg=28)
    p.sphere(0.115, (0, -0.33, 0), "Red", sub=3)
    p.torus(0.365, 0.022, mat="Dark", seg=40)
    for i in range(3):  # floating shield plates
        a = TAU * i / 3 + math.pi / 2
        d = Vector((math.cos(a), 0, math.sin(a)))
        rot = Matrix.Rotation(-a, 4, "Y")
        p.box((0.20, 0.34, 0.50), matrix=Matrix.Translation(d * 0.70) @ rot, mat="Slate", bevel=0.07)
        p.box((0.02, 0.20, 0.30), matrix=Matrix.Translation(d * 0.81) @ rot, mat="Red", bevel=0.004)
        p.rod(d * 0.34, d * 0.60, 0.022, "Alloy")
    p.object("Warden", scene, mats)


def phantom(scene, mats):
    p = Part()
    p.sphere(0.20, mat="Dark", sub=3, scale=(0.8, 1.4, 0.45))
    for s in (-1, 1):
        pts = [(s * 0.12, -0.06, 0), (s * 0.40, 0.02, 0.02), (s * 0.62, 0.22, 0.04), (s * 0.70, 0.48, 0.05)]
        for k in range(3):
            a, b = Vector(pts[k]), Vector(pts[k + 1])
            d = b - a
            p.box((d.length * 1.15, 0.24 - k * 0.07, 0.03 - k * 0.006), matrix=Matrix.Translation((a + b) / 2) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z"), mat="Slate", bevel=0.008)
        p.path(pts, 0.012, "Red", seg=5)
        p.sphere(0.035, (s * 0.07, -0.22, 0.05), "Red", sub=1)
    p.path([(0, 0.24, 0), (0, 0.55, -0.02), (0, 0.80, 0.02)], 0.022, "Alloy", seg=6)
    p.object("Phantom", scene, mats)


# ---- Pivot: box arena, obstacles and everything the player handles (references in REFERENCES.md).
# Sizes here are Unity metres: Unity (x, y, z) is Blender (x, -z, y).

def arena_box(scene, mats):
    """The same station wall modules laid flat on a 24 x 18 x 60 m box, centred on its middle."""
    p = Part()
    modules = (m_panel, m_brace, m_pipes, m_rack, m_strip, m_tall, m_hatch)
    rnd = random.Random(7)
    X, Y, Z = 12.0, 9.0, 30.0
    faces = []  # centre, right, up, inward, width, height
    faces.append((Vector((-X, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)), Vector((1, 0, 0)), 2 * Z, 2 * Y))
    faces.append((Vector((X, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)), Vector((-1, 0, 0)), 2 * Z, 2 * Y))
    faces.append((Vector((0, 0, -Y)), Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)), 2 * X, 2 * Z))
    faces.append((Vector((0, 0, Y)), Vector((-1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, -1)), 2 * X, 2 * Z))
    faces.append((Vector((0, -Z, 0)), Vector((1, 0, 0)), Vector((0, 0, 1)), Vector((0, 1, 0)), 2 * X, 2 * Y))
    faces.append((Vector((0, Z, 0)), Vector((-1, 0, 0)), Vector((0, 0, 1)), Vector((0, -1, 0)), 2 * X, 2 * Y))
    for centre, right, up, n, w, h in faces:
        p.box((w + 0.6, h + 0.6, 0.3), matrix=Matrix.Translation(centre - n * 0.2) @ Matrix((right, up, n)).transposed().to_4x4(), mat="Dark", bevel=0)
        cols, rows = int(w // 6), int(h // 6)
        for i in range(cols):
            for j in range(rows):
                at = centre + right * (-w / 2 + 3 + 6 * i) + up * (-h / 2 + 3 + 6 * j)
                t = Tile(p, at, right, up, n)
                modules[rnd.randrange(len(modules))](t)
        for i in range(cols + 1):  # ribs between modules
            Tile(p, centre + right * (-w / 2 + 6 * i), right, up, n).box(0, 0, 0.25, 0.3, h, 0.3, "Steel")
        for j in range(rows + 1):
            Tile(p, centre + up * (-h / 2 + 6 * j), right, up, n).box(0, 0, 0.2, w, 0.22, 0.2, "Plate")
    p.object("ArenaBox", scene, mats, recalc=True)


def block(scene, mats, half, name):
    """A floating obstacle: flat panelled faces (weapons bolt to them) inside lit edge rails."""
    hx, hy, hz = half[0], half[2], half[1]  # Blender half sizes
    p = Part()
    p.box((2 * hx - 0.06, 2 * hy - 0.06, 2 * hz - 0.06), mat="Slate", bevel=0.05)
    h = (hx, hy, hz)
    for axis in range(3):
        u, v = [a for a in range(3) if a != axis]
        for s in (-1, 1):
            size = [0, 0, 0]
            size[axis], size[u], size[v] = 0.04, 2 * h[u] - 0.5, 2 * h[v] - 0.5
            at = [0, 0, 0]
            at[axis] = s * (h[axis] - 0.025)
            p.box(tuple(size), tuple(at), "Plate", bevel=0.008)
    for axis in range(3):  # edge rails, one lamp strip down each
        u, v = [a for a in range(3) if a != axis]
        for su in (-1, 1):
            for sv in (-1, 1):
                size = [0.16, 0.16, 0.16]
                size[axis] = 2 * h[axis] + 0.04
                at = [0, 0, 0]
                at[u], at[v] = su * (h[u] - 0.06), sv * (h[v] - 0.06)
                p.box(tuple(size), tuple(at), "Trim", bevel=0.03)
                size = [0.035, 0.035, 0.035]
                size[axis] = max(0.1, 2 * h[axis] - 0.7)
                at[u], at[v] = su * (h[u] + 0.022), sv * (h[v] - 0.06)
                p.box(tuple(size), tuple(at), "Cyan", bevel=0)
    for sx in (-1, 1):  # corner blocks
        for sy in (-1, 1):
            for sz in (-1, 1):
                p.box((0.28, 0.28, 0.28), (sx * (hx - 0.09), sy * (hy - 0.09), sz * (hz - 0.09)), "Dark", bevel=0.07)
    p.object(name, scene, mats)


def shield(scene, mats):
    """A nanoshield wall 4 x 4 x 0.6 m: a frame and a lattice you can see through."""
    p = Part()
    for s in (-1, 1):
        p.box((0.16, 0.34, 4.0), (s * 1.92, 0, 0), "Slate", bevel=0.05)
        p.box((4.0, 0.34, 0.16), (0, 0, s * 1.92), "Slate", bevel=0.05)
        p.box((0.03, 0.36, 3.3), (s * 1.83, 0, 0), "Cyan", bevel=0)
        for sz in (-1, 1):
            p.box((0.5, 0.56, 0.5), (s * 1.75, 0, sz * 1.75), "Alloy", bevel=0.1)
            p.cyl(0.11, 0.6, (s * 1.75, 0, sz * 1.75), "Cyan", (0, 1, 0), seg=8)
    for k in range(-3, 4):
        p.box((0.025, 0.03, 3.7), (k * 0.47, 0, 0), "Cyan", bevel=0)
        p.box((3.7, 0.03, 0.025), (0, 0, k * 0.47), "Cyan", bevel=0)
    p.object("Shield", scene, mats)


def start_button(scene, mats):
    """Yellow enclosure on a pedestal with a green mushroom cap; the cap is its own part so it can sink."""
    p = Part()
    p.cyl(0.11, 0.06, (0, 0, -0.55), "Dark", bevel=0.01)
    p.cyl(0.035, 0.45, (0, 0, -0.30), "Alloy", seg=10)
    p.box((0.30, 0.22, 0.07), (0, 0, -0.075), "Dark", bevel=0.02)
    p.box((0.30, 0.22, 0.08), (0, 0, 0.0), "Gold", bevel=0.025)
    p.cyl(0.075, 0.03, (0, 0, 0.055), "Alloy", seg=32)
    for x in (-0.12, 0.12):
        for y in (-0.08, 0.08):
            p.cyl(0.012, 0.012, (x, y, 0.045), "Alloy", seg=8)
    root = p.object("StartButton", scene, mats)
    c = Part()
    c.cyl(0.05, 0.04, (0, 0, 0.085), "Dark", seg=24)
    c.cyl(0.095, 0.035, (0, 0, 0.115), "Cyan", r2=0.088, seg=32, bevel=0.012)
    c.sphere(0.088, (0, 0, 0.125), "Cyan", sub=3, scale=(1, 1, 0.28))
    c.object("Cap", scene, mats, parent=root, at=(0, 0, 0.09))


def detonator(scene, mats):
    """A red mushroom in a guard: fires every charge stuck to a weapon."""
    p = Part()
    p.box((0.18, 0.16, 0.07), (0, 0, 0), "Slate", bevel=0.02)
    for s in (-1, 1):
        p.box((0.025, 0.14, 0.09), (s * 0.075, 0, 0.07), "Gold", bevel=0.01)
    for k in range(5):
        p.box((0.02, 0.165, 0.02), (-0.064 + k * 0.032, 0, -0.02), "Hazard" if k % 2 == 0 else "Dark", bevel=0)
    root = p.object("Detonator", scene, mats)
    c = Part()
    c.cyl(0.028, 0.04, (0, 0, 0.055), "Dark", seg=20)
    c.cyl(0.05, 0.03, (0, 0, 0.082), "Red", r2=0.044, seg=28, bevel=0.01)
    c.object("Cap", scene, mats, parent=root, at=(0, 0, 0.06))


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
        p.torus(0.058, 0.007, (0, y, 0), "Orange", (0, 1, 0), seg=24, sides=4)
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
    p.sphere(0.026, (0, -0.062, 0), "Violet", sub=2)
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
    p.box((0.014, 0.055, 0.012), (0, -0.012, 0.03), "Orange", bevel=0.003)
    p.object("Knob", scene, mats)


def sidearm(scene, mats):
    """Compact white sidearm; muzzle points forward, the grip sits at the pivot."""
    p = Part()
    p.box((0.05, 0.22, 0.065), (0, -0.07, 0.04), "White", bevel=0.014)
    p.box((0.036, 0.15, 0.02), (0, -0.08, 0.08), "Slate", bevel=0.005)
    p.box((0.04, 0.05, 0.12), (0, 0.02, -0.04), "Dark", (-0.28, 0, 0), 0.012)
    p.cyl(0.017, 0.07, (0, -0.21, 0.04), "Alloy", (0, 1, 0), seg=12)
    for s in (-1, 1):
        p.box((0.006, 0.08, 0.018), (s * 0.026, -0.08, 0.042), "Cyan", bevel=0)
    p.torus(0.028, 0.005, (0, -0.035, -0.002), "Alloy", (1, 0, 0), seg=16, sides=4, arc=math.pi)
    p.object("Sidearm", scene, mats)


def scattergun(scene, mats):
    """White twin-barrelled scattergun with a row of cells and a row of shells."""
    p = Part()
    p.box((0.075, 0.30, 0.085), (0, -0.09, 0.04), "White", bevel=0.018)
    for s in (-1, 1):
        p.cyl(0.024, 0.28, (s * 0.022, -0.34, 0.055), "Alloy", (0, 1, 0), seg=14)
        p.cyl(0.029, 0.04, (s * 0.022, -0.47, 0.055), "Dark", (0, 1, 0), seg=14, bevel=0.004)
    p.box((0.06, 0.18, 0.04), (0, -0.33, 0.005), "Slate", bevel=0.01)
    for k in range(4):
        p.box((0.082, 0.018, 0.04), (0, -0.19 + k * 0.032, 0.045), "Cyan", bevel=0.004)
        p.cyl(0.012, 0.09, (0, -0.02 + k * 0.026, 0.092), "Red", (1, 0, 0), seg=10)
    p.box((0.042, 0.055, 0.12), (0, 0.025, -0.045), "Dark", (-0.3, 0, 0), 0.012)
    p.box((0.05, 0.19, 0.035), (0, 0.15, 0.035), "Slate", (-0.18, 0, 0), 0.012)
    p.box((0.055, 0.04, 0.11), (0, 0.245, 0.0), "Dark", bevel=0.014)
    p.object("Scattergun", scene, mats)


def saber_hilt(scene, mats):
    """Our own hilt: ribbed black grip, alloy emitter collar; blade comes out forward."""
    p = Part()
    p.cyl(0.021, 0.20, mat="Alloy", axis=(0, 1, 0), seg=18, bevel=0.003)
    for k in range(6):
        p.torus(0.022, 0.0042, (0, 0.012 + k * 0.014, 0), "Rubber", (0, 1, 0), seg=20, sides=5)
    p.cyl(0.029, 0.045, (0, -0.112, 0), "Slate", (0, 1, 0), seg=8, bevel=0.005)
    for k in range(4):
        a = TAU * k / 4 + TAU / 8
        p.box((0.008, 0.035, 0.008), (0.024 * math.cos(a), -0.145, 0.024 * math.sin(a)), "Alloy", bevel=0.002)
    p.cyl(0.026, 0.025, (0, 0.108, 0), "Dark", (0, 1, 0), seg=14, bevel=0.004)
    p.box((0.014, 0.05, 0.008), (0, -0.045, 0.022), "Orange", bevel=0.002)
    p.object("Saber", scene, mats)


def shop_bench(scene, mats):
    """Armoury bench: a lit shelf rack over a work surface, origin at the middle of the bench top."""
    p = Part()
    p.box((1.9, 0.55, 0.06), (0, 0, -0.03), "Plate", bevel=0.02)
    p.box((1.8, 0.02, 0.014), (0, -0.28, -0.03), "Cyan", bevel=0)
    for x in (-0.92, 0.92):
        p.box((0.06, 0.10, 1.5), (x, 0.24, 0.15), "Slate", bevel=0.015)
        p.box((0.02, 0.012, 1.2), (x, 0.185, 0.25), "Lamp", bevel=0)
        p.box((0.08, 0.45, 0.5), (x, 0.0, -0.32), "Slate", bevel=0.02)
    for z in (0.36, 0.66):
        p.box((1.84, 0.24, 0.025), (0, 0.20, z), "Plate2", bevel=0.006)
        p.box((1.74, 0.01, 0.01), (0, 0.075, z), "Cyan", bevel=0)
    p.box((1.9, 0.04, 0.95), (0, 0.33, 0.45), "Dark", bevel=0.01)
    p.object("ShopBench", scene, mats)


def opening(scene, mats):
    """Where enemies come in: a heavy octagonal frame with a red lamp ring."""
    p = Part()
    p.tube(2.6, 2.0, 0.7, mat="Plate", seg=8)
    p.tube(2.05, 1.9, 0.75, mat="Dark", seg=8)
    p.torus(2.3, 0.05, (0, 0, 0.38), "Red", seg=48, sides=6)
    for i in range(8):
        a = TAU * i / 8 + TAU / 16
        p.box((0.5, 0.5, 0.9), matrix=Matrix.Translation((2.5 * math.cos(a), 2.5 * math.sin(a), 0)) @ Matrix.Rotation(a, 4, "Z"), mat="Slate", bevel=0.1)
    bmesh.ops.rotate(p.bm, verts=p.bm.verts, matrix=Matrix.Rotation(math.pi / 2, 3, "X"))  # stand it facing along Unity z
    p.object("Opening", scene, mats)


# Distinct obstacle sizes (Unity half extents), in the order of the pairs in Layout.Obstacles.
BLOCKS = ((1, 2, 1), (1.5, 0.75, 1.5), (1.5, 0.75, 1.5), (1.25, 1.25, 1.25), (1.25, 1, 1.25), (0.75, 3, 1), (2, 0.75, 1))


def pivot_units(scene, mats):
    arena_box(scene, mats)
    for i, half in enumerate(BLOCKS):
        block(scene, mats, half, f"Block{i}")
    for fn in (shield, start_button, detonator, charge, weapon_parts, sidearm, scattergun, saber_hilt, shop_bench, opening):
        fn(scene, mats)


def build():
    scene = clean()
    mats = make_materials()
    pivot_units(scene, mats)
    for fn in (reactor, repeater, arc_pylon, rail_lance, aegis, siphon, seed_pod, energy_cell, flux,
               swarmer, leech, breacher, disruptor, hijacker, handrail,
               mortar, laser, missile, flak, mine_layer, pulse, drone_bay, drone_prop, mine_prop, core_band,
               dart, splitter, carrier, mender, bomber, warden, phantom):
        fn(scene, mats)
    glove(scene, mats, 1, "GloveRight")
    glove(scene, mats, -1, "GloveLeft")
    bake_ao(scene)
    bpy.data.libraries.write(OUT, {scene}, fake_user=True)
    tris = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.collection.objects}
    return tris


result = build()
print(len(result), "objects;", sum(result.values()), "tris")
print({k: v for k, v in result.items() if v > 3000})
